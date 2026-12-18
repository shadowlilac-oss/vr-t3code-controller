using System.Text;
using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.State;

/// <summary>
/// Mirrors T3 Code's default "paragraph" response streaming mode (assistantStreaming.ts):
/// delivers complete paragraphs, list items, headings, and fenced code blocks at >= 400ms cadence
/// with an 800ms idle flush, enabling smooth 600ms ease-out chunk fade-in without letter-by-letter jitter.
/// </summary>
public sealed class ParagraphChunkSplitter
{
    public const int DefaultMinIntervalMs = 400;
    public const int DefaultIdleFlushMs = 800;
    public const int FadeInDurationMs = 600;

    private readonly int _minIntervalMs;
    private readonly int _idleFlushMs;
    private readonly List<AssistantTextChunk> _revealedChunks = new();
    private string _rawBuffer = string.Empty;
    private int _consumedLength;
    private long _lastAppendMs;
    private long _lastRevealMs;
    private int _chunkCounter;

    public ParagraphChunkSplitter(
        int minIntervalMs = DefaultMinIntervalMs,
        int idleFlushMs = DefaultIdleFlushMs)
    {
        _minIntervalMs = Math.Max(0, minIntervalMs);
        _idleFlushMs = Math.Max(_minIntervalMs, idleFlushMs);
    }

    public IReadOnlyList<AssistantTextChunk> RevealedChunks => _revealedChunks;

    public bool HasPendingText => _consumedLength < _rawBuffer.Length;

    public void AppendDelta(string delta, long nowMs)
    {
        if (string.IsNullOrEmpty(delta))
        {
            return;
        }

        _rawBuffer += delta;
        _lastAppendMs = nowMs;
        TryRevealCompletedBlocks(nowMs, forceFlush: false);
    }

    public void SetFullText(string fullText, long nowMs, bool isCompleted)
    {
        if (string.Equals(fullText, _rawBuffer, StringComparison.Ordinal))
        {
            if (isCompleted)
            {
                FlushAll(nowMs);
            }
            else
            {
                Tick(nowMs);
            }

            return;
        }

        if (!fullText.StartsWith(_rawBuffer, StringComparison.Ordinal))
        {
            _revealedChunks.Clear();
            _consumedLength = 0;
            _chunkCounter = 0;
        }

        _rawBuffer = fullText;
        _lastAppendMs = nowMs;
        TryRevealCompletedBlocks(nowMs, forceFlush: isCompleted);
    }

    public void Tick(long nowMs)
    {
        if (!HasPendingText)
        {
            return;
        }

        bool idleElapsed = _lastAppendMs > 0 && (nowMs - _lastAppendMs) >= _idleFlushMs;
        TryRevealCompletedBlocks(nowMs, forceFlush: idleElapsed);
    }

    public void FlushAll(long nowMs)
    {
        TryRevealCompletedBlocks(nowMs, forceFlush: true);
    }

    public static IReadOnlyList<AssistantTextChunk> SplitImmediate(string markdown, long revealMs)
    {
        var splitter = new ParagraphChunkSplitter(0, 0);
        splitter.SetFullText(markdown, revealMs, isCompleted: true);
        return splitter.RevealedChunks.ToArray();
    }

    public static float ComputeFadeAlpha(long revealedAtMs, long nowMs)
    {
        if (nowMs <= revealedAtMs)
        {
            return 0f;
        }

        float t = Math.Clamp((nowMs - revealedAtMs) / (float)FadeInDurationMs, 0f, 1f);
        // Cubic ease-out matching CSS 600ms ease-out
        float inv = 1f - t;
        return 1f - (inv * inv * inv);
    }

    private void TryRevealCompletedBlocks(long nowMs, bool forceFlush)
    {
        if (!HasPendingText)
        {
            return;
        }

        if (!forceFlush && _lastRevealMs > 0 && (nowMs - _lastRevealMs) < _minIntervalMs)
        {
            return;
        }

        string remaining = _rawBuffer[_consumedLength..];
        int boundary = forceFlush
            ? remaining.Length
            : FindSafeBlockBoundary(remaining);

        if (boundary <= 0)
        {
            return;
        }

        string slice = remaining[..boundary];
        _consumedLength += boundary;

        foreach (string block in SplitIntoDisplayBlocks(slice))
        {
            if (string.IsNullOrWhiteSpace(block))
            {
                continue;
            }

            _chunkCounter++;
            _revealedChunks.Add(new AssistantTextChunk(
                $"chunk-{_chunkCounter}",
                block.TrimEnd(),
                nowMs));
        }

        _lastRevealMs = nowMs;
    }

    private static int FindSafeBlockBoundary(string text)
    {
        bool insideFence = false;
        int lineStart = 0;
        int bestBoundary = -1;

        while (lineStart < text.Length)
        {
            int newlineIdx = text.IndexOf('\n', lineStart);
            if (newlineIdx < 0)
            {
                break;
            }

            string line = text[lineStart..newlineIdx].TrimEnd('\r');
            string trimmed = line.TrimStart();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                insideFence = !insideFence;
                if (!insideFence)
                {
                    bestBoundary = newlineIdx + 1;
                }
            }
            else if (!insideFence)
            {
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    bestBoundary = newlineIdx + 1;
                }
                else if (IsListOrHeadingStart(trimmed) && lineStart > 0)
                {
                    bestBoundary = lineStart;
                }
            }

            lineStart = newlineIdx + 1;
        }

        return bestBoundary;
    }

    private static List<string> SplitIntoDisplayBlocks(string text)
    {
        var blocks = new List<string>();
        var current = new StringBuilder();
        bool insideFence = false;
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        foreach (string line in lines)
        {
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                if (!insideFence && current.Length > 0)
                {
                    FlushBuilder(current, blocks);
                }

                current.AppendLine(line);
                insideFence = !insideFence;
                if (!insideFence)
                {
                    FlushBuilder(current, blocks);
                }

                continue;
            }

            if (insideFence)
            {
                current.AppendLine(line);
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                FlushBuilder(current, blocks);
                continue;
            }

            if (IsListOrHeadingStart(trimmed) && current.Length > 0)
            {
                FlushBuilder(current, blocks);
            }

            current.AppendLine(line);
        }

        FlushBuilder(current, blocks);
        return blocks;
    }

    private static bool IsListOrHeadingStart(string trimmedLine)
    {
        if (trimmedLine.StartsWith("# ", StringComparison.Ordinal) ||
            trimmedLine.StartsWith("## ", StringComparison.Ordinal) ||
            trimmedLine.StartsWith("### ", StringComparison.Ordinal) ||
            trimmedLine.StartsWith("- ", StringComparison.Ordinal) ||
            trimmedLine.StartsWith("* ", StringComparison.Ordinal))
        {
            return true;
        }

        int i = 0;
        while (i < trimmedLine.Length && char.IsDigit(trimmedLine[i]))
        {
            i++;
        }

        return i > 0 && i + 1 < trimmedLine.Length && trimmedLine[i] == '.' && trimmedLine[i + 1] == ' ';
    }

    private static void FlushBuilder(StringBuilder builder, List<string> target)
    {
        if (builder.Length == 0)
        {
            return;
        }

        string text = builder.ToString().Trim();
        builder.Clear();
        if (!string.IsNullOrEmpty(text))
        {
            target.Add(text);
        }
    }
}
