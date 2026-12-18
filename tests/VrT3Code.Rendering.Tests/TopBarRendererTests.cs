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
            Assert.True(zone.Bounds.Height >= 74f, $"Zone {zone.ZoneId} too short for VR tap ({zone.Bounds.Height}px).");
            Assert.True(zone.Bounds.Width >= 88f, $"Zone {zone.ZoneId} too narrow for VR tap ({zone.Bounds.Width}px).");
        }
    }

    [Fact]
    public void RendersStackedMixedNotificationsWithVrSizedActionAndDismissHitZones()
    {
        using var bmp = new SKBitmap(PanelMetrics.TopBarWidth, PanelMetrics.TopBarHeight);
        using var canvas = new SKCanvas(bmp);
        using var fonts = new T3Fonts();
        var renderer = new TopBarRenderer();
        var hitZones = new HitZoneRegistry();

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var notifications = new[]
        {
            new WristNotification("req-1", WristNotificationKind.ApprovalNeeded, "t1", "api-server", "AS", "#8b5cf6", "Refactor session token cache", "Run shell command", "req-1", now),
            new WristNotification("req-2", WristNotificationKind.QuestionNeeded, "t2", "vr-overlay", "VR", "#38bdf8", "Calibrate wrist panel anchor", "Glance visibility (2 questions)", "req-2", now),
            new WristNotification("done-t3", WristNotificationKind.ThreadDone, "t3", "web-client", "WC", "#f97316", "Verify voice stream framing", null, null, now),
        };
        OverlayUiState ui = OverlayUiState.Initial with { Notifications = notifications };

        renderer.Render(canvas, BackendSnapshot.Empty with { IsConnected = true }, ui, 0f, null, now, 1000, fonts, hitZones);

        Assert.Equal(3, hitZones.Zones.Count(z => z.Action == HitActionKind.DismissNotification));
        Assert.Single(hitZones.Zones, z => z.Action == HitActionKind.SettleDoneNotification && z.TargetId == "t3");
        Assert.Contains(hitZones.Zones, z => z.Action == HitActionKind.FocusPendingNotification && z.TargetId == "req-1");
        Assert.Contains(hitZones.Zones, z => z.Action == HitActionKind.FocusPendingNotification && z.TargetId == "req-2");

        foreach (HitZone zone in hitZones.Zones)
        {
            Assert.True(PanelMetrics.TopBarBounds.Contains(zone.Bounds), $"Zone {zone.ZoneId} out of bounds.");
            Assert.True(zone.Bounds.Height >= 74f, $"Zone {zone.ZoneId} too short for VR tap ({zone.Bounds.Height}px).");
            Assert.True(zone.Bounds.Width >= 88f, $"Zone {zone.ZoneId} too narrow for VR tap ({zone.Bounds.Width}px).");
        }
    }

    [Fact]
    public void DrawsAllOfficialT3CodeProviderLogosWithoutThrowing()
    {
        using var fonts = new T3Fonts();
        foreach (ProviderKind provider in Enum.GetValues<ProviderKind>())
        {
            using var bmp = new SKBitmap(64, 64);
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(SKColors.Transparent);

            ProviderLogoDrawer.Draw(canvas, provider, cx: 32f, cy: 32f, size: 36f, customLabel: "CustomAgent", fonts: fonts);

            bool drewVisiblePixel = false;
            for (int y = 0; y < 64 && !drewVisiblePixel; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    if (bmp.GetPixel(x, y).Alpha > 20)
                    {
                        drewVisiblePixel = true;
                        break;
                    }
                }
            }

            Assert.True(drewVisiblePixel, $"Provider logo {provider} rendered no visible pixels.");
        }
    }

    [Fact]
    public void PointerCursorRendererDrawsReticleOnlyWhenVisible()
    {
        using var bmpHidden = new SKBitmap(64, 64);
        using (var cHidden = new SKCanvas(bmpHidden))
        {
            cHidden.Clear(SKColors.Transparent);
            PointerCursorRenderer.Draw(cHidden, PointerCursorState.Hidden);
        }

        Assert.Equal(0, bmpHidden.GetPixel(32, 32).Alpha);

        using var bmpVisible = new SKBitmap(64, 64);
        using (var cVisible = new SKCanvas(bmpVisible))
        {
            cVisible.Clear(SKColors.Transparent);
            PointerCursorRenderer.Draw(cVisible, new PointerCursorState(true, 32f, 32f, IsPressed: false));
        }

        Assert.Equal(255, bmpVisible.GetPixel(32, 32).Alpha);
    }
}
