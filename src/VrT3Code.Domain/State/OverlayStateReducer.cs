using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

/// <summary>
/// Pure UI state transitions for the wrist overlay.
/// Enforces FIFO override selection, peek/return behavior, turn/tool fold toggles,
/// and T3 Code's strict allowCustomAnswer mutual-exclusion rules.
/// </summary>
public static class OverlayStateReducer
{
    public static OverlayUiState ReconcileWithSnapshot(OverlayUiState state, BackendSnapshot snapshot)
    {
        IReadOnlyList<ThreadSummary> ordered = ThreadOrderingPolicy.OrderForWristBar(snapshot.Threads);
        string? selectedThreadId = state.SelectedThreadId;
        if (selectedThreadId is null || !ordered.Any(t => t.ThreadId == selectedThreadId))
        {
            selectedThreadId = ordered.Count > 0 ? ordered[0].ThreadId : null;
        }

        // Clear dismissed flag if a thread restarts working so future Done transitions notify again
        var dismissed = new HashSet<string>(state.DismissedDoneThreadIds, StringComparer.Ordinal);
        foreach (ThreadSummary t in snapshot.Threads)
        {
            if (t.Status != ThreadActivityStatus.Done)
            {
                dismissed.Remove(t.ThreadId);
            }
        }

        IReadOnlyList<DoneThreadNotification> notifications = ThreadOrderingPolicy.ReconcileDoneNotifications(
            state.DoneNotifications,
            state.LastObservedThreadStatuses,
            dismissed,
            snapshot.Threads);

        var observedStatuses = new Dictionary<string, ThreadActivityStatus>(snapshot.Threads.Count, StringComparer.Ordinal);
        foreach (ThreadSummary t in snapshot.Threads)
        {
            observedStatuses[t.ThreadId] = t.Status;
        }

        int pendingCount = snapshot.PendingInputs.Count;
        int overrideIndex = pendingCount == 0
            ? 0
            : Math.Clamp(state.ActiveOverrideIndex, 0, pendingCount - 1);

        bool peeking = pendingCount > 0 && state.IsPeekingBehindOverride;

        QuestionDraftState? draft = state.ActiveQuestionDraft;
        if (pendingCount > 0)
        {
            PendingInputItem activePending = snapshot.PendingInputs[overrideIndex];
            if (activePending.Kind == PendingRequestKind.UserInput)
            {
                if (draft is null || !string.Equals(draft.RequestId, activePending.RequestId, StringComparison.Ordinal))
                {
                    draft = QuestionDraftState.Create(activePending.RequestId);
                }
            }
            else
            {
                draft = null;
            }
        }
        else
        {
            draft = null;
        }

        NewThreadDraftState newThreadDraft = EnsureValidNewThreadSelections(state.NewThreadDraft, snapshot);

        return state with
        {
            SelectedThreadId = selectedThreadId,
            ActiveOverrideIndex = overrideIndex,
            IsPeekingBehindOverride = peeking,
            ActiveQuestionDraft = draft,
            NewThreadDraft = newThreadDraft,
            DoneNotifications = notifications,
            DismissedDoneThreadIds = dismissed,
            LastObservedThreadStatuses = observedStatuses,
        };
    }

    /// <summary>
    /// Hides the notification banner ONLY. Does NOT settle the underlying thread.
    /// </summary>
    public static OverlayUiState DismissDoneNotification(OverlayUiState state, string threadId)
    {
        var dismissed = new HashSet<string>(state.DismissedDoneThreadIds, StringComparer.Ordinal) { threadId };
        DoneThreadNotification[] remaining = state.DoneNotifications
            .Where(n => !string.Equals(n.ThreadId, threadId, StringComparison.Ordinal))
            .ToArray();

        return state with
        {
            DoneNotifications = remaining,
            DismissedDoneThreadIds = dismissed,
        };
    }

    public static OverlayUiState SelectThread(OverlayUiState state, string threadId, bool hasPendingInputs)
    {
        bool sameThread = string.Equals(state.SelectedThreadId, threadId, StringComparison.Ordinal);
        if (sameThread && state.IsDrawerOpen && !state.IsNewThreadOpen && (!hasPendingInputs || state.IsPeekingBehindOverride))
        {
            return state with { IsDrawerOpen = false };
        }

        return state with
        {
            SelectedThreadId = threadId,
            IsDrawerOpen = true,
            IsNewThreadOpen = false,
            IsPeekingBehindOverride = hasPendingInputs,
        };
    }

    public static OverlayUiState ToggleNewThreadDrawer(OverlayUiState state, BackendSnapshot snapshot)
    {
        if (state.IsDrawerOpen && state.IsNewThreadOpen)
        {
            return state with { IsNewThreadOpen = false };
        }

        return state with
        {
            IsDrawerOpen = true,
            IsNewThreadOpen = true,
            NewThreadDraft = EnsureValidNewThreadSelections(state.NewThreadDraft, snapshot),
        };
    }

    public static OverlayUiState CloseDrawer(OverlayUiState state)
    {
        return state with
        {
            IsDrawerOpen = false,
            IsNewThreadOpen = false,
        };
    }

    public static OverlayUiState PeekBehindOverride(OverlayUiState state, string? overrideThreadId)
    {
        return state with
        {
            IsDrawerOpen = true,
            IsNewThreadOpen = false,
            IsPeekingBehindOverride = true,
            SelectedThreadId = overrideThreadId ?? state.SelectedThreadId,
        };
    }

    public static OverlayUiState ReturnToPendingOverride(OverlayUiState state)
    {
        return state with
        {
            IsDrawerOpen = true,
            IsNewThreadOpen = false,
            IsPeekingBehindOverride = false,
        };
    }

    public static OverlayUiState CyclePendingOverride(OverlayUiState state, int delta, int pendingCount)
    {
        if (pendingCount <= 1)
        {
            return state with { ActiveOverrideIndex = 0 };
        }

        int next = (state.ActiveOverrideIndex + delta) % pendingCount;
        if (next < 0)
        {
            next += pendingCount;
        }

        return state with
        {
            ActiveOverrideIndex = next,
            IsPeekingBehindOverride = false,
            IsNewThreadOpen = false,
            IsDrawerOpen = true,
        };
    }

    public static OverlayUiState ToggleLimitsMode(OverlayUiState state, ProviderKind? activeThreadProvider)
    {
        if (state.LimitsMode == UsageLimitsMode.Active)
        {
            return state with
            {
                LimitsMode = UsageLimitsMode.Pinned,
                PinnedLimitsProvider = activeThreadProvider ?? state.PinnedLimitsProvider,
            };
        }

        return state with { LimitsMode = UsageLimitsMode.Active };
    }

    public static OverlayUiState ToggleTurnFold(OverlayUiState state, ThreadTurn turn)
    {
        bool currentlyExpanded = TurnFoldPolicy.IsWorkLogExpanded(
            turn,
            isLatestTurn: false,
            state.ExpandedTurnIds,
            state.CollapsedTurnIds);

        var expanded = new HashSet<string>(state.ExpandedTurnIds, StringComparer.Ordinal);
        var collapsed = new HashSet<string>(state.CollapsedTurnIds, StringComparer.Ordinal);

        if (currentlyExpanded)
        {
            expanded.Remove(turn.TurnId);
            collapsed.Add(turn.TurnId);
        }
        else
        {
            collapsed.Remove(turn.TurnId);
            expanded.Add(turn.TurnId);
        }

        return state with
        {
            ExpandedTurnIds = expanded,
            CollapsedTurnIds = collapsed,
        };
    }

    public static OverlayUiState ToggleEntryExpanded(OverlayUiState state, string entryId)
    {
        var expanded = new HashSet<string>(state.ExpandedEntryIds, StringComparer.Ordinal);
        if (!expanded.Add(entryId))
        {
            expanded.Remove(entryId);
        }

        return state with { ExpandedEntryIds = expanded };
    }

    public static OverlayUiState ToggleQuestionOption(
        OverlayUiState state,
        PendingInputItem item,
        int questionIndex,
        string optionLabel)
    {
        if (item.Questions is null || questionIndex < 0 || questionIndex >= item.Questions.Count)
        {
            return state;
        }

        PendingQuestion question = item.Questions[questionIndex];
        QuestionDraftState draft = EnsureDraft(state.ActiveQuestionDraft, item.RequestId);

        var selectedMap = new Dictionary<string, IReadOnlyList<string>>(draft.SelectedOptionLabelsByQuestionId, StringComparer.Ordinal);
        var customMap = new Dictionary<string, string>(draft.CustomAnswerByQuestionId, StringComparer.Ordinal);

        // Tapping an option clears any custom answer on that question (mirrors T3 Code).
        customMap.Remove(question.QuestionId);

        if (question.MultiSelect)
        {
            var current = selectedMap.TryGetValue(question.QuestionId, out IReadOnlyList<string>? existing)
                ? new List<string>(existing)
                : new List<string>();

            int idx = current.FindIndex(x => string.Equals(x, optionLabel, StringComparison.Ordinal));
            if (idx >= 0)
            {
                current.RemoveAt(idx);
            }
            else
            {
                current.Add(optionLabel);
            }

            if (current.Count == 0)
            {
                selectedMap.Remove(question.QuestionId);
            }
            else
            {
                selectedMap[question.QuestionId] = current;
            }
        }
        else
        {
            selectedMap[question.QuestionId] = new[] { optionLabel };
        }

        return state with
        {
            ActiveQuestionDraft = draft with
            {
                ActiveQuestionIndex = questionIndex,
                SelectedOptionLabelsByQuestionId = selectedMap,
                CustomAnswerByQuestionId = customMap,
            },
        };
    }

    public static OverlayUiState SetQuestionCustomAnswer(
        OverlayUiState state,
        PendingInputItem item,
        int questionIndex,
        string customText)
    {
        if (!item.CanUseVoiceInput(questionIndex) || item.Questions is null)
        {
            return state;
        }

        PendingQuestion question = item.Questions[questionIndex];
        QuestionDraftState draft = EnsureDraft(state.ActiveQuestionDraft, item.RequestId);

        var selectedMap = new Dictionary<string, IReadOnlyList<string>>(draft.SelectedOptionLabelsByQuestionId, StringComparer.Ordinal);
        var customMap = new Dictionary<string, string>(draft.CustomAnswerByQuestionId, StringComparer.Ordinal);

        string trimmed = customText.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            customMap.Remove(question.QuestionId);
        }
        else
        {
            // Providing a custom answer clears option selection (mirrors T3 Code).
            selectedMap.Remove(question.QuestionId);
            customMap[question.QuestionId] = trimmed;
        }

        return state with
        {
            ActiveQuestionDraft = draft with
            {
                ActiveQuestionIndex = questionIndex,
                SelectedOptionLabelsByQuestionId = selectedMap,
                CustomAnswerByQuestionId = customMap,
            },
        };
    }

    public static OverlayUiState SelectQuestionStep(OverlayUiState state, PendingInputItem item, int questionIndex)
    {
        if (item.Questions is null || item.Questions.Count == 0)
        {
            return state;
        }

        QuestionDraftState draft = EnsureDraft(state.ActiveQuestionDraft, item.RequestId);
        int clamped = Math.Clamp(questionIndex, 0, item.Questions.Count - 1);
        return state with
        {
            ActiveQuestionDraft = draft with { ActiveQuestionIndex = clamped },
        };
    }

    public static IReadOnlyDictionary<string, string>? BuildQuestionAnswersIfComplete(
        PendingInputItem item,
        QuestionDraftState? draft)
    {
        if (item.Questions is null || item.Questions.Count == 0 || draft is null)
        {
            return null;
        }

        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (PendingQuestion q in item.Questions)
        {
            if (draft.CustomAnswerByQuestionId.TryGetValue(q.QuestionId, out string? custom) &&
                !string.IsNullOrWhiteSpace(custom))
            {
                answers[q.QuestionId] = custom.Trim();
                continue;
            }

            if (draft.SelectedOptionLabelsByQuestionId.TryGetValue(q.QuestionId, out IReadOnlyList<string>? selected) &&
                selected.Count > 0)
            {
                answers[q.QuestionId] = string.Join(", ", selected);
                continue;
            }

            return null;
        }

        return answers;
    }

    private static QuestionDraftState EnsureDraft(QuestionDraftState? draft, string requestId)
    {
        if (draft is not null && string.Equals(draft.RequestId, requestId, StringComparison.Ordinal))
        {
            return draft;
        }

        return QuestionDraftState.Create(requestId);
    }

    private static NewThreadDraftState EnsureValidNewThreadSelections(NewThreadDraftState draft, BackendSnapshot snapshot)
    {
        string? envId = draft.SelectedEnvironmentId;
        if (envId is null || !snapshot.Environments.Any(e => e.EnvironmentId == envId))
        {
            envId = snapshot.Environments.Count > 0 ? snapshot.Environments[0].EnvironmentId : null;
        }

        var projectsInEnv = envId is null
            ? snapshot.Projects
            : snapshot.Projects.Where(p => p.EnvironmentId == envId).ToArray();

        string? projectId = draft.SelectedProjectId;
        if (projectId is null || !projectsInEnv.Any(p => p.ProjectId == projectId))
        {
            projectId = projectsInEnv.Count > 0
                ? projectsInEnv[0].ProjectId
                : (snapshot.Projects.Count > 0 ? snapshot.Projects[0].ProjectId : null);
        }

        ProviderKind provider = draft.SelectedProvider;
        if (snapshot.Providers.Count > 0 && !snapshot.Providers.Any(p => p.Kind == provider))
        {
            provider = snapshot.Providers[0].Kind;
        }

        return draft with
        {
            SelectedEnvironmentId = envId,
            SelectedProjectId = projectId,
            SelectedProvider = provider,
        };
    }
}
