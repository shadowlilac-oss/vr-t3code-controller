using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

public enum DrawerMode
{
    Closed = 0,
    Thread = 1,
    NewThread = 2,
    PendingOverride = 3,
}

public sealed record NewThreadDraftState(
    string? SelectedEnvironmentId,
    string? SelectedProjectId,
    ProviderKind SelectedProvider,
    string PromptText)
{
    public static NewThreadDraftState Empty { get; } = new(null, null, ProviderKind.Antigravity, string.Empty);
}

public sealed record QuestionDraftState(
    string RequestId,
    int ActiveQuestionIndex,
    IReadOnlyDictionary<string, IReadOnlyList<string>> SelectedOptionLabelsByQuestionId,
    IReadOnlyDictionary<string, string> CustomAnswerByQuestionId)
{
    public static QuestionDraftState Create(string requestId) => new(
        requestId,
        0,
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal),
        new Dictionary<string, string>(StringComparer.Ordinal));
}

public sealed record OverlayUiState(
    string? SelectedThreadId,
    bool IsDrawerOpen,
    bool IsNewThreadOpen,
    bool IsPeekingBehindOverride,
    int ActiveOverrideIndex,
    UsageLimitsMode LimitsMode,
    ProviderKind PinnedLimitsProvider,
    IReadOnlySet<string> ExpandedTurnIds,
    IReadOnlySet<string> CollapsedTurnIds,
    IReadOnlySet<string> ExpandedEntryIds,
    QuestionDraftState? ActiveQuestionDraft,
    NewThreadDraftState NewThreadDraft,
    VoiceSessionState VoiceSession,
    IReadOnlyList<DoneThreadNotification> DoneNotifications,
    IReadOnlySet<string> DismissedDoneThreadIds,
    IReadOnlyDictionary<string, ThreadActivityStatus> LastObservedThreadStatuses,
    string? StatusBanner)
{
    public static OverlayUiState Initial { get; } = new(
        SelectedThreadId: null,
        IsDrawerOpen: true,
        IsNewThreadOpen: false,
        IsPeekingBehindOverride: false,
        ActiveOverrideIndex: 0,
        LimitsMode: UsageLimitsMode.Active,
        PinnedLimitsProvider: ProviderKind.Antigravity,
        ExpandedTurnIds: new HashSet<string>(StringComparer.Ordinal),
        CollapsedTurnIds: new HashSet<string>(StringComparer.Ordinal),
        ExpandedEntryIds: new HashSet<string>(StringComparer.Ordinal),
        ActiveQuestionDraft: null,
        NewThreadDraft: NewThreadDraftState.Empty,
        VoiceSession: VoiceSessionState.Idle,
        DoneNotifications: Array.Empty<DoneThreadNotification>(),
        DismissedDoneThreadIds: new HashSet<string>(StringComparer.Ordinal),
        LastObservedThreadStatuses: new Dictionary<string, ThreadActivityStatus>(StringComparer.Ordinal),
        StatusBanner: null);

    public DrawerMode ResolveDrawerMode(int pendingCount)
    {
        if (!IsDrawerOpen)
        {
            return DrawerMode.Closed;
        }

        if (IsNewThreadOpen)
        {
            return DrawerMode.NewThread;
        }

        if (pendingCount > 0 && !IsPeekingBehindOverride)
        {
            return DrawerMode.PendingOverride;
        }

        return DrawerMode.Thread;
    }
}

public sealed record BackendSnapshot(
    bool IsConnected,
    string ConnectionLabel,
    bool IsDemoMode,
    IReadOnlyList<EnvironmentSummary> Environments,
    IReadOnlyList<ProjectSummary> Projects,
    IReadOnlyList<ProviderSummary> Providers,
    IReadOnlyList<ThreadSummary> Threads,
    IReadOnlyDictionary<string, ThreadDetail> ThreadDetails,
    IReadOnlyList<PendingInputItem> PendingInputs,
    IReadOnlyDictionary<ProviderKind, ProviderUsageSnapshot> UsageByProvider,
    VoiceServiceStatus VoiceStatus,
    DateTimeOffset UpdatedAt)
{
    public static BackendSnapshot Empty { get; } = new(
        IsConnected: false,
        ConnectionLabel: "Disconnected",
        IsDemoMode: false,
        Environments: Array.Empty<EnvironmentSummary>(),
        Projects: Array.Empty<ProjectSummary>(),
        Providers: Array.Empty<ProviderSummary>(),
        Threads: Array.Empty<ThreadSummary>(),
        ThreadDetails: new Dictionary<string, ThreadDetail>(StringComparer.Ordinal),
        PendingInputs: Array.Empty<PendingInputItem>(),
        UsageByProvider: new Dictionary<ProviderKind, ProviderUsageSnapshot>(),
        VoiceStatus: new VoiceServiceStatus(false, false, null, "Not connected to T3 Code."),
        UpdatedAt: DateTimeOffset.UtcNow);
}
