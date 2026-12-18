namespace VrT3Code.Domain.Models;

public enum UsageLimitsMode
{
    Active = 0,
    Pinned = 1,
}

public sealed record UsageLimitWindow(
    string WindowId,
    string Label,
    double UsedPercent,
    double? PacePercent,
    DateTimeOffset? ResetsAt,
    TimeSpan? WindowDuration,
    string? ResetTextOverride = null);

public sealed record ProviderUsageSnapshot(
    ProviderKind Provider,
    string ProviderDisplayName,
    IReadOnlyList<UsageLimitWindow> Windows,
    DateTimeOffset UpdatedAt);
