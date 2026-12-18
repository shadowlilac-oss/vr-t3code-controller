using SkiaSharp;
using VrT3Code.Domain.State;
using VrT3Code.Rendering.Layout;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Timeline;

/// <summary>
/// Renders paragraph/list/code chunks of assistant prose with T3 Code's 600ms ease-out fade-in.
/// </summary>
public static class AssistantBlockRenderer
{
    public static void Draw(
        SKCanvas canvas,
        MeasuredTimelineRow row,
        SKRect rowRect,
        long nowMs,
        T3Fonts fonts)
    {
        float fade = row.RevealedAtMs <= 0
            ? 1f
            : ParagraphChunkSplitter.ComputeFadeAlpha(row.RevealedAtMs, nowMs);
        byte alpha = (byte)Math.Clamp((int)MathF.Round(fade * 255f), 0, 255);

        if (string.Equals(row.Label, "code", StringComparison.Ordinal) && row.PlainLines is not null)
        {
            CanvasPrimitives.DrawRoundedSurface(
                canvas,
                rowRect,
                12f,
                T3Palette.WithAlpha(T3Palette.CodeBlockBackground, alpha),
                T3Palette.WithAlpha(T3Palette.BorderSubtle, alpha),
                1.2f);

            float y = rowRect.Top + 28f;
            SKColor codeColor = T3Palette.WithAlpha(T3Palette.TextCode, alpha);
            foreach (string line in row.PlainLines)
            {
                CanvasPrimitives.DrawTextLeft(canvas, line, rowRect.Left + 18f, y, fonts.MonoSmall, codeColor);
                y += 26f;
            }

            return;
        }

        if (row.RichLayout is not null)
        {
            RichTextLayout.Draw(canvas, row.RichLayout, rowRect.Left + 6f, rowRect.Top + 2f, fonts, T3Palette.TextPrimary, alpha);
        }
    }
}
