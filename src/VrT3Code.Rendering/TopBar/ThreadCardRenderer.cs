using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Spatial;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

public static class ThreadCardRenderer
{
    public static void Draw(
        SKCanvas canvas,
        ThreadSummary thread,
        SKRect rect,
        bool isSelected,
        bool isHovered,
        DateTimeOffset now,
        long nowMs,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        bool needsAttention = thread.Status is ThreadActivityStatus.NeedsApproval or ThreadActivityStatus.NeedsInput;

        SKColor bg = isSelected
            ? T3Palette.CardSelectedBackground
            : isHovered
                ? T3Palette.CardHoverBackground
                : T3Palette.CardBackground;

        SKColor border = needsAttention
            ? (thread.Status == ThreadActivityStatus.NeedsApproval ? T3Palette.StatusApproval : T3Palette.StatusInput)
            : isSelected
                ? T3Palette.BorderSelected
                : T3Palette.BorderSubtle;

        float strokeW = needsAttention || isSelected ? 2.0f : 1.4f;
        CanvasPrimitives.DrawRoundedSurface(canvas, rect, PanelMetrics.CardRadius, bg, border, strokeW);

        // Top row: Monogram + Project Name on left, exact T3 Code Status on right
        float topY = rect.Top + 20f;
        var monogramRect = new SKRect(rect.Left + 20f, topY, rect.Left + 54f, topY + 34f);
        CanvasPrimitives.DrawProjectMonogram(canvas, monogramRect, thread.ProjectMonogram, thread.ProjectAccentHex, fonts);

        (string statusText, SKColor statusColor) = ResolveStatusDisplay(thread, now);
        float statusTextWidth = fonts.SmallMedium.MeasureText(statusText);
        float statusRight = rect.Right - 20f;
        float statusIconX = statusRight - statusTextWidth - 20f;
        float topMidY = monogramRect.MidY;

        DrawStatusIcon(canvas, thread.Status, statusIconX, topMidY, statusColor, nowMs);
        CanvasPrimitives.DrawTextRight(canvas, statusText, statusRight, topMidY + 7f, fonts.SmallMedium, statusColor);

        float projectMaxWidth = Math.Max(40f, statusIconX - 18f - (monogramRect.Right + 10f));
        string projectLabel = TextWrapHelper.Ellipsize(thread.ProjectName, fonts.SmallMedium, projectMaxWidth);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, projectLabel, monogramRect.Right + 10f, topMidY, fonts.SmallMedium, T3Palette.TextSecondary);

        // Middle: Thread title (up to 2 crisp lines)
        float titleLeft = rect.Left + 20f;
        float titleMaxW = rect.Width - 40f;
        List<string> titleLines = TextWrapHelper.WrapLines(thread.Title, fonts.CardTitle, titleMaxW, maxLines: 2);
        float titleY = rect.Top + 106f;
        SKColor titleColor = thread.Status == ThreadActivityStatus.Done && !isSelected
            ? T3Palette.TextSecondary
            : T3Palette.TextPrimary;
        for (int i = 0; i < titleLines.Count; i++)
        {
            CanvasPrimitives.DrawTextLeft(canvas, titleLines[i], titleLeft, titleY + (i * 34f), fonts.CardTitle, titleColor);
        }

        // Bottom row: Server-rack icon + Environment name on left, official T3 Code Provider mark on right
        float botY = rect.Bottom - 30f;
        VectorIcons.DrawServerRack(canvas, rect.Left + 20f, botY - 10f, 20f, T3Palette.TextMuted);
        string envName = TextWrapHelper.Ellipsize(thread.EnvironmentName, fonts.Small, rect.Width - 110f);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, envName, rect.Left + 48f, botY, fonts.Small, T3Palette.TextSecondary);

        ProviderLogoDrawer.Draw(canvas, thread.Provider, rect.Right - 34f, botY, 28f, thread.ProviderLabelOverride, fonts);

        // Register visible clipped hit zone within the card viewport
        SKRect clipped = SKRect.Intersect(rect, PanelMetrics.CardsViewport);
        if (!clipped.IsEmpty)
        {
            hitZones.RegisterRect($"card-{thread.ThreadId}", HitActionKind.SelectThread, clipped, thread.ThreadId);
        }
    }

    private static (string Label, SKColor Color) ResolveStatusDisplay(ThreadSummary thread, DateTimeOffset now)
    {
        return thread.Status switch
        {
            ThreadActivityStatus.NeedsApproval => ("Approval", T3Palette.StatusApproval),
            ThreadActivityStatus.NeedsInput => ("Input", T3Palette.StatusInput),
            ThreadActivityStatus.Working => (
                "Working " + DurationFormatter.FormatElapsed(
                    thread.ActiveTurnStartedAt.HasValue ? now - thread.ActiveTurnStartedAt.Value : TimeSpan.Zero),
                T3Palette.StatusWorking),
            ThreadActivityStatus.Stopped => ("Stopped", T3Palette.StatusStopped),
            ThreadActivityStatus.Done => ("Done", T3Palette.StatusDone),
            _ => ("Idle", T3Palette.TextMuted),
        };
    }

    private static void DrawStatusIcon(SKCanvas canvas, ThreadActivityStatus status, float cx, float cy, SKColor color, long nowMs)
    {
        switch (status)
        {
            case ThreadActivityStatus.Working:
                VectorIcons.DrawDashedSpinner(canvas, cx, cy, 9.5f, color, nowMs);
                break;
            case ThreadActivityStatus.NeedsApproval:
                VectorIcons.DrawShield(canvas, cx, cy, 9.5f, color);
                break;
            case ThreadActivityStatus.NeedsInput:
                VectorIcons.DrawQuestionCircle(canvas, cx, cy, 9.5f, color);
                break;
            case ThreadActivityStatus.Done:
                VectorIcons.DrawCheckCircle(canvas, cx, cy, 9.5f, color);
                break;
            case ThreadActivityStatus.Stopped:
                VectorIcons.DrawStopCircle(canvas, cx, cy, 9.5f, color);
                break;
        }
    }
}
