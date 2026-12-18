using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

/// <summary>
/// Renders a compact floating notification bar above the wrist base bar when a thread finishes.
/// Tapping Settle settles that thread; tapping X only hides the notification without settling.
/// </summary>
public static class NotificationBarRenderer
{
    public static void Draw(
        SKCanvas canvas,
        IReadOnlyList<DoneThreadNotification> notifications,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        if (notifications.Count == 0)
        {
            return;
        }

        DoneThreadNotification active = notifications[0];
        SKRect bar = PanelMetrics.NotificationBarBounds;
        CanvasPrimitives.DrawRoundedSurface(
            canvas,
            bar,
            16f,
            T3Palette.CardBackground,
            T3Palette.WithAlpha(T3Palette.StatusDone, 145),
            1.5f);

        float midY = bar.MidY;

        // Close (X) button on far right — ONLY hides the notification, NEVER settles
        float closeW = 50f;
        float btnH = 44f;
        var closeRect = new SKRect(bar.Right - 10f - closeW, midY - (btnH * 0.5f), bar.Right - 10f, midY + (btnH * 0.5f));
        SKColor closeBg = hoveredZoneId == "notif-dismiss" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, closeRect, 10f, closeBg, T3Palette.BorderStrong, 1.3f);
        VectorIcons.DrawCloseX(canvas, closeRect.MidX, closeRect.MidY, 8.5f, T3Palette.TextSecondary, 2.4f);
        hitZones.RegisterRect("notif-dismiss", HitActionKind.DismissDoneNotification, closeRect, active.ThreadId);

        // Settle button immediately to the left of X
        float settleW = 116f;
        var settleRect = new SKRect(closeRect.Left - 10f - settleW, midY - (btnH * 0.5f), closeRect.Left - 10f, midY + (btnH * 0.5f));
        SKColor settleBg = hoveredZoneId == "notif-settle"
            ? T3Palette.WithAlpha(T3Palette.StatusDone, 62)
            : T3Palette.WithAlpha(T3Palette.StatusDone, 36);
        CanvasPrimitives.DrawRoundedSurface(canvas, settleRect, 10f, settleBg, T3Palette.StatusDone, 1.4f);
        CanvasPrimitives.DrawCenteredText(canvas, "Settle", settleRect.MidX, settleRect.MidY, fonts.SmallMedium, T3Palette.StatusDone);
        hitZones.RegisterRect("notif-settle", HitActionKind.SettleDoneNotification, settleRect, active.ThreadId);

        float textRightLimit = settleRect.Left - 16f;

        if (notifications.Count > 1)
        {
            string moreLabel = $"+{notifications.Count - 1} more";
            float moreW = fonts.Badge.MeasureText(moreLabel) + 22f;
            var moreRect = new SKRect(textRightLimit - moreW, midY - 15f, textRightLimit, midY + 15f);
            CanvasPrimitives.DrawRoundedSurface(canvas, moreRect, 8f, T3Palette.ElevatedSurface, T3Palette.BorderSubtle, 1f);
            CanvasPrimitives.DrawCenteredText(canvas, moreLabel, moreRect.MidX, moreRect.MidY, fonts.Badge, T3Palette.TextSecondary);
            textRightLimit = moreRect.Left - 12f;
        }

        // Left check icon + project monogram + clickable message body
        VectorIcons.DrawCheckCircle(canvas, bar.Left + 26f, midY, 10.5f, T3Palette.StatusDone);

        var monoRect = new SKRect(bar.Left + 48f, midY - 15f, bar.Left + 78f, midY + 15f);
        CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, active.ProjectMonogram, active.ProjectAccentHex, fonts);

        string message = $"{active.ProjectName} · {active.ThreadTitle} is done";
        string clipped = TextWrapHelper.Ellipsize(message, fonts.BodyMedium, Math.Max(80f, textRightLimit - (monoRect.Right + 12f)));
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, monoRect.Right + 12f, midY, fonts.BodyMedium, T3Palette.TextPrimary);

        var bodyHit = new SKRect(bar.Left + 4f, bar.Top + 4f, settleRect.Left - 6f, bar.Bottom - 4f);
        hitZones.RegisterRect("notif-open", HitActionKind.SelectThread, bodyHit, active.ThreadId);
    }
}
