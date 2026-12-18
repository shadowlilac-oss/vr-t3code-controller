using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

/// <summary>
/// Renders a VR-sized floating notification bar above the wrist base bar when a thread finishes.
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
            20f,
            T3Palette.CardBackground,
            T3Palette.WithAlpha(T3Palette.StatusDone, 155),
            1.6f);

        float midY = bar.MidY;
        float btnH = 78f;

        // Close (X) button on far right (96x78 VR target) — ONLY hides the notification, NEVER settles
        float closeW = 96f;
        var closeRect = new SKRect(bar.Right - 10f - closeW, midY - (btnH * 0.5f), bar.Right - 10f, midY + (btnH * 0.5f));
        SKColor closeBg = hoveredZoneId == "notif-dismiss" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, closeRect, 14f, closeBg, T3Palette.BorderStrong, 1.6f);
        VectorIcons.DrawCloseX(canvas, closeRect.MidX, closeRect.MidY, 13.5f, T3Palette.TextPrimary, 3.4f);
        hitZones.RegisterRect("notif-dismiss", HitActionKind.DismissDoneNotification, closeRect, active.ThreadId);

        // Settle button beside X with generous spacing (196x78 VR target)
        float settleW = 196f;
        var settleRect = new SKRect(closeRect.Left - 14f - settleW, midY - (btnH * 0.5f), closeRect.Left - 14f, midY + (btnH * 0.5f));
        SKColor settleBg = hoveredZoneId == "notif-settle"
            ? T3Palette.WithAlpha(T3Palette.StatusDone, 66)
            : T3Palette.WithAlpha(T3Palette.StatusDone, 40);
        CanvasPrimitives.DrawRoundedSurface(canvas, settleRect, 14f, settleBg, T3Palette.StatusDone, 1.8f);
        CanvasPrimitives.DrawCenteredText(canvas, "Settle", settleRect.MidX, settleRect.MidY, fonts.Heading, T3Palette.StatusDone);
        hitZones.RegisterRect("notif-settle", HitActionKind.SettleDoneNotification, settleRect, active.ThreadId);

        float textRightLimit = settleRect.Left - 18f;

        if (notifications.Count > 1)
        {
            string moreLabel = $"+{notifications.Count - 1} more";
            float moreW = fonts.SmallMedium.MeasureText(moreLabel) + 28f;
            var moreRect = new SKRect(textRightLimit - moreW, midY - 20f, textRightLimit, midY + 20f);
            CanvasPrimitives.DrawRoundedSurface(canvas, moreRect, 10f, T3Palette.ElevatedSurface, T3Palette.BorderSubtle, 1.2f);
            CanvasPrimitives.DrawCenteredText(canvas, moreLabel, moreRect.MidX, moreRect.MidY, fonts.SmallMedium, T3Palette.TextSecondary);
            textRightLimit = moreRect.Left - 14f;
        }

        // Left check icon + project monogram + clickable message body
        VectorIcons.DrawCheckCircle(canvas, bar.Left + 34f, midY, 14.5f, T3Palette.StatusDone);

        var monoRect = new SKRect(bar.Left + 62f, midY - 19f, bar.Left + 100f, midY + 19f);
        CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, active.ProjectMonogram, active.ProjectAccentHex, fonts);

        string message = $"{active.ProjectName} · {active.ThreadTitle} is done";
        string clipped = TextWrapHelper.Ellipsize(message, fonts.Heading, Math.Max(100f, textRightLimit - (monoRect.Right + 14f)));
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, monoRect.Right + 14f, midY, fonts.Heading, T3Palette.TextPrimary);

        var bodyHit = new SKRect(bar.Left + 6f, bar.Top + 6f, settleRect.Left - 10f, bar.Bottom - 6f);
        hitZones.RegisterRect("notif-open", HitActionKind.SelectThread, bodyHit, active.ThreadId);
    }
}
