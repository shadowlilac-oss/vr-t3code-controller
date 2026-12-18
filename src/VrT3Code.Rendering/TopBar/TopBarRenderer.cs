using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

/// <summary>
/// Renders the complete Top Base Bar surface (1536x432): (+) button, horizontally scrollable thread cards,
/// scroll track indicator, and 2-row provider usage limits bar.
/// </summary>
public sealed class TopBarRenderer
{
    public float Render(
        SKCanvas canvas,
        BackendSnapshot snapshot,
        OverlayUiState uiState,
        float horizontalScrollPx,
        string? hoveredZoneId,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        hitZones.Clear();
        canvas.Clear(SKColors.Transparent);

        SKRect outer = new(1f, 1f, PanelMetrics.TopBarWidth - 1f, PanelMetrics.TopBarHeight - 1f);
        CanvasPrimitives.DrawRoundedSurface(canvas, outer, PanelMetrics.OuterRadius, T3Palette.PanelBackground, T3Palette.BorderSubtle, 1.5f);

        PlusButtonRenderer.Draw(
            canvas,
            isActive: uiState.IsDrawerOpen && uiState.IsNewThreadOpen,
            isHovered: hoveredZoneId == "top-plus",
            hitZones);

        float contentWidth = RenderThreadCards(
            canvas,
            snapshot,
            uiState,
            horizontalScrollPx,
            hoveredZoneId,
            now,
            nowMs,
            fonts,
            hitZones);

        RenderHorizontalScrollIndicator(canvas, contentWidth, horizontalScrollPx);

        ProviderUsageSnapshot? usage = ResolveDisplayedUsage(snapshot, uiState);
        UsageLimitsBarRenderer.Draw(
            canvas,
            usage,
            uiState.LimitsMode,
            isToggleHovered: hoveredZoneId == "limits-mode-toggle",
            now,
            fonts,
            hitZones);

        return contentWidth;
    }

    private static float RenderThreadCards(
        SKCanvas canvas,
        BackendSnapshot snapshot,
        OverlayUiState uiState,
        float scrollPx,
        string? hoveredZoneId,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        SKRect viewport = PanelMetrics.CardsViewport;
        if (snapshot.Threads.Count == 0)
        {
            string msg = snapshot.IsConnected
                ? "No active threads in T3 Code. Tap (+) to launch one."
                : snapshot.ConnectionLabel;
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, msg, viewport.Left + 12f, viewport.MidY, fonts.Body, T3Palette.TextMuted);
            return 0f;
        }

        float totalWidth = (snapshot.Threads.Count * PanelMetrics.CardWidth) +
                           (Math.Max(0, snapshot.Threads.Count - 1) * PanelMetrics.CardGap);

        canvas.Save();
        canvas.ClipRect(viewport);

        float x = PanelMetrics.CardsViewportLeft - scrollPx;
        foreach (ThreadSummary thread in snapshot.Threads)
        {
            var cardRect = new SKRect(x, PanelMetrics.CardTop, x + PanelMetrics.CardWidth, PanelMetrics.CardTop + PanelMetrics.CardHeight);
            if (cardRect.Right >= viewport.Left - 8f && cardRect.Left <= viewport.Right + 8f)
            {
                bool isSelected = string.Equals(uiState.SelectedThreadId, thread.ThreadId, StringComparison.Ordinal);
                bool isHovered = string.Equals(hoveredZoneId, $"card-{thread.ThreadId}", StringComparison.Ordinal);
                ThreadCardRenderer.Draw(canvas, thread, cardRect, isSelected, isHovered, now, nowMs, fonts, hitZones);
            }

            x += PanelMetrics.CardWidth + PanelMetrics.CardGap;
        }

        // Subtle right-edge fade when more cards sit off-screen
        if (totalWidth - scrollPx > viewport.Width + 6f)
        {
            var fadeRect = new SKRect(viewport.Right - 56f, viewport.Top, viewport.Right, viewport.Bottom);
            using var fadeShader = SKShader.CreateLinearGradient(
                new SKPoint(fadeRect.Left, 0f),
                new SKPoint(fadeRect.Right, 0f),
                new[] { T3Palette.WithAlpha(T3Palette.PanelBackground, 0), T3Palette.PanelBackground },
                SKShaderTileMode.Clamp);
            using var fadePaint = new SKPaint { Shader = fadeShader };
            canvas.DrawRect(fadeRect, fadePaint);
        }

        canvas.Restore();
        return totalWidth;
    }

    private static void RenderHorizontalScrollIndicator(SKCanvas canvas, float contentWidth, float scrollPx)
    {
        float viewportW = PanelMetrics.CardsViewport.Width;
        float trackY = PanelMetrics.CardTop + PanelMetrics.CardHeight + 13f;
        var trackRect = new SKRect(PanelMetrics.CardsViewportLeft, trackY, PanelMetrics.CardsViewportRight, trackY + 4f);
        CanvasPrimitives.DrawRoundedSurface(canvas, trackRect, 2f, T3Palette.UsageTrack);

        if (contentWidth <= viewportW)
        {
            return;
        }

        float ratio = Math.Clamp(viewportW / contentWidth, 0.12f, 1f);
        float thumbW = trackRect.Width * ratio;
        float maxScroll = Math.Max(1f, contentWidth - viewportW);
        float thumbX = trackRect.Left + ((trackRect.Width - thumbW) * Math.Clamp(scrollPx / maxScroll, 0f, 1f));
        var thumbRect = new SKRect(thumbX, trackRect.Top, thumbX + thumbW, trackRect.Bottom);
        CanvasPrimitives.DrawRoundedSurface(canvas, thumbRect, 2f, T3Palette.BorderSelected);
    }

    private static ProviderUsageSnapshot? ResolveDisplayedUsage(BackendSnapshot snapshot, OverlayUiState uiState)
    {
        if (snapshot.UsageByProvider.Count == 0)
        {
            return null;
        }

        ProviderKind targetKind = uiState.LimitsMode == UsageLimitsMode.Pinned
            ? uiState.PinnedLimitsProvider
            : snapshot.Threads.FirstOrDefault(t => t.ThreadId == uiState.SelectedThreadId)?.Provider
              ?? ProviderKind.Antigravity;

        if (snapshot.UsageByProvider.TryGetValue(targetKind, out ProviderUsageSnapshot? exact))
        {
            return exact;
        }

        return snapshot.UsageByProvider.Values.FirstOrDefault();
    }
}
