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
        ThreadSummary? thread = snapshot.Threads.FirstOrDefault(t => t.ThreadId == uiState.SelectedThreadId)
            ?? (snapshot.Threads.Count > 0 ? snapshot.Threads[0] : null);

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
        float midY = 36f;

        // Close button (VR-sized 58x48)
        var closeRect = new SKRect(PanelMetrics.DrawerWidth - 24f - 58f, 12f, PanelMetrics.DrawerWidth - 24f, 60f);
        SKColor closeBg = hoveredZoneId == "drawer-close" ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        CanvasPrimitives.DrawRoundedSurface(canvas, closeRect, 11f, closeBg, T3Palette.BorderStrong, 1.4f);
        VectorIcons.DrawCloseX(canvas, closeRect.MidX, closeRect.MidY, 9.5f, T3Palette.TextPrimary, 2.6f);
        hitZones.RegisterRect("drawer-close", HitActionKind.CloseDrawer, closeRect);

        float rightLimit = closeRect.Left - 14f;

        // VR-sized Settle button next to Close for any active/done thread
        if (thread is not null && !thread.IsSettled)
        {
            bool isDone = thread.Status == ThreadActivityStatus.Done;
            var settleRect = new SKRect(rightLimit - 122f, 12f, rightLimit, 60f);
            SKColor settleBg = isDone
                ? (hoveredZoneId == "drawer-settle" ? T3Palette.WithAlpha(T3Palette.StatusDone, 62) : T3Palette.WithAlpha(T3Palette.StatusDone, 36))
                : (hoveredZoneId == "drawer-settle" ? T3Palette.CardHoverBackground : T3Palette.CardBackground);
            SKColor settleBorder = isDone ? T3Palette.StatusDone : T3Palette.BorderStrong;
            SKColor settleText = isDone ? T3Palette.StatusDone : T3Palette.TextPrimary;

            CanvasPrimitives.DrawRoundedSurface(canvas, settleRect, 11f, settleBg, settleBorder, 1.5f);
            CanvasPrimitives.DrawCenteredText(canvas, "Settle", settleRect.MidX, settleRect.MidY, fonts.BodyMedium, settleText);
            hitZones.RegisterRect("drawer-settle", HitActionKind.SettleThread, settleRect, thread.ThreadId);
            rightLimit = settleRect.Left - 12f;
        }

        // When peeking behind pending inputs, render a high-visibility VR "Input (N)" button to jump right back
        if (pendingCount > 0)
        {
            string inputLabel = $"Input ({pendingCount})";
            var inputRect = new SKRect(rightLimit - 156f, 12f, rightLimit, 60f);
            SKColor bg = hoveredZoneId == "drawer-return-input"
                ? T3Palette.WithAlpha(T3Palette.StatusApproval, 70)
                : T3Palette.WithAlpha(T3Palette.StatusApproval, 42);
            CanvasPrimitives.DrawRoundedSurface(canvas, inputRect, 11f, bg, T3Palette.StatusApproval, 1.6f);
            CanvasPrimitives.DrawCenteredText(canvas, inputLabel, inputRect.MidX, inputRect.MidY, fonts.BodyMedium, T3Palette.StatusApproval);
            hitZones.RegisterRect("drawer-return-input", HitActionKind.ReturnToPendingOverride, inputRect);
            rightLimit = inputRect.Left - 14f;
        }

        if (thread is not null)
        {
            var monoRect = new SKRect(28f, 19f, 62f, 53f);
            CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, thread.ProjectMonogram, thread.ProjectAccentHex, fonts);

            string title = $"{thread.ProjectName} · {thread.Title}";
            string clipped = TextWrapHelper.Ellipsize(title, fonts.Heading, rightLimit - monoRect.Right - 20f);
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, monoRect.Right + 12f, midY, fonts.Heading, T3Palette.TextPrimary);
        }
        else
        {
            CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, "No thread selected", 28f, midY, fonts.Heading, T3Palette.TextMuted);
        }

        using var sep = new SKPaint { Color = T3Palette.BorderSubtle, StrokeWidth = 1.2f };
        canvas.DrawLine(24f, PanelMetrics.DrawerHeaderHeight, PanelMetrics.DrawerWidth - 24f, PanelMetrics.DrawerHeaderHeight, sep);
    }
}
