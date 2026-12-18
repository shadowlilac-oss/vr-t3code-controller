using SkiaSharp;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Timeline;

public static class TurnHeaderRenderer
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
        if (isHovered)
        {
            CanvasPrimitives.DrawRoundedSurface(canvas, rowRect, 10f, T3Palette.CardHoverBackground);
        }

        float midY = rowRect.MidY;
        SKColor textColor = row.IsRunning ? T3Palette.TextPrimary : T3Palette.TextSecondary;
        string label = row.Label ?? "Working";
        CanvasPrimitives.DrawVerticallyCenteredLeftText(canvas, label, rowRect.Left + 8f, midY, fonts.BodyMedium, textColor);

        float textW = fonts.BodyMedium.MeasureText(label);
        VectorIcons.DrawChevron(canvas, rowRect.Left + 24f + textW, midY, 5.5f, row.IsExpanded, T3Palette.TextMuted);

        using var divider = new SKPaint
        {
            Color = T3Palette.WithAlpha(T3Palette.BorderSubtle, 140),
            StrokeWidth = 1f,
        };
        canvas.DrawLine(rowRect.Left + 8f, rowRect.Bottom - 1f, rowRect.Right - 8f, rowRect.Bottom - 1f, divider);

        SKRect visible = SKRect.Intersect(rowRect, clipViewport);
        if (!visible.IsEmpty && !string.IsNullOrEmpty(row.TargetId))
        {
            hitZones.RegisterRect($"turn-{row.TargetId}", HitActionKind.ToggleTurnFold, visible, row.TargetId);
        }
    }
}
