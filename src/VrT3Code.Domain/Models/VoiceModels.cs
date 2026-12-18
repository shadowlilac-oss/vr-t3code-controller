namespace VrT3Code.Domain.Models;

public enum VoiceCaptureState
{
    Idle = 0,
    Connecting = 1,
    Recording = 2,
    Transcribing = 3,
    Error = 4,
}

public enum VoiceTargetKind
{
    None = 0,
    ThreadMessage = 1,
    QuestionCustomAnswer = 2,
    NewThreadDraft = 3,
}

/// <summary>
/// Voice transcription provider routed strictly through T3 Code's server.
/// </summary>
public enum T3VoiceProviderKind
{
    Environment = 0,
    OpenAi = 1,
    Xai = 2,
    OpenRouter = 3,
    ElevenLabs = 4,
}

public sealed record AudioInputDeviceInfo(
    string DeviceId,
    string Name,
    bool IsDefault);

public sealed record T3VoiceProviderOption(
    T3VoiceProviderKind Kind,
    string Id,
    string DisplayName,
    bool IsConfigured);

public sealed record VoiceTranscriptUpdate(
    int Revision,
    string CommittedText,
    string TentativeText,
    bool IsFinal)
{
    public string FullText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(CommittedText))
            {
                return TentativeText.Trim();
            }

            if (string.IsNullOrWhiteSpace(TentativeText))
            {
                return CommittedText.Trim();
            }

            return $"{CommittedText.Trim()} {TentativeText.Trim()}";
        }
    }
}

public sealed record VoiceServiceStatus(
    bool Available,
    bool SupportsStreamingWs,
    string? ProviderLabel,
    string? UnavailableReason,
    IReadOnlyList<T3VoiceProviderOption>? AvailableProviders = null);

public sealed record VoiceSessionState(
    VoiceCaptureState State,
    VoiceTargetKind TargetKind,
    string? TargetThreadId,
    string? TargetRequestId,
    string CommittedText,
    string TentativeText,
    float InputLevel,
    string? ErrorMessage)
{
    public static VoiceSessionState Idle { get; } = new(
        VoiceCaptureState.Idle,
        VoiceTargetKind.None,
        null,
        null,
        string.Empty,
        string.Empty,
        0f,
        null);

    public string CombinedTranscript =>
        new VoiceTranscriptUpdate(0, CommittedText, TentativeText, false).FullText;
}

public static class T3VoiceProviderParser
{
    public static T3VoiceProviderKind Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return T3VoiceProviderKind.Environment;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "openai" => T3VoiceProviderKind.OpenAi,
            "xai" or "grok" => T3VoiceProviderKind.Xai,
            "openrouter" => T3VoiceProviderKind.OpenRouter,
            "elevenlabs" => T3VoiceProviderKind.ElevenLabs,
            _ => T3VoiceProviderKind.Environment,
        };
    }

    public static string ToId(T3VoiceProviderKind kind) => kind switch
    {
        T3VoiceProviderKind.OpenAi => "openai",
        T3VoiceProviderKind.Xai => "xai",
        T3VoiceProviderKind.OpenRouter => "openrouter",
        T3VoiceProviderKind.ElevenLabs => "elevenlabs",
        _ => "environment",
    };

    public static string ToDisplayName(T3VoiceProviderKind kind) => kind switch
    {
        T3VoiceProviderKind.OpenAi => "OpenAI (via T3 Code)",
        T3VoiceProviderKind.Xai => "Grok Voice Transcribe (via T3 Code)",
        T3VoiceProviderKind.OpenRouter => "OpenRouter (via T3 Code)",
        T3VoiceProviderKind.ElevenLabs => "ElevenLabs (via T3 Code)",
        _ => "T3 Code Server Default",
    };
}
