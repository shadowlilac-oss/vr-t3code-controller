using VrT3Code.Rendering.Layout;
using Xunit;

namespace VrT3Code.Rendering.Tests;

public sealed class InlineMarkdownParserTests
{
    [Fact]
    public void ParsesPlainBoldAndInlineCodeSpansAccurately()
    {
        IReadOnlyList<InlineTextSpan> spans = InlineMarkdownParser.Parse("Patched **expiry** in `token_store.ts` cleanly.");

        Assert.Equal(5, spans.Count);
        Assert.Equal(new InlineTextSpan(InlineSpanKind.Plain, "Patched "), spans[0]);
        Assert.Equal(new InlineTextSpan(InlineSpanKind.Bold, "expiry"), spans[1]);
        Assert.Equal(new InlineTextSpan(InlineSpanKind.Plain, " in "), spans[2]);
        Assert.Equal(new InlineTextSpan(InlineSpanKind.InlineCode, "token_store.ts"), spans[3]);
        Assert.Equal(new InlineTextSpan(InlineSpanKind.Plain, " cleanly."), spans[4]);
    }
}
