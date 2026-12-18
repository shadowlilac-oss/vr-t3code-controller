using System.Net.WebSockets;
using System.Text;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Protocol.Auth;

namespace VrT3Code.Protocol.Voice;

/// <summary>
/// Production voice client streaming PCM16 audio strictly to T3 Code's integrated /ws/voice endpoint,
/// falling back to T3 Code's /api/voice/transcribe HTTP endpoint if streaming WS is unavailable.
/// </summary>
public sealed class T3VoiceStreamClient : IVoiceInputClient
{
    private readonly T3AuthClient _authClient;
    private readonly T3CloudVoiceFallbackClient _httpFallback;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private ClientWebSocket? _socket;
    private CancellationTokenSource? _sessionCts;
    private Task? _receiveTask;
    private TaskCompletionSource<bool>? _readyTcs;
    private TaskCompletionSource<string>? _finishedTcs;
    private MemoryStream? _fallbackPcmBuffer;
    private int _sampleRateHz = 16000;
    private bool _usingHttpFallback;
    private string _latestText = string.Empty;
    private T3VoiceProviderKind _selectedProvider = T3VoiceProviderKind.Environment;
    private string? _openRouterModel;

    public T3VoiceStreamClient(T3AuthClient authClient, T3CloudVoiceFallbackClient httpFallback)
    {
        _authClient = authClient;
        _httpFallback = httpFallback;
    }

    public event Action<VoiceTranscriptUpdate>? TranscriptUpdated;

    public T3VoiceProviderKind SelectedProvider => _selectedProvider;

    public void ConfigureProvider(T3VoiceProviderKind provider, string? openRouterModel = null)
    {
        _selectedProvider = provider;
        _openRouterModel = openRouterModel;
    }

    public Task<VoiceServiceStatus> CheckStatusAsync(CancellationToken cancellationToken)
    {
        return _httpFallback.CheckStatusAsync(cancellationToken);
    }

    public async Task StartStreamingSessionAsync(int sampleRateHz, CancellationToken cancellationToken)
    {
        await ResetSessionAsync();
        _sampleRateHz = sampleRateHz;
        _latestText = string.Empty;
        _usingHttpFallback = false;

        // T3 Code cloud speech providers (OpenAI, xAI, OpenRouter, ElevenLabs) use T3 Code's HTTP proxy
        if (_selectedProvider != T3VoiceProviderKind.Environment)
        {
            await SwitchToHttpFallbackAsync();
            return;
        }

        try
        {
            string? mediaTicket = await _authClient.RequestWebSocketTicketAsync(mediaScope: true, cancellationToken);
            Uri wsUri = T3VoiceStreamProtocol.BuildVoiceWebSocketUri(_authClient.Config, mediaTicket);

            var socket = new ClientWebSocket();
            string? token = _authClient.CurrentSession?.AccessToken ?? _authClient.Config.AccessToken;
            if (!string.IsNullOrWhiteSpace(token))
            {
                socket.Options.SetRequestHeader("Authorization", $"Bearer {token}");
            }

            await socket.ConnectAsync(wsUri, cancellationToken);

            _socket = socket;
            _sessionCts = new CancellationTokenSource();
            _readyTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _finishedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _receiveTask = Task.Run(() => ReceiveLoopAsync(socket, _sessionCts.Token), CancellationToken.None);

            await SendTextAsync(T3VoiceStreamProtocol.EncodeStart(sampleRateHz, partialText: true), cancellationToken);

            using var readyTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readyTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            using CancellationTokenRegistration reg = readyTimeout.Token.Register(() => _readyTcs.TrySetResult(false));

            bool ready = await _readyTcs.Task;
            if (!ready)
            {
                await SwitchToHttpFallbackAsync();
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            await SwitchToHttpFallbackAsync();
        }
    }

    public async Task SendAudioChunkAsync(ReadOnlyMemory<byte> pcm16MonoChunk, CancellationToken cancellationToken)
    {
        if (pcm16MonoChunk.IsEmpty)
        {
            return;
        }

        if (_usingHttpFallback)
        {
            _fallbackPcmBuffer?.Write(pcm16MonoChunk.Span);
            return;
        }

        ClientWebSocket? socket = _socket;
        if (socket is null || socket.State != WebSocketState.Open)
        {
            return;
        }

        int offset = 0;
        while (offset < pcm16MonoChunk.Length)
        {
            int sliceLen = Math.Min(T3VoiceStreamProtocol.MaxBinaryChunkBytes, pcm16MonoChunk.Length - offset);
            ReadOnlyMemory<byte> slice = pcm16MonoChunk.Slice(offset, sliceLen);

            await _sendLock.WaitAsync(cancellationToken);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.SendAsync(slice, WebSocketMessageType.Binary, endOfMessage: true, cancellationToken);
                }
            }
            finally
            {
                _sendLock.Release();
            }

            offset += sliceLen;
        }
    }

    public async Task<string> FinishStreamingSessionAsync(CancellationToken cancellationToken)
    {
        if (_usingHttpFallback)
        {
            byte[] pcm = _fallbackPcmBuffer?.ToArray() ?? Array.Empty<byte>();
            await ResetSessionAsync();
            if (pcm.Length == 0)
            {
                return string.Empty;
            }

            string text = await _httpFallback.TranscribePcm16ViaT3HttpAsync(
                pcm,
                _sampleRateHz,
                _selectedProvider,
                _openRouterModel,
                cancellationToken);
            TranscriptUpdated?.Invoke(new VoiceTranscriptUpdate(1, text, string.Empty, IsFinal: true));
            return text;
        }

        ClientWebSocket? socket = _socket;
        TaskCompletionSource<string>? finishedTcs = _finishedTcs;
        if (socket is null || finishedTcs is null || socket.State != WebSocketState.Open)
        {
            await ResetSessionAsync();
            return _latestText;
        }

        await SendTextAsync(T3VoiceStreamProtocol.EncodeFinish(), cancellationToken);

        using var finishTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        finishTimeout.CancelAfter(TimeSpan.FromSeconds(12));
        using CancellationTokenRegistration reg = finishTimeout.Token.Register(() => finishedTcs.TrySetResult(_latestText));

        string finalText = await finishedTcs.Task;
        await ResetSessionAsync();
        return finalText.Trim();
    }

    public async Task CancelStreamingSessionAsync(CancellationToken cancellationToken)
    {
        if (!_usingHttpFallback && _socket is { State: WebSocketState.Open })
        {
            try
            {
                await SendTextAsync(T3VoiceStreamProtocol.EncodeCancel(), cancellationToken);
            }
            catch
            {
                // Ignore cancellation send errors.
            }
        }

        await ResetSessionAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await ResetSessionAsync();
        _sendLock.Dispose();
    }

    private async Task SwitchToHttpFallbackAsync()
    {
        await ResetSessionAsync();
        _usingHttpFallback = true;
        _fallbackPcmBuffer = new MemoryStream(64 * 1024);
    }

    private async Task SendTextAsync(string text, CancellationToken cancellationToken)
    {
        ClientWebSocket? socket = _socket;
        if (socket is null || socket.State != WebSocketState.Open)
        {
            return;
        }

        byte[] payload = Encoding.UTF8.GetBytes(text);
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                await socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[8192];
        using var ms = new MemoryStream();

        try
        {
            while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                ms.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, cancellationToken);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return;
                    }

                    if (result.Count > 0)
                    {
                        ms.Write(buffer, 0, result.Count);
                    }
                }
                while (!result.EndOfMessage);

                if (result.MessageType != WebSocketMessageType.Text || ms.Length == 0)
                {
                    continue;
                }

                string json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                VoiceServerMessage msg = T3VoiceStreamProtocol.DecodeServerMessage(json);
                switch (msg.Kind)
                {
                    case VoiceServerMessageKind.Ready:
                        _readyTcs?.TrySetResult(true);
                        break;

                    case VoiceServerMessageKind.Update when msg.Update is not null:
                        _latestText = msg.Update.FullText;
                        TranscriptUpdated?.Invoke(msg.Update);
                        break;

                    case VoiceServerMessageKind.Finished:
                        string finalText = msg.FinalText ?? _latestText;
                        _latestText = finalText;
                        if (msg.Update is not null)
                        {
                            TranscriptUpdated?.Invoke(msg.Update);
                        }

                        _finishedTcs?.TrySetResult(finalText);
                        return;

                    case VoiceServerMessageKind.Error:
                        _readyTcs?.TrySetResult(false);
                        _finishedTcs?.TrySetException(new InvalidOperationException(msg.ErrorMessage ?? "Voice error."));
                        return;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal close.
        }
        catch
        {
            _readyTcs?.TrySetResult(false);
            _finishedTcs?.TrySetResult(_latestText);
        }
    }

    private async Task ResetSessionAsync()
    {
        if (_sessionCts is not null)
        {
            await _sessionCts.CancelAsync();
            _sessionCts.Dispose();
            _sessionCts = null;
        }

        if (_socket is not null)
        {
            try
            {
                if (_socket.State == WebSocketState.Open)
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);
                }
            }
            catch
            {
                // Ignore teardown socket exceptions.
            }

            _socket.Dispose();
            _socket = null;
        }

        if (_receiveTask is not null)
        {
            try { await _receiveTask; } catch { }
            _receiveTask = null;
        }

        _fallbackPcmBuffer?.Dispose();
        _fallbackPcmBuffer = null;
        _readyTcs = null;
        _finishedTcs = null;
        _usingHttpFallback = false;
    }
}
