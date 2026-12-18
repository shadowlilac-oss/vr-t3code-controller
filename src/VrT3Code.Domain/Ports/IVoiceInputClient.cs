using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.Ports;

/// <summary>
/// Voice-to-text client strictly routed through T3 Code's integrated STT endpoints
/// (/ws/voice streaming or /api/voice/transcribe). Zero local random models.
/// </summary>
public interface IVoiceInputClient : IAsyncDisposable
{
    event Action<VoiceTranscriptUpdate>? TranscriptUpdated;

    T3VoiceProviderKind SelectedProvider { get; }

    void ConfigureProvider(T3VoiceProviderKind provider, string? openRouterModel = null);

    Task<VoiceServiceStatus> CheckStatusAsync(CancellationToken cancellationToken);

    Task StartStreamingSessionAsync(int sampleRateHz, CancellationToken cancellationToken);

    Task SendAudioChunkAsync(ReadOnlyMemory<byte> pcm16MonoChunk, CancellationToken cancellationToken);

    Task<string> FinishStreamingSessionAsync(CancellationToken cancellationToken);

    Task CancelStreamingSessionAsync(CancellationToken cancellationToken);
}
