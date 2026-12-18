using SkiaSharp;

namespace VrT3Code.Rendering.Layout;

public readonly record struct PointerCursorState(
    bool IsVisible,
    float X,
    float Y,
    bool IsPressed)
{
    public static PointerCursorState Hidden { get; } = new(false, 0f, 0f, false);
}

/// <summary>
/// Renders a crisp, high-contrast VR aiming reticle directly onto the wrist overlay surface
/// when the second controller is aiming at a glanced panel. Never shown when not glancing.
/// </summary>
public static class PointerCursorRenderer
{
    public static void Draw(SKCanvas canvas, PointerCursorState cursor)
    {
        if (!cursor.IsVisible)
        {
            return;
        }

        float outerR = cursor.IsPressed ? 11f : 17f;
        float dotR = cursor.IsPressed ? 5.5f : 4.5f;

        // Subtle dark contrast backing so the reticle stays readable over white Approve and crimson Stop buttons
        using var haloPaint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 150),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 5f,
        };
        canvas.DrawCircle(cursor.X, cursor.Y, outerR, haloPaint);

        using var ringPaint = new SKPaint
        {
            Color = cursor.IsPressed ? new SKColor(255, 255, 255, 255) : new SKColor(235, 238, 248, 230),
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = cursor.IsPressed ? 3.2f : 2.4f,
        };
        canvas.DrawCircle(cursor.X, cursor.Y, outerR, ringPaint);

        using var dotOutline = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 180),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawCircle(cursor.X, cursor.Y, dotR + 2f, dotOutline);

        using var dotFill = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawCircle(cursor.X, cursor.Y, dotR, dotFill);
    }
}
