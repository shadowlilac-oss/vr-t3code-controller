using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Drawer;

/// <summary>
/// Renders a pending Approval override in the bottom drawer.
/// Strictly NEVER displays a voice/mic button on approvals.
/// </summary>
public static class ApprovalOverrideRenderer
{
    public static void Draw(
        SKCanvas canvas,
        PendingInputItem item,
        int activeIndex,
        int totalPending,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        DrawOverrideHeader(canvas, item, activeIndex, totalPending, T3Palette.StatusApproval, hoveredZoneId, fonts, hitZones);

        float contentLeft = 32f;
        float contentRight = PanelMetrics.DrawerWidth - 32f;

        // Title + kind pill
        VectorIcons.DrawShield(canvas, contentLeft + 16f, 114f, 13f, T3Palette.StatusApproval);
        string title = item.ApprovalTitle ?? "Approval requested";
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, title, contentLeft + 40f, 114f, fonts.TitleLarge, T3Palette.TextPrimary);

        if (!string.IsNullOrWhiteSpace(item.ApprovalKindLabel))
        {
            float titleW = fonts.TitleLarge.MeasureText(title);
            var kindRect = new SKRect(contentLeft + 56f + titleW, 96f, contentLeft + 56f + titleW + 124f, 132f);
            CanvasPrimitives.DrawRoundedSurface(canvas, kindRect, 9f, T3Palette.WithAlpha(T3Palette.StatusApproval, 38), T3Palette.WithAlpha(T3Palette.StatusApproval, 120), 1.2f);
            CanvasPrimitives.DrawCenteredText(canvas, item.ApprovalKindLabel, kindRect.MidX, kindRect.MidY, fonts.Badge, T3Palette.StatusApproval);
        }

        // Monospace command / file path block
        var cmdBox = new SKRect(contentLeft, 152f, contentRight, 348f);
        CanvasPrimitives.DrawRoundedSurface(canvas, cmdBox, 14f, T3Palette.CodeBlockBackground, T3Palette.BorderSubtle, 1.4f);

        string preview = item.ApprovalCommandOrPath ?? item.ApprovalDetail ?? "Agent requests permission to proceed.";
        List<string> cmdLines = TextWrapHelper.WrapLines(preview, fonts.MonoBody, cmdBox.Width - 44f, maxLines: 5);
        float cy = cmdBox.Top + 42f;
        foreach (string line in cmdLines)
        {
            CanvasPrimitives.DrawTextLeft(canvas, line, cmdBox.Left + 22f, cy, fonts.MonoBody, T3Palette.TextCode);
            cy += 32f;
        }

        if (!string.IsNullOrWhiteSpace(item.ApprovalDetail) && item.ApprovalDetail != preview)
        {
            string detail = TextWrapHelper.Ellipsize(item.ApprovalDetail, fonts.Body, contentRight - contentLeft);
            CanvasPrimitives.DrawTextLeft(canvas, detail, contentLeft, 396f, fonts.Body, T3Palette.TextSecondary);
        }

        // Three large VR-tappable action buttons at the bottom
        float btnTop = 496f;
        float btnH = 84f;
        float gap = 20f;
        float availW = contentRight - contentLeft - (gap * 2f);
        float wApprove = availW * 0.36f;
        float wSession = availW * 0.36f;
        float wDecline = availW - wApprove - wSession;

        var approveRect = new SKRect(contentLeft, btnTop, contentLeft + wApprove, btnTop + btnH);
        var sessionRect = new SKRect(approveRect.Right + gap, btnTop, approveRect.Right + gap + wSession, btnTop + btnH);
        var declineRect = new SKRect(sessionRect.Right + gap, btnTop, contentRight, btnTop + btnH);

        // Primary Approve button
        SKColor approveFill = hoveredZoneId == "appr-accept" ? SKColors.White : T3Palette.PrimaryButtonFill;
        CanvasPrimitives.DrawRoundedSurface(canvas, approveRect, 14f, approveFill);
        CanvasPrimitives.DrawCenteredText(canvas, "Approve", approveRect.MidX, approveRect.MidY, fonts.Heading, T3Palette.PrimaryButtonText);
        hitZones.RegisterRect("appr-accept", HitActionKind.ApproveOnce, approveRect, item.RequestId);

        // Approve for Session button
        SKColor sessFill = hoveredZoneId == "appr-session" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, sessionRect, 14f, sessFill, T3Palette.BorderStrong, 1.6f);
        CanvasPrimitives.DrawCenteredText(canvas, "Always (Session)", sessionRect.MidX, sessionRect.MidY, fonts.Heading, T3Palette.TextPrimary);
        hitZones.RegisterRect("appr-session", HitActionKind.ApproveForSession, sessionRect, item.RequestId);

        // Decline button
        SKColor decFill = hoveredZoneId == "appr-decline" ? SKColor.Parse("#3b1c24") : T3Palette.StatusErrorSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, declineRect, 14f, decFill, T3Palette.WithAlpha(T3Palette.StatusError, 160), 1.6f);
        CanvasPrimitives.DrawCenteredText(canvas, "Decline", declineRect.MidX, declineRect.MidY, fonts.Heading, T3Palette.StatusError);
        hitZones.RegisterRect("appr-decline", HitActionKind.DeclineApproval, declineRect, item.RequestId);
    }

    public static void DrawOverrideHeader(
        SKCanvas canvas,
        PendingInputItem item,
        int activeIndex,
        int totalPending,
        SKColor accentColor,
        string? hoveredZoneId,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        float midY = 40f;

        // Queue badge ("1 / 2"), tappable to cycle when multiple items are queued
        string badgeText = $"{activeIndex + 1} / {Math.Max(1, totalPending)}";
        var badgeRect = new SKRect(28f, 16f, 114f, 64f);
        SKColor badgeBg = hoveredZoneId == "override-cycle"
            ? T3Palette.WithAlpha(accentColor, 65)
            : T3Palette.WithAlpha(accentColor, 40);
        CanvasPrimitives.DrawRoundedSurface(canvas, badgeRect, 12f, badgeBg, T3Palette.WithAlpha(accentColor, 175), 1.6f);
        CanvasPrimitives.DrawCenteredText(canvas, badgeText, badgeRect.MidX, badgeRect.MidY, fonts.SmallMedium, accentColor);
        if (totalPending > 1)
        {
            hitZones.RegisterRect("override-cycle", HitActionKind.CyclePendingOverride, badgeRect);
        }

        var monoRect = new SKRect(badgeRect.Right + 16f, 23f, badgeRect.Right + 50f, 57f);
        CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, item.ProjectMonogram, item.ProjectAccentHex, fonts);

        // VR-sized "Thread" peek button on the right
        var peekRect = new SKRect(PanelMetrics.DrawerWidth - 28f - 152f, 14f, PanelMetrics.DrawerWidth - 28f, 66f);
        SKColor peekBg = hoveredZoneId == "override-peek" ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        CanvasPrimitives.DrawRoundedSurface(canvas, peekRect, 12f, peekBg, T3Palette.BorderStrong, 1.5f);
        CanvasPrimitives.DrawCenteredText(canvas, "Thread", peekRect.MidX, peekRect.MidY, fonts.BodyMedium, T3Palette.TextPrimary);
        hitZones.RegisterRect("override-peek", HitActionKind.PeekBehindOverride, peekRect, item.ThreadId);

        string context = $"{item.ProjectName} · {item.EnvironmentName} · {item.ThreadTitle}";
        string clipped = TextWrapHelper.Ellipsize(context, fonts.BodyMedium, peekRect.Left - monoRect.Right - 28f);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, monoRect.Right + 12f, midY, fonts.BodyMedium, T3Palette.TextSecondary);

        using var sep = new SKPaint { Color = T3Palette.BorderSubtle, StrokeWidth = 1.2f };
        canvas.DrawLine(24f, 76f, PanelMetrics.DrawerWidth - 24f, 76f, sep);
    }
}
