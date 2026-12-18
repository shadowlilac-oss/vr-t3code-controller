using SkiaSharp;
using VrT3Code.Rendering.Theme;

namespace VrT3Code.Rendering.Layout;

public sealed record RichTextRun(
    InlineSpanKind Kind,
    string Text,
    float X,
    float Width);

public sealed record RichTextLine(IReadOnlyList<RichTextRun> Runs);

public sealed record RichTextBlockLayout(
    IReadOnlyList<RichTextLine> Lines,
    float LineHeight,
    float TotalHeight);

/// <summary>
/// Measures and draws multi-line inline-styled markdown (plain, bold, and pill-backed inline code).
/// </summary>
public static class RichTextLayout
{
    public static RichTextBlockLayout Measure(string text, T3Fonts fonts, float maxWidth, float lineHeight = 31f)
    {
        var lines = new List<RichTextLine>();
        var currentRuns = new List<RichTextRun>();
        float cursorX = 0f;

        IReadOnlyList<InlineTextSpan> spans = InlineMarkdownParser.Parse(text);
        foreach (InlineTextSpan span in spans)
        {
            SKFont font = ResolveFont(span.Kind, fonts);
            float pad = span.Kind == InlineSpanKind.InlineCode ? 10f : 0f;

            if (span.Kind == InlineSpanKind.InlineCode)
            {
                float runW = font.MeasureText(span.Text) + pad;
                if (cursorX > 0f && cursorX + runW > maxWidth)
                {
                    lines.Add(new RichTextLine(currentRuns.ToArray()));
                    currentRuns.Clear();
                    cursorX = 0f;
                }

                currentRuns.Add(new RichTextRun(span.Kind, span.Text, cursorX, runW));
                cursorX += runW;
                continue;
            }

            string[] tokens = SplitKeepingSpaces(span.Text);
            foreach (string token in tokens)
            {
                if (token == "\n")
                {
                    lines.Add(new RichTextLine(currentRuns.ToArray()));
                    currentRuns.Clear();
                    cursorX = 0f;
                    continue;
                }

                float tokenW = font.MeasureText(token);
                if (cursorX > 0f && cursorX + tokenW > maxWidth && !string.IsNullOrWhiteSpace(token))
                {
                    lines.Add(new RichTextLine(currentRuns.ToArray()));
                    currentRuns.Clear();
                    cursorX = 0f;
                }

                if (cursorX == 0f && string.IsNullOrWhiteSpace(token))
                {
                    continue;
                }

                currentRuns.Add(new RichTextRun(span.Kind, token, cursorX, tokenW));
                cursorX += tokenW;
            }
        }

        if (currentRuns.Count > 0 || lines.Count == 0)
        {
            lines.Add(new RichTextLine(currentRuns.ToArray()));
        }

        return new RichTextBlockLayout(lines, lineHeight, lines.Count * lineHeight);
    }

    public static void Draw(
        SKCanvas canvas,
        RichTextBlockLayout layout,
        float originX,
        float originY,
        T3Fonts fonts,
        SKColor baseColor,
        byte alpha = 255)
    {
        SKColor textColor = T3Palette.WithAlpha(baseColor, alpha);
        SKColor codeTextColor = T3Palette.WithAlpha(T3Palette.TextCode, alpha);
        SKColor codeBgColor = T3Palette.WithAlpha(T3Palette.InlineCodeBackground, alpha);
        SKColor codeBorderColor = T3Palette.WithAlpha(T3Palette.BorderSubtle, alpha);

        using var textPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        float y = originY;

        foreach (RichTextLine line in layout.Lines)
        {
            float baselineY = y + (layout.LineHeight * 0.74f);
            foreach (RichTextRun run in line.Runs)
            {
                float x = originX + run.X;
                SKFont font = ResolveFont(run.Kind, fonts);
                if (run.Kind == InlineSpanKind.InlineCode)
                {
                    var pill = new SKRect(x, y + 3f, x + run.Width, y + layout.LineHeight - 3f);
                    CanvasPrimitives.DrawRoundedSurface(canvas, pill, 6f, codeBgColor, codeBorderColor, 1f);
                    textPaint.Color = codeTextColor;
                    canvas.DrawText(run.Text, x + 5f, baselineY - 1f, SKTextAlign.Left, font, textPaint);
                }
                else
                {
                    textPaint.Color = textColor;
                    canvas.DrawText(run.Text, x, baselineY, SKTextAlign.Left, font, textPaint);
                }
            }

            y += layout.LineHeight;
        }
    }

    private static SKFont ResolveFont(InlineSpanKind kind, T3Fonts fonts) => kind switch
    {
        InlineSpanKind.Bold => fonts.BodyBold,
        InlineSpanKind.InlineCode => fonts.MonoSmall,
        _ => fonts.Body,
    };

    private static string[] SplitKeepingSpaces(string input)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < input.Length)
        {
            if (input[i] == '\n')
            {
                tokens.Add("\n");
                i++;
                continue;
            }

            if (char.IsWhiteSpace(input[i]))
            {
                int start = i;
                while (i < input.Length && input[i] != '\n' && char.IsWhiteSpace(input[i]))
                {
                    i++;
                }

                tokens.Add(input[start..i]);
            }
            else
            {
                int start = i;
                while (i < input.Length && !char.IsWhiteSpace(input[i]))
                {
                    i++;
                }

                tokens.Add(input[start..i]);
            }
        }

        return tokens.ToArray();
    }
}
