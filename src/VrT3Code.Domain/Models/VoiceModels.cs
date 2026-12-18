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
    string? UnavailableReason);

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
