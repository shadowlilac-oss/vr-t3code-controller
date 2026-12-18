using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Drawer;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;
using Xunit;

namespace VrT3Code.Rendering.Tests;

public sealed class TimelineDrawerRendererTests
{
    [Fact]
    public void RendersThreadFeedWithSameSizedStopButtonDirectlyUnderVoiceMic()
    {
        using var bmp = new SKBitmap(PanelMetrics.DrawerWidth, PanelMetrics.DrawerHeight);
        using var canvas = new SKCanvas(bmp);
        using var fonts = new T3Fonts();
        var renderer = new DrawerRenderer();
        var zones = new HitZoneRegistry();

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var thread = new ThreadSummary(
            "thr-1",
            "e1",
            "build-linux",
            "p1",
            "api-server",
            "AS",
            "#8b5cf6",
            "Refactor session token cache",
            ProviderKind.Antigravity,
            "gemini-2.5-pro",
            ThreadActivityStatus.Working,
            now - TimeSpan.FromSeconds(42),
            now,
            0,
            false);

        var detail = new ThreadDetail(
            "thr-1",
            new[]
            {
                new ThreadTurn(
                    "turn-1",
                    0,
                    TurnStatus.Running,
                    now - TimeSpan.FromSeconds(42),
                    null,
                    null,
                    new TurnEntry[]
                    {
                        new("u1", TurnEntryKind.UserMessage, now - TimeSpan.FromSeconds(42), Text: "Run tests and fix cache expiry."),
                        new("r1", TurnEntryKind.Reasoning, now - TimeSpan.FromSeconds(35), Text: "Inspecting TTL refresh locks."),
                        new("tg1", TurnEntryKind.ToolGroup, now - TimeSpan.FromSeconds(20),
                            ToolSteps: new[] { new ToolStepItem("s1", ToolStepKind.Command, ToolStepStatus.Error, "npm test", "failed", now, now) },
                            ToolSummaryLabel: "Ran 1 command",
                            IsError: true),
                        new("a1", TurnEntryKind.AssistantMessage, now - TimeSpan.FromSeconds(10),
                            Text: "Patched `token_store.ts` and re-running.",
                            Chunks: ParagraphChunkSplitter.SplitImmediate("Patched `token_store.ts` and re-running.", 1000)),
                    }),
            },
            true,
            now);

        var snapshot = BackendSnapshot.Empty with
        {
            IsConnected = true,
            Threads = new[] { thread },
            ThreadDetails = new Dictionary<string, ThreadDetail> { ["thr-1"] = detail },
            VoiceStatus = new VoiceServiceStatus(true, true, "T3 Voice", null),
        };

        OverlayUiState ui = OverlayUiState.Initial with
        {
            SelectedThreadId = "thr-1",
            IsDrawerOpen = true,
        };

        float contentH = renderer.Render(canvas, snapshot, ui, 0f, showJumpToBottom: true, null, now, 1800, fonts, zones);

        Assert.True(contentH > 0f);
        HitZone mic = Assert.Single(zones.Zones, z => z.Action == HitActionKind.ToggleVoiceRecord);
        HitZone stop = Assert.Single(zones.Zones, z => z.Action == HitActionKind.StopActiveRun);
        HitZone settle = Assert.Single(zones.Zones, z => z.Action == HitActionKind.SettleThread && z.TargetId == "thr-1");
        HitZone close = Assert.Single(zones.Zones, z => z.Action == HitActionKind.CloseDrawer);

        // Stop button MUST be identical size to STT button and positioned directly underneath it
        Assert.Equal(mic.Bounds.Width, stop.Bounds.Width);
        Assert.Equal(mic.Bounds.Height, stop.Bounds.Height);
        Assert.Equal(mic.Bounds.MidX, stop.Bounds.MidX);
        Assert.True(stop.Bounds.Top > mic.Bounds.Bottom, "Stop button must sit underneath the STT mic button.");
        Assert.True(settle.Bounds.Right < close.Bounds.Left, "Settle button must sit cleanly beside Close in the header.");
        Assert.True(settle.Bounds.Height >= 74f && settle.Bounds.Width >= 180f, "Settle button must be VR fingertip sized.");
        Assert.True(close.Bounds.Height >= 74f && close.Bounds.Width >= 88f, "Close button must be VR fingertip sized.");

        foreach (HitZone zone in zones.Zones)
        {
            Assert.True(PanelMetrics.DrawerBounds.Contains(zone.Bounds), $"Zone {zone.ZoneId} out of bounds.");
            float minHeight = zone.Action is HitActionKind.ToggleTurnFold or HitActionKind.ToggleEntryExpand ? 56f : 74f;
            Assert.True(zone.Bounds.Height >= minHeight, $"Zone {zone.ZoneId} too short for VR tap ({zone.Bounds.Height}px < {minHeight}px).");
            Assert.True(zone.Bounds.Width >= 84f, $"Zone {zone.ZoneId} too narrow for VR tap ({zone.Bounds.Width}px).");
        }
    }
}
