using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VrT3Code.Protocol.Rpc;

/// <summary>
/// Full-duplex Effect RPC WebSocket client supporting unary calls, streaming subscriptions with Ack flow-control,
/// and 20-second heartbeat Ping/Pong keepalive.
/// </summary>
public sealed class EffectRpcWebSocketClient : IAsyncDisposable
{
    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _pendingCalls = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Func<JsonElement, ValueTask>> _streamHandlers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Action> _streamExitCallbacks = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _lifetimeCts = new();

    private long _requestCounter;
    private Task? _receiveLoopTask;
    private Task? _pingLoopTask;

    public event Action<Exception?>? Disconnected;

    public bool IsConnected => _socket.State == WebSocketState.Open;

    public async Task ConnectAsync(Uri wsUri, string? bearerToken, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            _socket.Options.SetRequestHeader("Authorization", $"Bearer {bearerToken}");
        }

        _socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await _socket.ConnectAsync(wsUri, cancellationToken);

        _receiveLoopTask = Task.Run(() => ReceiveLoopAsync(_lifetimeCts.Token), CancellationToken.None);
        _pingLoopTask = Task.Run(() => PingLoopAsync(_lifetimeCts.Token), CancellationToken.None);
    }

    public async Task<JsonElement> CallAsync(string methodTag, JsonNode? payload, CancellationToken cancellationToken)
    {
        string requestId = NextRequestId();
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingCalls[requestId] = tcs;

        using CancellationTokenRegistration reg = cancellationToken.Register(() =>
        {
            if (_pendingCalls.TryRemove(requestId, out var pending))
            {
                pending.TrySetCanceled(cancellationToken);
            }
        });

        try
        {
            await SendTextAsync(EffectRpcFrameCodec.EncodeRequest(requestId, methodTag, payload), cancellationToken);
            return await tcs.Task;
        }
        catch
        {
            _pendingCalls.TryRemove(requestId, out _);
            throw;
        }
    }

    public async Task<string> SubscribeAsync(
        string methodTag,
        JsonNode? payload,
        Func<JsonElement, ValueTask> onChunk,
        CancellationToken cancellationToken,
        Action? onStreamExit = null)
    {
        string requestId = NextRequestId();
        _streamHandlers[requestId] = onChunk;
        if (onStreamExit is not null)
        {
            _streamExitCallbacks[requestId] = onStreamExit;
        }

        try
        {
            await SendTextAsync(EffectRpcFrameCodec.EncodeRequest(requestId, methodTag, payload), cancellationToken);
            return requestId;
        }
        catch
        {
            _streamHandlers.TryRemove(requestId, out _);
            _streamExitCallbacks.TryRemove(requestId, out _);
            throw;
        }
    }

    public async Task UnsubscribeAsync(string requestId, CancellationToken cancellationToken)
    {
        _streamHandlers.TryRemove(requestId, out _);
        _streamExitCallbacks.TryRemove(requestId, out _);
        if (IsConnected)
        {
            await SendTextAsync(EffectRpcFrameCodec.EncodeInterrupt(requestId), cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifetimeCts.CancelAsync();

        try
        {
            if (_socket.State == WebSocketState.Open || _socket.State == WebSocketState.CloseReceived)
            {
                using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "shutdown", closeCts.Token);
            }
        }
        catch
        {
            // Ignore close handshake errors during teardown.
        }

        if (_receiveLoopTask is not null)
        {
            try { await _receiveLoopTask; } catch { }
        }

        if (_pingLoopTask is not null)
        {
            try { await _pingLoopTask; } catch { }
        }

        FailAllPending(new OperationCanceledException("RPC client disposed."));
        _socket.Dispose();
        _sendLock.Dispose();
        _lifetimeCts.Dispose();
    }

    private string NextRequestId() => Interlocked.Increment(ref _requestCounter).ToString();

    private async Task SendTextAsync(string text, CancellationToken cancellationToken)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            if (_socket.State != WebSocketState.Open)
            {
                throw new WebSocketException("WebSocket is not open.");
            }

            await _socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[16 * 1024];
        using var messageStream = new MemoryStream();
        Exception? fault = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested && _socket.State == WebSocketState.Open)
            {
                messageStream.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await _socket.ReceiveAsync(buffer, cancellationToken);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        return;
                    }

                    if (result.Count > 0)
                    {
                        messageStream.Write(buffer, 0, result.Count);
                    }
                }
                while (!result.EndOfMessage);

                if (result.MessageType != WebSocketMessageType.Text || messageStream.Length == 0)
                {
                    continue;
                }

                string json = Encoding.UTF8.GetString(messageStream.GetBuffer(), 0, (int)messageStream.Length);
                await HandleFrameAsync(json, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            fault = ex;
        }
        finally
        {
            FailAllPending(fault ?? new WebSocketException("WebSocket disconnected."));
            Disconnected?.Invoke(fault);
        }
    }

    private async Task HandleFrameAsync(string json, CancellationToken cancellationToken)
    {
        EffectRpcServerFrame frame = EffectRpcFrameCodec.DecodeServerFrame(json);
        if (frame.Kind == EffectRpcServerFrameKind.Pong || string.IsNullOrEmpty(frame.RequestId))
        {
            return;
        }

        if (frame.Kind == EffectRpcServerFrameKind.Chunk)
        {
            if (_streamHandlers.TryGetValue(frame.RequestId, out Func<JsonElement, ValueTask>? handler))
            {
                foreach (JsonElement val in frame.ChunkValues)
                {
                    await handler(val);
                }

                if (IsConnected)
                {
                    await SendTextAsync(EffectRpcFrameCodec.EncodeAck(frame.RequestId), cancellationToken);
                }
            }

            return;
        }

        if (frame.Kind == EffectRpcServerFrameKind.Exit)
        {
            _streamHandlers.TryRemove(frame.RequestId, out _);
            if (_streamExitCallbacks.TryRemove(frame.RequestId, out Action? onExit))
            {
                onExit();
            }

            if (_pendingCalls.TryRemove(frame.RequestId, out TaskCompletionSource<JsonElement>? tcs))
            {
                if (frame.IsSuccessExit)
                {
                    JsonElement value = frame.ExitElement.HasValue &&
                                        frame.ExitElement.Value.TryGetProperty("value", out JsonElement v)
                        ? v.Clone()
                        : default;
                    tcs.TrySetResult(value);
                }
                else
                {
                    tcs.TrySetException(new InvalidOperationException(frame.FailureMessage ?? "T3 Code RPC failed."));
                }
            }
        }
    }

    private async Task PingLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (IsConnected)
                {
                    await SendTextAsync(EffectRpcFrameCodec.EncodePing(), cancellationToken);
                }
            }
        }
        catch
        {
            // Loop ends on disconnect or disposal.
        }
    }

    private void FailAllPending(Exception ex)
    {
        foreach (string key in _pendingCalls.Keys)
        {
            if (_pendingCalls.TryRemove(key, out TaskCompletionSource<JsonElement>? tcs))
            {
                tcs.TrySetException(ex);
            }
        }

        _streamHandlers.Clear();
        _streamExitCallbacks.Clear();
    }
}
