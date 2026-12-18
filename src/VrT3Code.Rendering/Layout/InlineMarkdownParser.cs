using System.Text;

namespace VrT3Code.Rendering.Layout;

public enum InlineSpanKind
{
    Plain = 0,
    Bold = 1,
    InlineCode = 2,
}

public readonly record struct InlineTextSpan(InlineSpanKind Kind, string Text);

/// <summary>
/// Parses lightweight inline markdown (**bold** and `inline code`) for crisp assistant prose rendering.
/// </summary>
public static class InlineMarkdownParser
{
    public static IReadOnlyList<InlineTextSpan> Parse(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<InlineTextSpan>();
        }

        var spans = new List<InlineTextSpan>();
        var plain = new StringBuilder();
        int i = 0;

        while (i < text.Length)
        {
            if (text[i] == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    FlushPlain(plain, spans);
                    spans.Add(new InlineTextSpan(InlineSpanKind.InlineCode, text[(i + 1)..end]));
                    i = end + 1;
                    continue;
                }
            }

            if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
            {
                int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    FlushPlain(plain, spans);
                    spans.Add(new InlineTextSpan(InlineSpanKind.Bold, text[(i + 2)..end]));
                    i = end + 2;
                    continue;
                }
            }

            plain.Append(text[i]);
            i++;
        }

        FlushPlain(plain, spans);
        return spans;
    }

    private static void FlushPlain(StringBuilder plain, List<InlineTextSpan> spans)
    {
        if (plain.Length == 0)
        {
            return;
        }

        spans.Add(new InlineTextSpan(InlineSpanKind.Plain, plain.ToString()));
        plain.Clear();
    }
}
