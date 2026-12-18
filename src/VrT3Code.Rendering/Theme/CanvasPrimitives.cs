using SkiaSharp;

namespace VrT3Code.Rendering.Theme;

/// <summary>
/// Shared SkiaSharp 3 drawing primitives (rounded panels, pills, project monogram badges, aligned text).
/// </summary>
public static class CanvasPrimitives
{
    public static void DrawRoundedSurface(
        SKCanvas canvas,
        SKRect rect,
        float radius,
        SKColor fillColor,
        SKColor? strokeColor = null,
        float strokeWidth = 1.5f)
    {
        using var fill = new SKPaint
        {
            Color = fillColor,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawRoundRect(rect, radius, radius, fill);

        if (strokeColor.HasValue)
        {
            using var stroke = new SKPaint
            {
                Color = strokeColor.Value,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = strokeWidth,
            };
            canvas.DrawRoundRect(rect, radius, radius, stroke);
        }
    }

    public static void DrawProjectMonogram(
        SKCanvas canvas,
        SKRect rect,
        string monogram,
        string accentHex,
        T3Fonts fonts)
    {
        SKColor accent = T3Palette.ParseHexOrDefault(accentHex, T3Palette.StatusInput);
        SKColor tintedBg = T3Palette.WithAlpha(accent, 42);
        DrawRoundedSurface(canvas, rect, 8f, tintedBg, T3Palette.WithAlpha(accent, 110), 1.2f);
        DrawCenteredText(canvas, monogram, rect.MidX, rect.MidY, fonts.Badge, accent);
    }

    public static void DrawTextLeft(
        SKCanvas canvas,
        string text,
        float x,
        float baselineY,
        SKFont font,
        SKColor color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawText(text, x, baselineY, SKTextAlign.Left, font, paint);
    }

    public static void DrawTextRight(
        SKCanvas canvas,
        string text,
        float rightX,
        float baselineY,
        SKFont font,
        SKColor color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawText(text, rightX, baselineY, SKTextAlign.Right, font, paint);
    }

    public static void DrawCenteredText(
        SKCanvas canvas,
        string text,
        float centerX,
        float centerY,
        SKFont font,
        SKColor color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        SKFontMetrics metrics = font.Metrics;
        float baselineY = centerY - ((metrics.Ascent + metrics.Descent) * 0.5f);

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawText(text, centerX, baselineY, SKTextAlign.Center, font, paint);
    }

    public static void DrawVerticallyCenteredLeftText(
        SKCanvas canvas,
        string text,
        float x,
        float centerY,
        SKFont font,
        SKColor color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        SKFontMetrics metrics = font.Metrics;
        float baselineY = centerY - ((metrics.Ascent + metrics.Descent) * 0.5f);
        DrawTextLeft(canvas, text, x, baselineY, font, color);
    }
}
