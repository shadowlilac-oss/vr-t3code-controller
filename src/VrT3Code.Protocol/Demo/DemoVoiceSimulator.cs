using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;

namespace VrT3Code.Protocol.Demo;

/// <summary>
/// Simulates T3 Code's /ws/voice incremental committed + tentative streaming transcripts in --demo mode.
/// </summary>
public sealed class DemoVoiceSimulator : IVoiceInputClient
{
    private static readonly string[] SampleUtterances =
    {
        "Re-run the session cache integration tests on build-linux and report latency",
        "Keep normal glance fade unless there is an approval request waiting",
        "Check whether the OpenVR overlay submits curved textures without clipping",
    };

    private CancellationTokenSource? _cts;
    private Task? _streamTask;
    private int _utteranceIndex;
    private string _currentTranscript = string.Empty;

    public event Action<VoiceTranscriptUpdate>? TranscriptUpdated;

    public T3VoiceProviderKind SelectedProvider { get; private set; } = T3VoiceProviderKind.Environment;

    public void ConfigureProvider(T3VoiceProviderKind provider, string? openRouterModel = null)
    {
        SelectedProvider = provider;
    }

    public Task<VoiceServiceStatus> CheckStatusAsync(CancellationToken cancellationToken)
    {
        var options = new T3VoiceProviderOption[]
        {
            new(T3VoiceProviderKind.Environment, "environment", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Environment), true),
            new(T3VoiceProviderKind.OpenAi, "openai", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.OpenAi), true),
            new(T3VoiceProviderKind.Xai, "xai", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.Xai), false),
            new(T3VoiceProviderKind.OpenRouter, "openrouter", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.OpenRouter), false),
            new(T3VoiceProviderKind.ElevenLabs, "elevenlabs", T3VoiceProviderParser.ToDisplayName(T3VoiceProviderKind.ElevenLabs), false),
        };
        return Task.FromResult(new VoiceServiceStatus(true, true, T3VoiceProviderParser.ToDisplayName(SelectedProvider), null, options));
    }

    public Task StartStreamingSessionAsync(int sampleRateHz, CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        string phrase = SampleUtterances[_utteranceIndex++ % SampleUtterances.Length];
        _currentTranscript = phrase;
        _streamTask = Task.Run(() => StreamPhraseAsync(phrase, _cts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public Task SendAudioChunkAsync(ReadOnlyMemory<byte> pcm16MonoChunk, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public async Task<string> FinishStreamingSessionAsync(CancellationToken cancellationToken)
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
        }

        if (_streamTask is not null)
        {
            try { await _streamTask; } catch { }
        }

        string finalText = _currentTranscript;
        TranscriptUpdated?.Invoke(new VoiceTranscriptUpdate(99, finalText, string.Empty, IsFinal: true));
        return finalText;
    }

    public async Task CancelStreamingSessionAsync(CancellationToken cancellationToken)
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
        }

        if (_streamTask is not null)
        {
            try { await _streamTask; } catch { }
        }

        _currentTranscript = string.Empty;
    }

    public async ValueTask DisposeAsync()
    {
        await CancelStreamingSessionAsync(CancellationToken.None);
        _cts?.Dispose();
    }

    private async Task StreamPhraseAsync(string phrase, CancellationToken cancellationToken)
    {
        string[] words = phrase.Split(' ');
        int rev = 0;

        for (int i = 1; i <= words.Length; i++)
        {
            await Task.Delay(240, cancellationToken);
            int committedCount = Math.Max(0, i - 2);
            string committed = string.Join(' ', words.Take(committedCount));
            string tentative = string.Join(' ', words.Skip(committedCount).Take(i - committedCount));
            rev++;
            TranscriptUpdated?.Invoke(new VoiceTranscriptUpdate(rev, committed, tentative, IsFinal: false));
        }
    }
}
