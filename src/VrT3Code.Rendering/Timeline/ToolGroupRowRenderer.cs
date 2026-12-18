using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Timeline;

public static class ToolGroupRowRenderer
{
    public static void Draw(
        SKCanvas canvas,
        MeasuredTimelineRow row,
        SKRect rowRect,
        SKRect clipViewport,
        bool isHovered,
        T3Fonts fonts,
        HitZoneRegistry hitZones)
    {
        SKColor bg = row.IsError
            ? T3Palette.StatusErrorSurface
            : isHovered
                ? T3Palette.CardHoverBackground
                : T3Palette.CardBackground;
        SKColor border = row.IsError
            ? T3Palette.WithAlpha(T3Palette.StatusError, 150)
            : T3Palette.BorderSubtle;

        CanvasPrimitives.DrawRoundedSurface(canvas, rowRect, 12f, bg, border, 1.2f);

        float headerMidY = rowRect.Top + 30f;
        SKColor iconColor = row.IsError ? T3Palette.StatusError : T3Palette.TextSecondary;
        VectorIcons.DrawWrench(canvas, rowRect.Left + 26f, headerMidY, 10f, iconColor);

        string summary = TextWrapHelper.Ellipsize(row.Label ?? "Ran tools", fonts.BodyMedium, rowRect.Width - 104f);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(
            canvas,
            summary,
            rowRect.Left + 48f,
            headerMidY,
            fonts.BodyMedium,
            row.IsError ? T3Palette.StatusError : T3Palette.TextPrimary);

        VectorIcons.DrawChevron(canvas, rowRect.Right - 26f, headerMidY, 6.5f, row.IsExpanded, T3Palette.TextMuted);

        if (row.IsExpanded && row.ToolSteps is { Count: > 0 })
        {
            float stepY = rowRect.Top + 62f;
            foreach (ToolStepItem step in row.ToolSteps)
            {
                bool failed = step.Status == ToolStepStatus.Error;
                SKColor dotColor = failed ? T3Palette.StatusError : T3Palette.StatusDone;
                using var dot = new SKPaint { Color = dotColor, IsAntialias = true };
                canvas.DrawCircle(rowRect.Left + 26f, stepY + 14f, 4f, dot);

                string lineText = string.IsNullOrWhiteSpace(step.Detail)
                    ? step.Label
                    : $"{step.Label}  ·  {step.Detail}";
                string clippedText = TextWrapHelper.Ellipsize(lineText, fonts.MonoSmall, rowRect.Width - 64f);
                CanvasPrimitives.DrawVerticallyCenteredLeftText(
                    canvas,
                    clippedText,
                    rowRect.Left + 44f,
                    stepY + 14f,
                    fonts.MonoSmall,
                    failed ? T3Palette.StatusError : T3Palette.TextSecondary);

                stepY += 36f;
            }
        }

        var headerHit = new SKRect(rowRect.Left, rowRect.Top, rowRect.Right, rowRect.Top + 60f);
        SKRect visible = SKRect.Intersect(headerHit, clipViewport);
        if (!visible.IsEmpty && !string.IsNullOrEmpty(row.TargetId))
        {
            hitZones.RegisterRect($"entry-{row.TargetId}", HitActionKind.ToggleEntryExpand, visible, row.TargetId);
        }
    }
}
