using SkiaSharp;
using VrT3Code.Domain.Models;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Timeline;

public static class TaskListRowRenderer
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
        SKColor bg = isHovered ? T3Palette.CardHoverBackground : T3Palette.CardBackground;
        CanvasPrimitives.DrawRoundedSurface(canvas, rowRect, 12f, bg, T3Palette.BorderSubtle, 1.2f);

        float headerMidY = rowRect.Top + 30f;
        VectorIcons.DrawChecklist(canvas, rowRect.Left + 26f, headerMidY, 10f, T3Palette.TextSecondary);

        string headerText = TextWrapHelper.Ellipsize(row.Label ?? "Tasks", fonts.BodyMedium, rowRect.Width - 104f);
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, headerText, rowRect.Left + 48f, headerMidY, fonts.BodyMedium, T3Palette.TextPrimary);
        VectorIcons.DrawChevron(canvas, rowRect.Right - 26f, headerMidY, 6.5f, row.IsExpanded, T3Palette.TextMuted);

        if (row.IsExpanded && row.Tasks is { Count: > 0 })
        {
            float taskY = rowRect.Top + 62f;
            foreach (TaskChecklistItem task in row.Tasks)
            {
                float cy = taskY + 13f;
                if (task.IsCompleted)
                {
                    VectorIcons.DrawCheckCircle(canvas, rowRect.Left + 26f, cy, 7.5f, T3Palette.StatusDone);
                }
                else
                {
                    using var stroke = new SKPaint
                    {
                        Color = task.IsInProgress ? T3Palette.StatusWorking : T3Palette.TextMuted,
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 2f,
                    };
                    canvas.DrawCircle(rowRect.Left + 26f, cy, 7f, stroke);
                }

                SKColor titleColor = task.IsCompleted
                    ? T3Palette.TextMuted
                    : task.IsInProgress
                        ? T3Palette.TextPrimary
                        : T3Palette.TextSecondary;
                string title = TextWrapHelper.Ellipsize(task.Title, fonts.Small, rowRect.Width - 68f);
                CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, title, rowRect.Left + 46f, cy, fonts.Small, titleColor);
                taskY += 34f;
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
