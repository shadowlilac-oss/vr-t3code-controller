using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;

namespace VrT3Code.Audio.Capture;

/// <summary>
/// Orchestrates microphone capture, VRChat OSC mute lease, and T3 Code integrated STT streaming.
/// </summary>
public sealed class VoicePipelineCoordinator : IAsyncDisposable
{
    private readonly IMicrophoneCapture _mic;
    private readonly IVoiceInputClient _voiceClient;
    private readonly IVrcMuteBridge _muteBridge;
    private readonly int _sampleRateHz;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IAsyncDisposable? _activeMuteLease;
    private VoiceSessionState _state = VoiceSessionState.Idle;
    private CancellationTokenSource? _activeCts;

    public VoicePipelineCoordinator(
        IMicrophoneCapture mic,
        IVoiceInputClient voiceClient,
        IVrcMuteBridge muteBridge,
        int sampleRateHz = 16000)
    {
        _mic = mic;
        _voiceClient = voiceClient;
        _muteBridge = muteBridge;
        _sampleRateHz = sampleRateHz;

        _mic.Pcm16ChunkCaptured += OnPcmChunkCaptured;
        _mic.InputLevelChanged += OnInputLevelChanged;
        _voiceClient.TranscriptUpdated += OnTranscriptUpdated;
    }

    public event Action<VoiceSessionState>? StateChanged;

    public VoiceSessionState CurrentState => _state;

    public bool IsActive => _state.State is VoiceCaptureState.Connecting or VoiceCaptureState.Recording or VoiceCaptureState.Transcribing;

    public IReadOnlyList<AudioInputDeviceInfo> ListInputDevices() => _mic.ListInputDevices();

    public void SelectMicrophone(string? deviceId) => _mic.SelectDevice(deviceId);

    public void ConfigureVoiceProvider(T3VoiceProviderKind provider, string? openRouterModel = null) =>
        _voiceClient.ConfigureProvider(provider, openRouterModel);

    public async Task StartRecordingAsync(
        VoiceTargetKind targetKind,
        string? targetThreadId,
        string? targetRequestId,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (IsActive)
            {
                return;
            }

            _activeCts?.Dispose();
            _activeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            SetState(new VoiceSessionState(
                VoiceCaptureState.Connecting,
                targetKind,
                targetThreadId,
                targetRequestId,
                string.Empty,
                string.Empty,
                0f,
                null));

            _activeMuteLease = await _muteBridge.AcquireMuteLeaseAsync(_activeCts.Token);
            await _voiceClient.StartStreamingSessionAsync(_sampleRateHz, _activeCts.Token);

            try
            {
                _mic.Start(_sampleRateHz);
            }
            catch
            {
                // Allow demo / headless setups without a physical mic to continue streaming voice simulation.
            }

            SetState(_state with { State = VoiceCaptureState.Recording });
        }
        catch (Exception ex)
        {
            await ReleaseResourcesLockedAsync();
            SetState(VoiceSessionState.Idle with
            {
                State = VoiceCaptureState.Error,
                ErrorMessage = ex.Message,
            });
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> StopAndFinalizeAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_state.State is not (VoiceCaptureState.Recording or VoiceCaptureState.Connecting))
            {
                return string.Empty;
            }

            _mic.Stop();
            SetState(_state with { State = VoiceCaptureState.Transcribing, InputLevel = 0f });

            string finalTranscript = await _voiceClient.FinishStreamingSessionAsync(cancellationToken);
            await ReleaseResourcesLockedAsync();

            SetState(VoiceSessionState.Idle);
            return finalTranscript.Trim();
        }
        catch (Exception ex)
        {
            await ReleaseResourcesLockedAsync();
            SetState(VoiceSessionState.Idle with
            {
                State = VoiceCaptureState.Error,
                ErrorMessage = ex.Message,
            });
            return string.Empty;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CancelAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _mic.Stop();
            try
            {
                await _voiceClient.CancelStreamingSessionAsync(cancellationToken);
            }
            catch
            {
                // Ignore cancellation transport failures.
            }

            await ReleaseResourcesLockedAsync();
            SetState(VoiceSessionState.Idle);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _mic.Pcm16ChunkCaptured -= OnPcmChunkCaptured;
        _mic.InputLevelChanged -= OnInputLevelChanged;
        _voiceClient.TranscriptUpdated -= OnTranscriptUpdated;

        await CancelAsync(CancellationToken.None);
        _mic.Dispose();
        await _voiceClient.DisposeAsync();
        await _muteBridge.DisposeAsync();
        _gate.Dispose();
    }

    private void OnPcmChunkCaptured(ReadOnlyMemory<byte> chunk)
    {
        if (_state.State != VoiceCaptureState.Recording || _activeCts is null)
        {
            return;
        }

        CancellationToken token = _activeCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await _voiceClient.SendAudioChunkAsync(chunk, token);
            }
            catch
            {
                // Stream errors are surfaced on finish.
            }
        }, CancellationToken.None);
    }

    private void OnInputLevelChanged(float level)
    {
        if (_state.State == VoiceCaptureState.Recording)
        {
            SetState(_state with { InputLevel = level });
        }
    }

    private void OnTranscriptUpdated(VoiceTranscriptUpdate update)
    {
        if (_state.State is VoiceCaptureState.Recording or VoiceCaptureState.Transcribing)
        {
            SetState(_state with
            {
                CommittedText = update.CommittedText,
                TentativeText = update.TentativeText,
            });
        }
    }

    private async Task ReleaseResourcesLockedAsync()
    {
        _mic.Stop();
        if (_activeMuteLease is not null)
        {
            await _activeMuteLease.DisposeAsync();
            _activeMuteLease = null;
        }

        _activeCts?.Dispose();
        _activeCts = null;
    }

    private void SetState(VoiceSessionState next)
    {
        _state = next;
        StateChanged?.Invoke(next);
    }
}
