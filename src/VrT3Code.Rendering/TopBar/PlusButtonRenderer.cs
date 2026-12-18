using SkiaSharp;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.TopBar;

public static class PlusButtonRenderer
{
    public static void Draw(
        SKCanvas canvas,
        bool isActive,
        bool isHovered,
        HitZoneRegistry hitZones)
    {
        float cx = PanelMetrics.PlusCenterX;
        float cy = PanelMetrics.PlusCenterY;
        float r = PanelMetrics.PlusRadius;

        SKColor fill = isActive
            ? T3Palette.CardSelectedBackground
            : isHovered
                ? T3Palette.CardHoverBackground
                : T3Palette.CardBackground;
        SKColor border = isActive
            ? T3Palette.BorderSelected
            : isHovered
                ? T3Palette.BorderStrong
                : T3Palette.BorderSubtle;

        using var fillPaint = new SKPaint { Color = fill, IsAntialias = true, Style = SKPaintStyle.Fill };
        canvas.DrawCircle(cx, cy, r, fillPaint);

        using var strokePaint = new SKPaint
        {
            Color = border,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = isActive ? 2.2f : 1.6f,
        };
        canvas.DrawCircle(cx, cy, r, strokePaint);

        if (isActive)
        {
            VectorIcons.DrawCloseX(canvas, cx, cy, 16f, T3Palette.TextPrimary, 3.6f);
        }
        else
        {
            VectorIcons.DrawPlus(canvas, cx, cy, 20f, T3Palette.TextPrimary, 3.8f);
        }

        hitZones.RegisterCircle("top-plus", HitActionKind.ToggleNewThread, cx, cy, r);
    }
}
