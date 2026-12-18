using VrT3Code.Domain.State;
using Xunit;

namespace VrT3Code.Domain.Tests;

public sealed class ParagraphChunkSplitterTests
{
    [Fact]
    public void DeliversCompleteParagraphsAtCadenceInsteadOfLetterByLetter()
    {
        var splitter = new ParagraphChunkSplitter(minIntervalMs: 400, idleFlushMs: 800);

        splitter.AppendDelta("First paragraph still typing", nowMs: 100);
        Assert.Empty(splitter.RevealedChunks);

        splitter.AppendDelta(" with more words.\n\nSecond", nowMs: 550);
        Assert.Single(splitter.RevealedChunks);
        Assert.Equal("First paragraph still typing with more words.", splitter.RevealedChunks[0].MarkdownText);

        // Within 400ms cadence window, next completed block waits
        splitter.AppendDelta(" paragraph done.\n\nThird", nowMs: 700);
        Assert.Single(splitter.RevealedChunks);

        // After >= 400ms cadence window, second paragraph reveals cleanly
        splitter.AppendDelta(" final text", nowMs: 1000);
        Assert.Equal(2, splitter.RevealedChunks.Count);
        Assert.Equal("Second paragraph done.", splitter.RevealedChunks[1].MarkdownText);

        // Idle flush reveals trailing incomplete text after 800ms
        splitter.Tick(nowMs: 1850);
        Assert.Equal(3, splitter.RevealedChunks.Count);
        Assert.Equal("Third final text", splitter.RevealedChunks[2].MarkdownText);
    }

    [Fact]
    public void DoesNotSplitInsideOpenFencedCodeBlockUntilClosingFence()
    {
        var splitter = new ParagraphChunkSplitter(minIntervalMs: 0, idleFlushMs: 800);

        splitter.AppendDelta("```csharp\nvar x = 1;\n\nvar y = 2;\n", nowMs: 100);
        Assert.Empty(splitter.RevealedChunks);

        splitter.AppendDelta("```\n", nowMs: 200);
        Assert.Single(splitter.RevealedChunks);
        Assert.Contains("var y = 2;", splitter.RevealedChunks[0].MarkdownText);
    }

    [Fact]
    public void FadeAlphaReachesOneAt600Milliseconds()
    {
        Assert.Equal(0f, ParagraphChunkSplitter.ComputeFadeAlpha(1000, 1000));
        float mid = ParagraphChunkSplitter.ComputeFadeAlpha(1000, 1300);
        Assert.InRange(mid, 0.7f, 0.95f);
        Assert.Equal(1f, ParagraphChunkSplitter.ComputeFadeAlpha(1000, 1600));
    }
}
