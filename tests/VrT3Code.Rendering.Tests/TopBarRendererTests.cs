using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;
using VrT3Code.Rendering.TopBar;
using Xunit;

namespace VrT3Code.Rendering.Tests;

public sealed class TopBarRendererTests
{
    [Fact]
    public void RendersTopBarWithPlusThreadCardsAndLimitsToggleWithinPanelBounds()
    {
        using var bmp = new SKBitmap(PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight);
        using var canvas = new SKCanvas(bmp);
        using var fonts = new T3Fonts();
        var renderer = new TopBarRenderer();
        var hitZones = new HitZoneRegistry();

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var snapshot = BackendSnapshot.Empty with
        {
            IsConnected = true,
            Threads = new[]
            {
                new ThreadSummary("t1", "e1", "build-linux", "p1", "api-server", "AS", "#8b5cf6", "Session cache refactor", ProviderKind.Antigravity, "gemini-2.5-pro", ThreadActivityStatus.Working, now - TimeSpan.FromSeconds(38), now, 0, false),
                new ThreadSummary("t2", "e2", "dev-box", "p2", "vr-overlay", "VR", "#38bdf8", "Wrist anchor", ProviderKind.ClaudeAgent, "claude-sonnet-4", ThreadActivityStatus.Done, null, now, 0, false),
            },
            UsageByProvider = new Dictionary<ProviderKind, ProviderUsageSnapshot>
            {
                [ProviderKind.Antigravity] = new(
                    ProviderKind.Antigravity,
                    "Antigravity",
                    new[]
                    {
                        new UsageLimitWindow("5h", "5h", 38, 52, now.AddHours(2), TimeSpan.FromHours(5)),
                        new UsageLimitWindow("wk", "Weekly", 27, 44, now.AddDays(3), TimeSpan.FromDays(7)),
                    },
                    now),
            },
        };

        float contentW = renderer.Render(canvas, snapshot, OverlayUiState.Initial, 0f, null, now, 1000, fonts, hitZones);

        Assert.True(contentW > 800f);
        Assert.Contains(hitZones.Zones, z => z.Action == HitActionKind.ToggleNewThread);
        Assert.Contains(hitZones.Zones, z => z.Action == HitActionKind.SelectThread && z.TargetId == "t1");
        Assert.Contains(hitZones.Zones, z => z.Action == HitActionKind.ToggleLimitsMode);

        foreach (HitZone zone in hitZones.Zones)
        {
            Assert.True(PanelMetrics.TopBarBounds.Contains(zone.Bounds), $"Zone {zone.ZoneId} out of TopBar bounds.");
            Assert.True(zone.Bounds.Height >= 44f, $"Zone {zone.ZoneId} too short for VR tap ({zone.Bounds.Height}px).");
        }
    }
}
