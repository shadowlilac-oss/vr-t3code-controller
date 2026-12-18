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
}
