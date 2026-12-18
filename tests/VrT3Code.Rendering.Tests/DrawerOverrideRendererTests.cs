using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Drawer;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;
using Xunit;

namespace VrT3Code.Rendering.Tests;

public sealed class DrawerOverrideRendererTests
{
    [Fact]
    public void ApprovalOverrideNeverRendersVoiceButtonAndProvidesVrSizedButtons()
    {
        var approval = new PendingInputItem(
            "req-a1",
            1,
            PendingRequestKind.Approval,
            "t1",
            "Session cache refactor",
            "api-server",
            "AS",
            "#8b5cf6",
            "build-linux",
            ProviderKind.Antigravity,
            DateTimeOffset.UtcNow,
            ApprovalTitle: "Run shell command",
            ApprovalKindLabel: "command",
            ApprovalCommandOrPath: "npm test -- session_cache");

        HitZoneRegistry zones = RenderPendingDrawer(approval, activeQuestionIndex: 0);

        Assert.DoesNotContain(zones.Zones, z => z.Action == HitActionKind.ToggleVoiceRecord);
        Assert.Contains(zones.Zones, z => z.Action == HitActionKind.ApproveOnce);
        Assert.Contains(zones.Zones, z => z.Action == HitActionKind.ApproveForSession);
        Assert.Contains(zones.Zones, z => z.Action == HitActionKind.DeclineApproval);
        Assert.Contains(zones.Zones, z => z.Action == HitActionKind.PeekBehindOverride);
    }

    [Fact]
    public void QuestionOverrideStrictlyObeysAllowCustomAnswerRuleForVoiceButton()
    {
        var questionItem = new PendingInputItem(
            "req-q1",
            1,
            PendingRequestKind.UserInput,
            "t2",
            "Anchor",
            "t3-wrist",
            "VR",
            "#38bdf8",
            "desktop-win",
            ProviderKind.ClaudeAgent,
            DateTimeOffset.UtcNow,
            Questions: new[]
            {
                new PendingQuestion(
                    "q-choice-only",
                    "OSC",
                    "Pick one",
                    new[] { new QuestionOption("a", "Auto"), new QuestionOption("b", "Off") },
                    MultiSelect: false,
                    AllowCustomAnswer: false),
                new PendingQuestion(
                    "q-with-custom",
                    "Glance",
                    "Pick or speak custom",
                    new[] { new QuestionOption("c", "Normal"), new QuestionOption("d", "Pinned") },
                    MultiSelect: true,
                    AllowCustomAnswer: true),
            });

        // Step 0 has AllowCustomAnswer = false -> MUST NOT render a voice button
        HitZoneRegistry choiceOnlyZones = RenderPendingDrawer(questionItem, activeQuestionIndex: 0);
        Assert.DoesNotContain(choiceOnlyZones.Zones, z => z.Action == HitActionKind.ToggleVoiceRecord);

        // Step 1 has AllowCustomAnswer = true -> MUST render a voice button
        HitZoneRegistry customAllowedZones = RenderPendingDrawer(questionItem, activeQuestionIndex: 1);
        Assert.Contains(customAllowedZones.Zones, z => z.Action == HitActionKind.ToggleVoiceRecord);

        foreach (HitZone zone in customAllowedZones.Zones)
        {
            Assert.True(PanelMetrics.DrawerBounds.Contains(zone.Bounds), $"Zone {zone.ZoneId} out of bounds.");
            float minHeight = zone.Action == HitActionKind.SelectQuestionStep ? 68f : 74f;
            Assert.True(zone.Bounds.Height >= minHeight, $"Zone {zone.ZoneId} too short for VR tap ({zone.Bounds.Height}px).");
            Assert.True(zone.Bounds.Width >= 88f, $"Zone {zone.ZoneId} too narrow for VR tap ({zone.Bounds.Width}px).");
        }
    }

    private static HitZoneRegistry RenderPendingDrawer(PendingInputItem pending, int activeQuestionIndex)
    {
        using var bmp = new SKBitmap(PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight);
        using var canvas = new SKCanvas(bmp);
        using var fonts = new T3Fonts();
        var renderer = new DrawerRenderer();
        var zones = new HitZoneRegistry();

        var snapshot = BackendSnapshot.Empty with
        {
            IsConnected = true,
            PendingInputs = new[] { pending },
            VoiceStatus = new VoiceServiceStatus(true, true, "T3 Voice", null),
        };

        OverlayUiState ui = OverlayUiState.Initial with
        {
            IsDrawerOpen = true,
            ActiveQuestionDraft = QuestionDraftState.Create(pending.RequestId) with
            {
                ActiveQuestionIndex = activeQuestionIndex,
            },
        };

        renderer.Render(canvas, snapshot, ui, 0f, false, null, DateTimeOffset.UtcNow, 1500, fonts, zones);
        return zones;
    }
}
