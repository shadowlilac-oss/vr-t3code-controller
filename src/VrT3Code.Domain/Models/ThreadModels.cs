namespace VrT3Code.Domain.Models;

public enum ThreadActivityStatus
{
    Idle = 0,
    Working = 1,
    NeedsApproval = 2,
    NeedsInput = 3,
    Stopped = 4,
    Done = 5,
}

public enum TurnStatus
{
    Running = 0,
    Completed = 1,
    Interrupted = 2,
    Failed = 3,
}

public sealed record ThreadSummary(
    string ThreadId,
    string EnvironmentId,
    string EnvironmentName,
    string ProjectId,
    string ProjectName,
    string ProjectMonogram,
    string ProjectAccentHex,
    string Title,
    ProviderKind Provider,
    string ModelName,
    ThreadActivityStatus Status,
    DateTimeOffset? ActiveTurnStartedAt,
    DateTimeOffset LastUpdatedAt,
    int PendingRequestCount,
    bool HasUnreadOutput,
    bool IsSettled = false,
    string? ProviderLabelOverride = null);

public sealed record ThreadTurn(
    string TurnId,
    int TurnIndex,
    TurnStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? WorkingSummaryLabel,
    IReadOnlyList<TurnEntry> Entries);

public sealed record ThreadDetail(
    string ThreadId,
    IReadOnlyList<ThreadTurn> Turns,
    bool IsStreaming,
    DateTimeOffset LastSyncedAt);
