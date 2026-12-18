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
        VectorIcons.DrawShield(canvas, contentLeft + 16f, 138f, 14f, T3Palette.StatusApproval);
        string title = item.ApprovalTitle ?? "Approval requested";
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, title, contentLeft + 42f, 138f, fonts.TitleLarge, T3Palette.TextPrimary);

        if (!string.IsNullOrWhiteSpace(item.ApprovalKindLabel))
        {
            float titleW = fonts.TitleLarge.MeasureText(title);
            var kindRect = new SKRect(contentLeft + 58f + titleW, 118f, contentLeft + 58f + titleW + 132f, 158f);
            CanvasPrimitives.DrawRoundedSurface(canvas, kindRect, 10f, T3Palette.WithAlpha(T3Palette.StatusApproval, 38), T3Palette.WithAlpha(T3Palette.StatusApproval, 120), 1.3f);
            CanvasPrimitives.DrawCenteredText(canvas, item.ApprovalKindLabel, kindRect.MidX, kindRect.MidY, fonts.SmallMedium, T3Palette.StatusApproval);
        }

        // Monospace command / file path block
        var cmdBox = new SKRect(contentLeft, 178f, contentRight, 386f);
        CanvasPrimitives.DrawRoundedSurface(canvas, cmdBox, 14f, T3Palette.CodeBlockBackground, T3Palette.BorderSubtle, 1.4f);

        string preview = item.ApprovalCommandOrPath ?? item.ApprovalDetail ?? "Agent requests permission to proceed.";
        List<string> cmdLines = TextWrapHelper.WrapLines(preview, fonts.MonoBody, cmdBox.Width - 44f, maxLines: 5);
        float cy = cmdBox.Top + 44f;
        foreach (string line in cmdLines)
        {
            CanvasPrimitives.DrawTextLeft(canvas, line, cmdBox.Left + 22f, cy, fonts.MonoBody, T3Palette.TextCode);
            cy += 34f;
        }

        if (!string.IsNullOrWhiteSpace(item.ApprovalDetail) && item.ApprovalDetail != preview)
        {
            string detail = TextWrapHelper.Ellipsize(item.ApprovalDetail, fonts.Body, contentRight - contentLeft);
            CanvasPrimitives.DrawTextLeft(canvas, detail, contentLeft, 434f, fonts.Body, T3Palette.TextSecondary);
        }

        // Three large VR-tappable action buttons at the bottom (102px tall)
        float btnTop = 526f;
        float btnH = 102f;
        float gap = 22f;
        float availW = contentRight - contentLeft - (gap * 2f);
        float wApprove = availW * 0.36f;
        float wSession = availW * 0.36f;
        float wDecline = availW - wApprove - wSession;

        var approveRect = new SKRect(contentLeft, btnTop, contentLeft + wApprove, btnTop + btnH);
        var sessionRect = new SKRect(approveRect.Right + gap, btnTop, approveRect.Right + gap + wSession, btnTop + btnH);
        var declineRect = new SKRect(sessionRect.Right + gap, btnTop, contentRight, btnTop + btnH);

        // Primary Approve button
        SKColor approveFill = hoveredZoneId == "appr-accept" ? SKColors.White : T3Palette.PrimaryButtonFill;
        CanvasPrimitives.DrawRoundedSurface(canvas, approveRect, 16f, approveFill);
        CanvasPrimitives.DrawCenteredText(canvas, "Approve", approveRect.MidX, approveRect.MidY, fonts.TitleLarge, T3Palette.PrimaryButtonText);
        hitZones.RegisterRect("appr-accept", HitActionKind.ApproveOnce, approveRect, item.RequestId);

        // Approve for Session button
        SKColor sessFill = hoveredZoneId == "appr-session" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, sessionRect, 16f, sessFill, T3Palette.BorderStrong, 1.8f);
        CanvasPrimitives.DrawCenteredText(canvas, "Always (Session)", sessionRect.MidX, sessionRect.MidY, fonts.TitleLarge, T3Palette.TextPrimary);
        hitZones.RegisterRect("appr-session", HitActionKind.ApproveForSession, sessionRect, item.RequestId);

        // Decline button
        SKColor decFill = hoveredZoneId == "appr-decline" ? SKColor.Parse("#3b1c24") : T3Palette.StatusErrorSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, declineRect, 16f, decFill, T3Palette.WithAlpha(T3Palette.StatusError, 175), 1.8f);
        CanvasPrimitives.DrawCenteredText(canvas, "Decline", declineRect.MidX, declineRect.MidY, fonts.TitleLarge, T3Palette.StatusError);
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
        float midY = PanelMetrics.DrawerHeaderHeight * 0.5f;
        float btnTop = 11f;
        float btnBottom = PanelMetrics.DrawerHeaderHeight - 11f; // 74px tall VR targets

        // Queue badge ("1 / 2"), 136x74 VR target to cycle when multiple items are queued
        string badgeText = $"{activeIndex + 1} / {Math.Max(1, totalPending)}";
        var badgeRect = new SKRect(24f, btnTop, 160f, btnBottom);
        SKColor badgeBg = hoveredZoneId == "override-cycle"
            ? T3Palette.WithAlpha(accentColor, 68)
            : T3Palette.WithAlpha(accentColor, 42);
        CanvasPrimitives.DrawRoundedSurface(canvas, badgeRect, 14f, badgeBg, T3Palette.WithAlpha(accentColor, 185), 1.8f);
        CanvasPrimitives.DrawCenteredText(canvas, badgeText, badgeRect.MidX, badgeRect.MidY, fonts.Heading, accentColor);
        if (totalPending > 1)
        {
            hitZones.RegisterRect("override-cycle", HitActionKind.CyclePendingOverride, badgeRect);
        }

        var monoRect = new SKRect(badgeRect.Right + 18f, midY - 20f, badgeRect.Right + 58f, midY + 20f);
        CanvasPrimitives.DrawProjectMonogram(canvas, monoRect, item.ProjectMonogram, item.ProjectAccentHex, fonts);

        // VR-sized "Thread" peek button on the right (196x74)
        var peekRect = new SKRect(PanelMetrics.DrawerWidth - 24f - 196f, btnTop, PanelMetrics.DrawerWidth - 24f, btnBottom);
        SKColor peekBg = hoveredZoneId == "override-peek" ? T3Palette.CardHoverBackground : T3Palette.ElevatedSurface;
        CanvasPrimitives.DrawRoundedSurface(canvas, peekRect, 14f, peekBg, T3Palette.BorderStrong, 1.7f);
        CanvasPrimitives.DrawCenteredText(canvas, "Thread", peekRect.MidX, peekRect.MidY, fonts.Heading, T3Palette.TextPrimary);
        hitZones.RegisterRect("override-peek", HitActionKind.PeekBehindOverride, peekRect, item.ThreadId);

        string context = $"{item.ProjectName} · {item.EnvironmentName} · {item.ThreadTitle}";
        string clipped = TextWrapHelper.Ellipsize(context, fonts.Heading, peekRect.Left - monoRect.Right - 28f);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, clipped, monoRect.Right + 14f, midY, fonts.Heading, T3Palette.TextSecondary);

        using var sep = new SKPaint { Color = T3Palette.BorderSubtle, StrokeWidth = 1.2f };
        canvas.DrawLine(24f, PanelMetrics.DrawerHeaderHeight, PanelMetrics.DrawerWidth - 24f, PanelMetrics.DrawerHeaderHeight, sep);
    }
}
