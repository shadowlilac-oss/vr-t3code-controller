using VrT3Code.Audio.Capture;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;
using VrT3Code.Domain.Spatial;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;

namespace VrT3Code.App.Controller;

/// <summary>
/// Translates tapped VR/Desktop HitZones into domain state updates, T3 Code commands,
/// and T3 Code integrated voice capture actions.
/// </summary>
public sealed class PanelActionDispatcher
{
    private readonly IT3Backend _backend;
    private readonly VoicePipelineCoordinator _voice;
    private readonly ScrollPhysics _feedScroll;

    public PanelActionDispatcher(
        IT3Backend backend,
        VoicePipelineCoordinator voice,
        ScrollPhysics feedScroll)
    {
        _backend = backend;
        _voice = voice;
        _feedScroll = feedScroll;
    }

    public async Task<OverlayUiState> HandleHitAsync(
        HitZone hit,
        OverlayUiState uiState,
        BackendSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        switch (hit.Action)
        {
            case HitActionKind.ToggleNewThread:
                return OverlayStateReducer.ToggleNewThreadDrawer(uiState, snapshot);

            case HitActionKind.SelectThread when !string.IsNullOrWhiteSpace(hit.TargetId):
            {
                OverlayUiState next = OverlayStateReducer.SelectThread(uiState, hit.TargetId, snapshot.PendingInputs.Count > 0);
                _feedScroll.JumpToBottom();
                _ = _backend.SubscribeThreadAsync(hit.TargetId, cancellationToken);
                return next;
            }

            case HitActionKind.ToggleLimitsMode:
            {
                ProviderKind? activeProvider = snapshot.Threads
                    .FirstOrDefault(t => t.ThreadId == uiState.SelectedThreadId)?.Provider;
                return OverlayStateReducer.ToggleLimitsMode(uiState, activeProvider);
            }

            case HitActionKind.CloseDrawer:
                return OverlayStateReducer.CloseDrawer(uiState);

            case HitActionKind.SettleThread when !string.IsNullOrWhiteSpace(hit.TargetId):
            {
                await _backend.SettleThreadAsync(hit.TargetId, cancellationToken);
                OverlayUiState dismissed = OverlayStateReducer.DismissNotification(
                    uiState,
                    ThreadOrderingPolicy.DoneNotificationId(hit.TargetId));
                return OverlayStateReducer.CloseDrawer(dismissed);
            }

            case HitActionKind.SettleDoneNotification when !string.IsNullOrWhiteSpace(hit.TargetId):
            {
                await _backend.SettleThreadAsync(hit.TargetId, cancellationToken);
                return OverlayStateReducer.DismissNotification(
                    uiState,
                    ThreadOrderingPolicy.DoneNotificationId(hit.TargetId));
            }

            case HitActionKind.FocusPendingNotification when !string.IsNullOrWhiteSpace(hit.TargetId):
            {
                int idx = -1;
                for (int i = 0; i < snapshot.PendingInputs.Count; i++)
                {
                    if (string.Equals(snapshot.PendingInputs[i].RequestId, hit.TargetId, StringComparison.Ordinal))
                    {
                        idx = i;
                        break;
                    }
                }

                return idx >= 0
                    ? OverlayStateReducer.FocusPendingOverride(uiState, idx, snapshot.PendingInputs.Count)
                    : uiState;
            }

            case HitActionKind.DismissNotification when !string.IsNullOrWhiteSpace(hit.TargetId):
                // Strictly hide the notification banner only; NEVER settle or decline anything.
                return OverlayStateReducer.DismissNotification(uiState, hit.TargetId);

            case HitActionKind.PeekBehindOverride:
                _feedScroll.JumpToBottom();
                return OverlayStateReducer.PeekBehindOverride(uiState, hit.TargetId);

            case HitActionKind.ReturnToPendingOverride:
                return OverlayStateReducer.ReturnToPendingOverride(uiState);

            case HitActionKind.CyclePendingOverride:
                return OverlayStateReducer.CyclePendingOverride(uiState, delta: 1, snapshot.PendingInputs.Count);

            case HitActionKind.ApproveOnce:
                return await HandleApprovalDecisionAsync(uiState, snapshot, hit.TargetId, ApprovalDecision.Accept, cancellationToken);

            case HitActionKind.ApproveForSession:
                return await HandleApprovalDecisionAsync(uiState, snapshot, hit.TargetId, ApprovalDecision.AcceptForSession, cancellationToken);

            case HitActionKind.DeclineApproval:
                return await HandleApprovalDecisionAsync(uiState, snapshot, hit.TargetId, ApprovalDecision.Decline, cancellationToken);

            case HitActionKind.SelectQuestionStep:
                return HandleSelectQuestionStep(uiState, snapshot, hit.Index);

            case HitActionKind.ToggleQuestionOption when hit.TargetId is not null:
                return HandleToggleQuestionOption(uiState, snapshot, hit.Index, hit.TargetId);

            case HitActionKind.SubmitQuestionAnswers:
                return await HandleSubmitQuestionAnswersAsync(uiState, snapshot, cancellationToken);

            case HitActionKind.ToggleVoiceRecord:
                return await HandleVoiceToggleAsync(uiState, snapshot, cancellationToken);

            case HitActionKind.CancelVoiceRecord:
                await _voice.CancelAsync(cancellationToken);
                return uiState;

            case HitActionKind.StopActiveRun:
                if (!string.IsNullOrWhiteSpace(uiState.SelectedThreadId))
                {
                    await _backend.InterruptRunAsync(uiState.SelectedThreadId, cancellationToken);
                }

                return uiState;

            case HitActionKind.ToggleTurnFold when !string.IsNullOrWhiteSpace(hit.TargetId):
                return HandleToggleTurnFold(uiState, snapshot, hit.TargetId);

            case HitActionKind.ToggleEntryExpand when !string.IsNullOrWhiteSpace(hit.TargetId):
                return OverlayStateReducer.ToggleEntryExpanded(uiState, hit.TargetId);

            case HitActionKind.JumpToFeedBottom:
                _feedScroll.JumpToBottom();
                return uiState;

            case HitActionKind.SelectNewThreadEnv when !string.IsNullOrWhiteSpace(hit.TargetId):
                return OverlayStateReducer.ReconcileWithSnapshot(
                    uiState with { NewThreadDraft = uiState.NewThreadDraft with { SelectedEnvironmentId = hit.TargetId } },
                    snapshot);

            case HitActionKind.SelectNewThreadProject when !string.IsNullOrWhiteSpace(hit.TargetId):
                return uiState with { NewThreadDraft = uiState.NewThreadDraft with { SelectedProjectId = hit.TargetId } };

            case HitActionKind.SelectNewThreadProvider when !string.IsNullOrWhiteSpace(hit.TargetId):
                return uiState with
                {
                    NewThreadDraft = uiState.NewThreadDraft with
                    {
                        SelectedProvider = ProviderKindParser.Parse(hit.TargetId),
                    },
                };

            case HitActionKind.ClearNewThreadPrompt:
                return uiState with { NewThreadDraft = uiState.NewThreadDraft with { PromptText = string.Empty } };

            case HitActionKind.LaunchNewThread:
                return await HandleLaunchNewThreadAsync(uiState, cancellationToken);

            default:
                return uiState;
        }
    }

    private async Task<OverlayUiState> HandleApprovalDecisionAsync(
        OverlayUiState uiState,
        BackendSnapshot snapshot,
        string? requestId,
        ApprovalDecision decision,
        CancellationToken cancellationToken)
    {
        PendingInputItem? item = snapshot.PendingInputs.FirstOrDefault(p => p.RequestId == requestId);
        if (item is not null)
        {
            await _backend.RespondApprovalAsync(item.ThreadId, item.RequestId, decision, cancellationToken);
        }

        return uiState;
    }

    private static OverlayUiState HandleSelectQuestionStep(OverlayUiState uiState, BackendSnapshot snapshot, int stepIndex)
    {
        PendingInputItem? item = GetActivePendingItem(uiState, snapshot);
        return item is null ? uiState : OverlayStateReducer.SelectQuestionStep(uiState, item, stepIndex);
    }

    private static OverlayUiState HandleToggleQuestionOption(
        OverlayUiState uiState,
        BackendSnapshot snapshot,
        int questionIndex,
        string optionLabel)
    {
        PendingInputItem? item = GetActivePendingItem(uiState, snapshot);
        return item is null ? uiState : OverlayStateReducer.ToggleQuestionOption(uiState, item, questionIndex, optionLabel);
    }

    private async Task<OverlayUiState> HandleSubmitQuestionAnswersAsync(
        OverlayUiState uiState,
        BackendSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        PendingInputItem? item = GetActivePendingItem(uiState, snapshot);
        if (item is null)
        {
            return uiState;
        }

        IReadOnlyDictionary<string, string>? answers = OverlayStateReducer.BuildQuestionAnswersIfComplete(item, uiState.ActiveQuestionDraft);
        if (answers is not null)
        {
            await _backend.RespondUserInputAsync(item.ThreadId, item.RequestId, answers, cancellationToken);
        }

        return uiState;
    }

    private async Task<OverlayUiState> HandleVoiceToggleAsync(
        OverlayUiState uiState,
        BackendSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        if (_voice.IsActive)
        {
            VoiceSessionState activeVoice = _voice.CurrentState;
            string transcript = await _voice.StopAndFinalizeAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(transcript))
            {
                return uiState;
            }

            switch (activeVoice.TargetKind)
            {
                case VoiceTargetKind.ThreadMessage when !string.IsNullOrWhiteSpace(activeVoice.TargetThreadId):
                {
                    ThreadSummary? thread = snapshot.Threads.FirstOrDefault(t => t.ThreadId == activeVoice.TargetThreadId);
                    MessageDispatchMode mode = thread?.Status == ThreadActivityStatus.Working
                        ? MessageDispatchMode.SteerActive
                        : MessageDispatchMode.StartImmediately;
                    await _backend.DispatchMessageAsync(activeVoice.TargetThreadId, transcript, mode, cancellationToken);
                    _feedScroll.JumpToBottom();
                    return uiState;
                }

                case VoiceTargetKind.QuestionCustomAnswer:
                {
                    PendingInputItem? item = GetActivePendingItem(uiState, snapshot);
                    if (item is not null)
                    {
                        int qIdx = uiState.ActiveQuestionDraft?.ActiveQuestionIndex ?? 0;
                        return OverlayStateReducer.SetQuestionCustomAnswer(uiState, item, qIdx, transcript);
                    }

                    return uiState;
                }

                case VoiceTargetKind.NewThreadDraft:
                    return uiState with
                    {
                        NewThreadDraft = uiState.NewThreadDraft with { PromptText = transcript },
                    };

                default:
                    return uiState;
            }
        }

        DrawerMode drawerMode = uiState.ResolveDrawerMode(snapshot.PendingInputs.Count);
        if (drawerMode == DrawerMode.NewThread)
        {
            await _voice.StartRecordingAsync(VoiceTargetKind.NewThreadDraft, null, null, cancellationToken);
            return uiState;
        }

        if (drawerMode == DrawerMode.PendingOverride)
        {
            PendingInputItem? item = GetActivePendingItem(uiState, snapshot);
            int qIdx = uiState.ActiveQuestionDraft?.ActiveQuestionIndex ?? 0;
            if (item is not null && item.CanUseVoiceInput(qIdx))
            {
                await _voice.StartRecordingAsync(VoiceTargetKind.QuestionCustomAnswer, item.ThreadId, item.RequestId, cancellationToken);
            }

            return uiState;
        }

        if (!string.IsNullOrWhiteSpace(uiState.SelectedThreadId))
        {
            await _voice.StartRecordingAsync(VoiceTargetKind.ThreadMessage, uiState.SelectedThreadId, null, cancellationToken);
        }

        return uiState;
    }

    private static OverlayUiState HandleToggleTurnFold(OverlayUiState uiState, BackendSnapshot snapshot, string turnId)
    {
        if (uiState.SelectedThreadId is null || !snapshot.ThreadDetails.TryGetValue(uiState.SelectedThreadId, out ThreadDetail? detail))
        {
            return uiState;
        }

        ThreadTurn? turn = detail.Turns.FirstOrDefault(t => t.TurnId == turnId);
        return turn is null ? uiState : OverlayStateReducer.ToggleTurnFold(uiState, turn);
    }

    private async Task<OverlayUiState> HandleLaunchNewThreadAsync(OverlayUiState uiState, CancellationToken cancellationToken)
    {
        NewThreadDraftState draft = uiState.NewThreadDraft;
        if (string.IsNullOrWhiteSpace(draft.PromptText) ||
            string.IsNullOrWhiteSpace(draft.SelectedEnvironmentId) ||
            string.IsNullOrWhiteSpace(draft.SelectedProjectId))
        {
            return uiState;
        }

        string? newThreadId = await _backend.LaunchThreadAsync(
            new LaunchThreadRequest(
                draft.SelectedEnvironmentId,
                draft.SelectedProjectId,
                draft.SelectedProvider,
                draft.PromptText.Trim()),
            cancellationToken);

        _feedScroll.JumpToBottom();
        return uiState with
        {
            SelectedThreadId = newThreadId ?? uiState.SelectedThreadId,
            IsNewThreadOpen = false,
            IsDrawerOpen = true,
            IsPeekingBehindOverride = false,
            NewThreadDraft = draft with { PromptText = string.Empty },
        };
    }

    private static PendingInputItem? GetActivePendingItem(OverlayUiState uiState, BackendSnapshot snapshot)
    {
        if (snapshot.PendingInputs.Count == 0)
        {
            return null;
        }

        int idx = Math.Clamp(uiState.ActiveOverrideIndex, 0, snapshot.PendingInputs.Count - 1);
        return snapshot.PendingInputs[idx];
    }
}
