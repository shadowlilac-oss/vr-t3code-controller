using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

/// <summary>
/// Renders the complete Top Surface (1536x508):
/// optional top Done notification bar (with Settle + dismiss X), (+) button,
/// smoothly animated priority-ordered thread cards, scroll track, and usage limit bars.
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
        HitZoneRegistry hitZones,
        IReadOnlyList<AnimatedThreadCardSlot>? animatedSlots = null,
        PointerCursorState? pointerCursor = null)
    {
        hitZones.Clear();
        canvas.Clear(SKColors.Transparent);

        // Stacked floating notifications above the base bar (approvals, questions, done threads)
        NotificationBarRenderer.Draw(canvas, uiState.Notifications, hoveredZoneId, fonts, hitZones);

        SKRect outer = PanelMetrics.BaseBarOuterBounds;
        CanvasPrimitives.DrawRoundedSurface(canvas, outer, PanelMetrics.OuterRadius, T3Palette.PanelBackground, T3Palette.BorderSubtle, 1.5f);

        PlusButtonRenderer.Draw(
            canvas,
            isActive: uiState.IsDrawerOpen && uiState.IsNewThreadOpen,
            isHovered: hoveredZoneId == "top-plus",
            hitZones);

        IReadOnlyList<AnimatedThreadCardSlot> slots = animatedSlots ?? BuildStaticOrderedSlots(snapshot.Threads);
        float contentWidth = RenderThreadCards(
            canvas,
            snapshot,
            slots,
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

        if (pointerCursor.HasValue)
        {
            PointerCursorRenderer.Draw(canvas, pointerCursor.Value);
        }

        return contentWidth;
    }

    private static AnimatedThreadCardSlot[] BuildStaticOrderedSlots(IReadOnlyList<ThreadSummary> threads)
    {
        IReadOnlyList<ThreadSummary> ordered = ThreadOrderingPolicy.OrderForWristBar(threads);
        float stride = PanelMetrics.CardWidth + PanelMetrics.CardGap;
        var slots = new AnimatedThreadCardSlot[ordered.Count];
        for (int i = 0; i < ordered.Count; i++)
        {
            float x = i * stride;
            slots[i] = new AnimatedThreadCardSlot(ordered[i], x, x, 1f);
        }

        return slots;
    }

    private static float RenderThreadCards(
        SKCanvas canvas,
        BackendSnapshot snapshot,
        IReadOnlyList<AnimatedThreadCardSlot> slots,
        OverlayUiState uiState,
        float scrollPx,
        string? hoveredZoneId,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        SKRect viewport = PanelMetrics.CardsViewport;
        if (slots.Count == 0)
        {
            string msg = snapshot.IsConnected
                ? "No active threads in T3 Code. Tap (+) to start one."
                : snapshot.ConnectionLabel;
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, msg, viewport.Left + 12f, viewport.MidY, fonts.Body, T3Palette.TextMuted);
            return 0f;
        }

        float totalWidth = (slots.Count * PanelMetrics.CardWidth) +
                           (Math.Max(0, slots.Count - 1) * PanelMetrics.CardGap);

        canvas.Save();
        canvas.ClipRect(viewport);

        // Draw Done cards first and urgent/active cards on top so gliding animations layer naturally
        for (int pass = 0; pass < 2; pass++)
        {
            bool drawUrgentPass = pass == 1;
            for (int i = 0; i < slots.Count; i++)
            {
                AnimatedThreadCardSlot slot = slots[i];
                bool isUrgent = ThreadOrderingPolicy.GetPriorityTier(slot.Thread.Status) == 0;
                if (isUrgent != drawUrgentPass)
                {
                    continue;
                }

                float x = PanelMetrics.CardsViewportLeft + slot.VisualX - scrollPx;
                var cardRect = new SKRect(x, PanelMetrics.CardTop, x + PanelMetrics.CardWidth, PanelMetrics.CardTop + PanelMetrics.CardHeight);
                if (cardRect.Right < viewport.Left - 8f || cardRect.Left > viewport.Right + 8f)
                {
                    continue;
                }

                bool isSelected = string.Equals(uiState.SelectedThreadId, slot.Thread.ThreadId, StringComparison.Ordinal);
                bool isHovered = string.Equals(hoveredZoneId, $"card-{slot.Thread.ThreadId}", StringComparison.Ordinal);
                ThreadCardRenderer.Draw(canvas, slot.Thread, cardRect, isSelected, isHovered, now, nowMs, fonts, hitZones);
            }
        }

        // Smooth right-edge fade when more cards sit off-screen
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
