using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using Xunit;

namespace VrT3Code.Domain.Tests;

public sealed class OverlayStateReducerTests
{
    [Fact]
    public void QuestionCustomAnswerAndOptionSelectionAreMutuallyExclusiveAndRespectAllowCustomFlag()
    {
        var item = new PendingInputItem(
            RequestId: "req-q",
            ArrivalSequence: 1,
            Kind: PendingRequestKind.UserInput,
            ThreadId: "thr-1",
            ThreadTitle: "Anchor",
            ProjectName: "t3-wrist",
            ProjectMonogram: "VR",
            ProjectAccentHex: "#38bdf8",
            EnvironmentName: "desktop-win",
            Provider: ProviderKind.ClaudeAgent,
            CreatedAt: DateTimeOffset.UtcNow,
            Questions: new[]
            {
                new PendingQuestion(
                    "q-custom",
                    "Glance",
                    "Pick or speak",
                    new[] { new QuestionOption("o1", "Option A"), new QuestionOption("o2", "Option B") },
                    MultiSelect: false,
                    AllowCustomAnswer: true),
                new PendingQuestion(
                    "q-choice-only",
                    "OSC",
                    "Pick one only",
                    new[] { new QuestionOption("o3", "Auto"), new QuestionOption("o4", "Off") },
                    MultiSelect: false,
                    AllowCustomAnswer: false),
            });

        Assert.True(item.CanUseVoiceInput(0));
        Assert.False(item.CanUseVoiceInput(1));

        OverlayUiState state = OverlayUiState.Initial;
        state = OverlayStateReducer.ToggleQuestionOption(state, item, 0, "Option A");
        Assert.Equal("Option A", state.ActiveQuestionDraft!.SelectedOptionLabelsByQuestionId["q-custom"][0]);

        // Dictating a custom answer clears the selected option
        state = OverlayStateReducer.SetQuestionCustomAnswer(state, item, 0, "My custom rule");
        Assert.False(state.ActiveQuestionDraft!.SelectedOptionLabelsByQuestionId.ContainsKey("q-custom"));
        Assert.Equal("My custom rule", state.ActiveQuestionDraft.CustomAnswerByQuestionId["q-custom"]);

        // Tapping an option clears the custom answer
        state = OverlayStateReducer.ToggleQuestionOption(state, item, 0, "Option B");
        Assert.False(state.ActiveQuestionDraft!.CustomAnswerByQuestionId.ContainsKey("q-custom"));
        Assert.Equal("Option B", state.ActiveQuestionDraft.SelectedOptionLabelsByQuestionId["q-custom"][0]);

        // Choice-only question rejects custom answers completely
        OverlayUiState rejected = OverlayStateReducer.SetQuestionCustomAnswer(state, item, 1, "Should be ignored");
        Assert.False(rejected.ActiveQuestionDraft!.CustomAnswerByQuestionId.ContainsKey("q-choice-only"));
    }

    [Fact]
    public void PendingOverrideCanBePeekedAndReturnedCleanly()
    {
        OverlayUiState state = OverlayUiState.Initial;
        Assert.Equal(DrawerMode.PendingOverride, state.ResolveDrawerMode(pendingCount: 2));

        state = OverlayStateReducer.PeekBehindOverride(state, "thr-1");
        Assert.Equal(DrawerMode.Thread, state.ResolveDrawerMode(pendingCount: 2));
        Assert.Equal("thr-1", state.SelectedThreadId);

        state = OverlayStateReducer.ReturnToPendingOverride(state);
        Assert.Equal(DrawerMode.PendingOverride, state.ResolveDrawerMode(pendingCount: 2));
    }

    [Fact]
    public void ThreadOrderingPlacesNeedsInputFirstNormalMiddleDoneLastAndHidesSettled()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ThreadSummary Make(string id, ThreadActivityStatus status, bool settled = false) => new(
            id, "e1", "dev-box", "p1", "web-client", "WC", "#f97316", id,
            ProviderKind.Codex, "gpt-5-codex", status, null, now, 0, false, IsSettled: settled);

        var threads = new[]
        {
            Make("done-1", ThreadActivityStatus.Done),
            Make("working-1", ThreadActivityStatus.Working),
            Make("settled-1", ThreadActivityStatus.Done, settled: true),
            Make("input-1", ThreadActivityStatus.NeedsInput),
            Make("stopped-1", ThreadActivityStatus.Stopped),
            Make("approval-1", ThreadActivityStatus.NeedsApproval),
        };

        IReadOnlyList<ThreadSummary> ordered = ThreadOrderingPolicy.OrderForWristBar(threads);

        Assert.Equal(5, ordered.Count);
        Assert.DoesNotContain(ordered, t => t.ThreadId == "settled-1");
        Assert.Equal("approval-1", ordered[0].ThreadId);
        Assert.Equal("input-1", ordered[1].ThreadId);
        Assert.Equal("working-1", ordered[2].ThreadId);
        Assert.Equal("stopped-1", ordered[3].ThreadId);
        Assert.Equal("done-1", ordered[4].ThreadId);
    }

    [Fact]
    public void StackedNotificationsTrackApprovalsQuestionsAndDoneAndDismissHidesWithoutSettling()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var working = new ThreadSummary(
            "thr-1", "e1", "dev-box", "p1", "api-server", "AS", "#8b5cf6", "Cache cleanup",
            ProviderKind.Antigravity, "gemini-2.5-pro", ThreadActivityStatus.Working, now, now, 0, false);

        var approval = new PendingInputItem(
            "req-a1", 1, PendingRequestKind.Approval, "thr-2", "Deploy worker",
            "api-server", "AS", "#8b5cf6", "build-linux", ProviderKind.Codex, now,
            ApprovalTitle: "Run shell command");

        var question = new PendingInputItem(
            "req-q1", 2, PendingRequestKind.UserInput, "thr-3", "Calibrate anchor",
            "vr-overlay", "VR", "#38bdf8", "dev-box", ProviderKind.ClaudeAgent, now,
            Questions: new[]
            {
                new PendingQuestion("q1", "Glance visibility", "Pick one", new[] { new QuestionOption("o1", "Auto") }, false, false),
            });

        BackendSnapshot snap1 = BackendSnapshot.Empty with
        {
            IsConnected = true,
            Threads = new[] { working },
            PendingInputs = new[] { approval, question },
        };
        OverlayUiState ui = OverlayStateReducer.ReconcileWithSnapshot(OverlayUiState.Initial, snap1);
        Assert.Equal(2, ui.Notifications.Count);
        Assert.Equal(WristNotificationKind.ApprovalNeeded, ui.Notifications[0].Kind);
        Assert.Equal(WristNotificationKind.QuestionNeeded, ui.Notifications[1].Kind);

        // Transition Working -> Done adds a 3rd notification at the bottom of the priority stack
        ThreadSummary done = working with { Status = ThreadActivityStatus.Done, LastUpdatedAt = now.AddSeconds(10) };
        BackendSnapshot snap2 = snap1 with { Threads = new[] { done } };
        ui = OverlayStateReducer.ReconcileWithSnapshot(ui, snap2);
        Assert.Equal(3, ui.Notifications.Count);
        Assert.Equal(WristNotificationKind.ThreadDone, ui.Notifications[2].Kind);

        // Clicking X on Done dismisses ONLY that notification; thread stays unsettled
        ui = OverlayStateReducer.DismissNotification(ui, ui.Notifications[2].NotificationId);
        Assert.Equal(2, ui.Notifications.Count);
        ui = OverlayStateReducer.ReconcileWithSnapshot(ui, snap2);
        Assert.Equal(2, ui.Notifications.Count);
        Assert.False(snap2.Threads[0].IsSettled);

        // If the thread works again and finishes a second time, it notifies again
        BackendSnapshot snap3 = snap1 with { Threads = new[] { working with { LastUpdatedAt = now.AddSeconds(20) } } };
        ui = OverlayStateReducer.ReconcileWithSnapshot(ui, snap3);
        BackendSnapshot snap4 = snap1 with { Threads = new[] { done with { LastUpdatedAt = now.AddSeconds(30) } } };
        ui = OverlayStateReducer.ReconcileWithSnapshot(ui, snap4);
        Assert.Equal(3, ui.Notifications.Count);
    }

    [Fact]
    public void ExternalThreadSettlementClosesOpenDrawerAndRemovesDoneNotification()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var thrA = new ThreadSummary(
            "thr-a", "e1", "dev-box", "p1", "api-server", "AS", "#8b5cf6", "Refactor cache",
            ProviderKind.Codex, "gpt-5-codex", ThreadActivityStatus.Working, now, now, 0, false);
        var thrB = new ThreadSummary(
            "thr-b", "e1", "dev-box", "p1", "api-server", "AS", "#8b5cf6", "Update schema",
            ProviderKind.ClaudeAgent, "claude-4", ThreadActivityStatus.Working, now, now, 0, false);

        BackendSnapshot snapWorking = BackendSnapshot.Empty with { IsConnected = true, Threads = new[] { thrA, thrB } };
        OverlayUiState ui = OverlayStateReducer.ReconcileWithSnapshot(OverlayUiState.Initial with { IsDrawerOpen = false }, snapWorking);
        ui = OverlayStateReducer.SelectThread(ui, "thr-a", hasPendingInputs: false);
        Assert.True(ui.IsDrawerOpen);

        // thr-a finishes -> emits Done notification
        BackendSnapshot snapDone = snapWorking with { Threads = new[] { thrA with { Status = ThreadActivityStatus.Done }, thrB } };
        ui = OverlayStateReducer.ReconcileWithSnapshot(ui, snapDone);
        Assert.Single(ui.Notifications);

        // User settles thr-a in the normal T3 Code app -> thr-a leaves active snapshot
        BackendSnapshot snapAfterExternalSettle = snapWorking with { Threads = new[] { thrB } };
        ui = OverlayStateReducer.ReconcileWithSnapshot(ui, snapAfterExternalSettle);

        Assert.False(ui.IsDrawerOpen);
        Assert.Empty(ui.Notifications);
        Assert.Equal("thr-b", ui.SelectedThreadId);
    }
}
