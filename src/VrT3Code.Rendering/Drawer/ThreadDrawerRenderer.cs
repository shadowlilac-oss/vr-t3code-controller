using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;
using VrT3Code.Rendering.Timeline;

namespace VrT3Code.Rendering.Drawer;

/// <summary>
/// Renders the normal thread timeline drawer: compact top bar, feed directly on the drawer surface
/// (zero wasted nested padding), right-rail STT mic + crimson Stop button underneath, and live voice banner.
/// </summary>
public static class ThreadDrawerRenderer
{
    public static float Draw(
        SKCanvas canvas,
        BackendSnapshot snapshot,
        OverlayUiState uiState,
        float feedScrollPx,
        bool showJumpToBottom,
        string? hoveredZoneId,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        ThreadSummary? thread = snapshot.Threads.FirstOrDefault(t => !t.IsSettled && t.ThreadId == uiState.SelectedThreadId)
            ?? snapshot.Threads.FirstOrDefault(t => !t.IsSettled);

        DrawHeader(canvas, thread, snapshot.PendingInputs.Count, hoveredZoneId, fonts, hitZones);

        ThreadDetail? detail = thread is not null && snapshot.ThreadDetails.TryGetValue(thread.ThreadId, out ThreadDetail? d)
            ? d
            : null;

        SKRect feedViewport = PanelMetrics.DrawerFeedViewport;
        float contentHeight = TimelineFeedRenderer.Render(
            canvas,
            detail,
            uiState,
            feedViewport,
            feedScrollPx,
            showJumpToBottom,
            hoveredZoneId,
            now,
            nowMs,
            fonts,
            hitZones);

        RightRailRenderer.DrawLiveVoiceBannerIfActive(canvas, uiState.VoiceSession, feedViewport, hoveredZoneId, fonts, hitZones);

        bool canStop = thread is not null &&
                       thread.Status is ThreadActivityStatus.Working or ThreadActivityStatus.NeedsApproval or ThreadActivityStatus.NeedsInput;

        RightRailRenderer.DrawVoiceAndStopButtons(
            canvas,
            uiState.VoiceSession,
            canStop: canStop,
            showStopButton: true,
            voiceAvailable: snapshot.VoiceStatus.Available,
            hoveredZoneId: hoveredZoneId,
            fonts: fonts,
            hitZones: hitZones);

        return contentHeight;
    }

    private static void DrawHeader(
        SKCanvas canvas,
        ThreadSummary? thread,
        int pendingCount,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        float midY = PanelMetrics.DrawerHeaderHeight * 0.5f;
        float btnTop = 11f;
        float btnBottom = PanelMetrics.DrawerHeaderHeight - 11f; // 74px tall VR targets

        // Close button (VR-sized 92x74)
        var closeRect = new SKRect(PanelMetrics.DrawerWidth - 24f - 92f, btnTop, PanelMetrics.DrawerWidth - 24f, btnBottom);
        SKColor closeBg = hoveredZoneId == "drawer-close" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, closeRect, 14f, closeBg, T3Palette.BorderStrong, 1.6f);
        VectorIcons.DrawCloseX(canvas, closeRect.MidX, closeRect.MidY, 13.5f, T3Palette.TextPrimary, 3.4f);
        hitZones.RegisterRect("drawer-close", HitActionKind.CloseDrawer, closeRect);

        float rightLimit = closeRect.Left - 16f;

        // VR-sized Settle button (184x74) beside Close for any unsettled thread
        if (thread is not null && !thread.IsSettled)
        {
            bool isDone = thread.Status == ThreadActivityStatus.Done;
            var settleRect = new SKRect(rightLimit - 184f, btnTop, rightLimit, btnBottom);
            SKColor settleBg = isDone
                ? (hoveredZoneId == "drawer-settle" ? T3Palette.WithAlpha(T3Palette.StatusDone, 66) : T3Palette.WithAlpha(T3Palette.StatusDone, 40))
                : (hoveredZoneId == "drawer-settle" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface);
            SKColor settleBorder = isDone ? T3Palette.StatusDone : T3Palette.BorderStrong;
            SKColor settleText = isDone ? T3Palette.StatusDone : T3Palette.TextPrimary;

            CanvasPrimitives.DrawRoundedSurface(canvas, settleRect, 14f, settleBg, settleBorder, 1.7f);
            CanvasPrimitives.DrawCenteredText(canvas, "Settle", settleRect.MidX, settleRect.MidY, fonts.Heading, settleText);
            hitZones.RegisterRect("drawer-settle", HitActionKind.SettleThread, settleRect, thread.ThreadId);
            rightLimit = settleRect.Left - 16f;
        }

        // When peeking behind pending inputs, render a large VR "Input (N)" button (200x74) to return
        if (pendingCount > 0)
        {
            string inputLabel = $"Input ({pendingCount})";
            var inputRect = new SKRect(rightLimit - 200f, btnTop, rightLimit, btnBottom);
            SKColor bg = hoveredZoneId == "drawer-return-input"
                ? T3Palette.WithAlpha(T3Palette.StatusApproval, 70)
                : T3Palette.WithAlpha(T3Palette.StatusApproval, 44);
            CanvasPrimitives.DrawRoundedSurface(canvas, inputRect, 14f, bg, T3Palette.StatusApproval, 1.8f);
            CanvasPrimitives.DrawCenteredText(canvas, inputLabel, inputRect.MidX, inputRect.MidY, fonts.Heading, T3Palette.StatusApproval);
            hitZones.RegisterRect("drawer-return-input", HitActionKind.ReturnToPendingOverride, inputRect);
            rightLimit = inputRect.Left - 16f;
        }

        if (thread is not null)
        {
            var monoRect = new SKRect(28f, midY - 20f, 68f, midY + 20f);
            CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, thread.ProjectMonogram, thread.ProjectAccentHex, fonts);

            string title = $"{thread.ProjectName} · {thread.Title}";
            string clipped = TextWrapHelper.Ellipsize(title, fonts.TitleLarge, rightLimit - monoRect.Right - 22f);
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, monoRect.Right + 14f, midY, fonts.TitleLarge, T3Palette.TextPrimary);
        }
        else
        {
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, "No thread selected", 28f, midY, fonts.TitleLarge, T3Palette.TextMuted);
        }

        using var sep = new SKPaint { Color = T3Palette.BorderSubtle, StrokeWidth = 1.2f };
        canvas.DrawLine(24f, PanelMetrics.DrawerHeaderHeight, PanelMetrics.DrawerWidth - 24f, PanelMetrics.DrawerHeaderHeight, sep);
    }
}
