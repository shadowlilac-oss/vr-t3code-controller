using SkiaSharp;

namespace VrT3Code.Rendering.Layout;

public static class TextWrapHelper
{
    public static string Ellipsize(string text, SKFont font, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 0f)
        {
            return string.Empty;
        }

        if (font.MeasureText(text) <= maxWidth)
        {
            return text;
        }

        const string ellipsis = "...";
        float ellipsisW = font.MeasureText(ellipsis);
        float avail = maxWidth - ellipsisW;
        if (avail <= 0f)
        {
            return ellipsis;
        }

        int low = 0;
        int high = text.Length;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (font.MeasureText(text.AsSpan(0, mid)) <= avail)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return text[..low].TrimEnd() + ellipsis;
    }

    public static List<string> WrapLines(string text, SKFont font, float maxWidth, int maxLines = int.MaxValue)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text) || maxWidth <= 8f)
        {
            return result;
        }

        string[] paragraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        foreach (string para in paragraphs)
        {
            if (result.Count >= maxLines)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(para))
            {
                result.Add(string.Empty);
                continue;
            }

            string[] words = para.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string current = string.Empty;

            foreach (string word in words)
            {
                string candidate = string.IsNullOrEmpty(current) ? word : $"{current} {word}";
                if (font.MeasureText(candidate) <= maxWidth)
                {
                    current = candidate;
                    continue;
                }

                if (!string.IsNullOrEmpty(current))
                {
                    result.Add(current);
                    if (result.Count >= maxLines)
                    {
                        result[^1] = Ellipsize(result[^1] + " " + word, font, maxWidth);
                        return result;
                    }
                }

                if (font.MeasureText(word) <= maxWidth)
                {
                    current = word;
                }
                else
                {
                    current = Ellipsize(word, font, maxWidth);
                }
            }

            if (!string.IsNullOrEmpty(current))
            {
                result.Add(current);
            }
        }

        if (result.Count > maxLines)
        {
            result.RemoveRange(maxLines, result.Count - maxLines);
        }

        return result;
    }
}
