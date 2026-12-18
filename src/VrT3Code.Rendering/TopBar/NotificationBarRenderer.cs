using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

/// <summary>
/// Renders up to 3 stacked VR-sized notifications directly above the wrist base bar
/// for approvals, agent questions, and finished threads.
/// Tapping X strictly hides that notification without settling, declining, or mutating any thread.
/// </summary>
public static class NotificationBarRenderer
{
    public static void Draw(
        SKCanvas canvas,
        IReadOnlyList<WristNotification> notifications,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        if (notifications.Count == 0)
        {
            return;
        }

        int visibleCount = Math.Min(PanelMetrics.MaxVisibleNotifications, notifications.Count);
        int overflowCount = Math.Max(0, notifications.Count - visibleCount);

        for (int i = 0; i < visibleCount; i++)
        {
            SKRect rowRect = PanelMetrics.GetNotificationRowBounds(i, visibleCount);
            DrawRow(
                canvas,
                notifications[i],
                rowRect,
                overflowBadgeCount: i == 0 ? overflowCount : 0,
                hoveredZoneId,
                fonts,
                hitZones);
        }
    }

    private static void DrawRow(
        SKCanvas canvas,
        WristNotification item,
        SKRect bar,
        int overflowBadgeCount,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        SKColor accent = item.Kind switch
        {
            WristNotificationKind.ApprovalNeeded => T3Palette.StatusApproval,
            WristNotificationKind.QuestionNeeded => T3Palette.StatusInput,
            _ => T3Palette.StatusDone,
        };

        CanvasPrimitives.DrawRoundedSurface(
            canvas,
            bar,
            18f,
            T3Palette.CardBackground,
            T3Palette.WithAlpha(accent, 150),
            1.6f);

        float midY = bar.MidY;
        float btnH = 76f;

        // Close (X) button on far right (96x76 VR target) — ONLY hides the notification
        string dismissZoneId = $"notif-dismiss-{item.NotificationId}";
        float closeW = 96f;
        var closeRect = new SKRect(bar.Right - 10f - closeW, midY - (btnH * 0.5f), bar.Right - 10f, midY + (btnH * 0.5f));
        SKColor closeBg = hoveredZoneId == dismissZoneId ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, closeRect, 14f, closeBg, T3Palette.BorderStrong, 1.6f);
        VectorIcons.DrawCloseX(canvas, closeRect.MidX, closeRect.MidY, 13.5f, T3Palette.TextPrimary, 3.4f);
        hitZones.RegisterRect(dismissZoneId, HitActionKind.DismissNotification, closeRect, item.NotificationId);

        // Primary action button beside X (196x76 VR target): Settle for Done, Open for Approval/Question
        bool isDone = item.Kind == WristNotificationKind.ThreadDone;
        string actionZoneId = isDone ? $"notif-settle-{item.NotificationId}" : $"notif-open-{item.NotificationId}";
        string actionLabel = isDone ? "Settle" : "Open";
        HitActionKind actionKind = isDone ? HitActionKind.SettleDoneNotification : HitActionKind.FocusPendingNotification;
        string actionTarget = isDone ? item.ThreadId : (item.RequestId ?? item.ThreadId);

        float actionW = 196f;
        var actionRect = new SKRect(closeRect.Left - 14f - actionW, midY - (btnH * 0.5f), closeRect.Left - 14f, midY + (btnH * 0.5f));
        SKColor actionBg = hoveredZoneId == actionZoneId
            ? T3Palette.WithAlpha(accent, 68)
            : T3Palette.WithAlpha(accent, 40);
        CanvasPrimitives.DrawRoundedSurface(canvas, actionRect, 14f, actionBg, accent, 1.8f);
        CanvasPrimitives.DrawCenteredText(canvas, actionLabel, actionRect.MidX, actionRect.MidY, fonts.Heading, accent);
        hitZones.RegisterRect(actionZoneId, actionKind, actionRect, actionTarget);

        float textRightLimit = actionRect.Left - 18f;

        if (overflowBadgeCount > 0)
        {
            string moreLabel = $"+{overflowBadgeCount} more";
            float moreW = fonts.SmallMedium.MeasureText(moreLabel) + 28f;
            var moreRect = new SKRect(textRightLimit - moreW, midY - 20f, textRightLimit, midY + 20f);
            CanvasPrimitives.DrawRoundedSurface(canvas, moreRect, 10f, T3Palette.ElevatedSurface, T3Palette.BorderSubtle, 1.2f);
            CanvasPrimitives.DrawCenteredText(canvas, moreLabel, moreRect.MidX, moreRect.MidY, fonts.SmallMedium, T3Palette.TextSecondary);
            textRightLimit = moreRect.Left - 14f;
        }

        // Left type icon matching Approval / Question / Done
        float iconCx = bar.Left + 34f;
        switch (item.Kind)
        {
            case WristNotificationKind.ApprovalNeeded:
                VectorIcons.DrawShield(canvas, iconCx, midY, 14f, accent);
                break;
            case WristNotificationKind.QuestionNeeded:
                VectorIcons.DrawQuestionCircle(canvas, iconCx, midY, 14f, accent);
                break;
            default:
                VectorIcons.DrawCheckCircle(canvas, iconCx, midY, 14f, accent);
                break;
        }

        var monoRect = new SKRect(bar.Left + 62f, midY - 19f, bar.Left + 100f, midY + 19f);
        CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, item.ProjectMonogram, item.ProjectAccentHex, fonts);

        // Compact type tag pill so mixed notification stacks scan instantly
        string typeTag = item.Kind switch
        {
            WristNotificationKind.ApprovalNeeded => "Approval",
            WristNotificationKind.QuestionNeeded => "Question",
            _ => "Done",
        };
        float tagW = fonts.SmallMedium.MeasureText(typeTag) + 24f;
        var tagRect = new SKRect(monoRect.Right + 14f, midY - 18f, monoRect.Right + 14f + tagW, midY + 18f);
        CanvasPrimitives.DrawRoundedSurface(canvas, tagRect, 9f, T3Palette.WithAlpha(accent, 34), T3Palette.WithAlpha(accent, 115), 1.2f);
        CanvasPrimitives.DrawCenteredText(canvas, typeTag, tagRect.MidX, tagRect.MidY, fonts.SmallMedium, accent);

        string message = BuildMessage(item);
        float textLeft = tagRect.Right + 14f;
        string clipped = TextWrapHelper.Ellipsize(message, fonts.Heading, Math.Max(100f, textRightLimit - textLeft));
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, textLeft, midY, fonts.Heading, T3Palette.TextPrimary);

        var bodyHit = new SKRect(bar.Left + 6f, bar.Top + 6f, actionRect.Left - 10f, bar.Bottom - 6f);
        HitActionKind bodyAction = isDone ? HitActionKind.SelectThread : HitActionKind.FocusPendingNotification;
        string bodyTarget = isDone ? item.ThreadId : (item.RequestId ?? item.ThreadId);
        hitZones.RegisterRect($"notif-body-{item.NotificationId}", bodyAction, bodyHit, bodyTarget);
    }

    private static string BuildMessage(WristNotification item)
    {
        if (item.Kind == WristNotificationKind.ThreadDone)
        {
            return $"{item.ProjectName} · {item.ThreadTitle} is done";
        }

        if (!string.IsNullOrWhiteSpace(item.DetailText))
        {
            return $"{item.ProjectName} · {item.DetailText} · {item.ThreadTitle}";
        }

        return $"{item.ProjectName} · {item.ThreadTitle}";
    }
}
