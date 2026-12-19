using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Tests.Analysis;

/// <summary>
/// Проверяет разбиение на строки и перевод смещений в строку и столбец (как в AvalonEdit).
/// </summary>
public sealed class LineIndexTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData("a", 1)]
    [InlineData("a\n", 2)]
    [InlineData("a\r\nb", 2)]
    [InlineData("a\rb\nc\r\nd", 4)]
    [InlineData("\r\n\r\n", 3)]
    [InlineData("\n\r", 3)]
    [InlineData("a\u0085b\u2028c\u2029d", 1)]
    public void LineCount_CountsCrLfAndCrLfPairsOnly(string text, int expected)
    {
        Assert.Equal(expected, Build(text).LineCount);
    }

    [Fact]
    public void Breaks_AreClassifiedByKind()
    {
        var index = Build("a\r\nb\nc\rd");

        Assert.Equal(1, index.CarriageReturnLineFeedCount);
        Assert.Equal(1, index.LineFeedCount);
        Assert.Equal(1, index.CarriageReturnCount);
        Assert.Equal((new TextSpan(1, 2), LineBreakKind.CarriageReturnLineFeed), index.GetBreak(0));
        Assert.Equal((new TextSpan(4, 1), LineBreakKind.LineFeed), index.GetBreak(1));
        Assert.Equal((new TextSpan(6, 1), LineBreakKind.CarriageReturn), index.GetBreak(2));
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(2, 1, 3)]
    [InlineData(3, 1, 4)]
    [InlineData(4, 1, 5)]
    [InlineData(5, 1, 6)]
    [InlineData(6, 2, 1)]
    [InlineData(7, 2, 2)]
    [InlineData(8, 2, 3)]
    [InlineData(9, 3, 1)]
    [InlineData(10, 3, 2)]
    [InlineData(11, 4, 1)]
    public void GetPosition_UsesOneBasedLineAndUtf16Column(int offset, int line, int column)
    {
        // «ab😀» занимает 4 кодовые единицы UTF-16, поэтому столбец после эмодзи — 5. CRLF — один перенос:
        // смещение LF внутри CRLF относится к той же строке, что и CR (как в AvalonEdit).
        var index = Build("ab\U0001F600\r\nxy\rz\n");

        Assert.Equal(new TextPosition(line, column), index.GetPosition(offset));
    }

    [Fact]
    public void GetPosition_TreatsNelLsPsAsOrdinaryCharacters()
    {
        var index = Build("a\u2028b\u0085c");

        Assert.Equal(new TextPosition(1, 3), index.GetPosition(2));
        Assert.Equal(new TextPosition(1, 5), index.GetPosition(4));
    }

    [Fact]
    public void GetLineContent_ExcludesLineBreak()
    {
        var index = Build("first\r\nsecond\nthird");

        Assert.Equal(new TextSpan(0, 5), index.GetLineContent(0));
        Assert.Equal(new TextSpan(7, 6), index.GetLineContent(1));
        Assert.Equal(new TextSpan(14, 5), index.GetLineContent(2));
        Assert.Equal(7, index.GetLineStart(1));
    }

    [Fact]
    public void GetPosition_RejectsOffsetsOutsideText()
    {
        var index = Build("abc");

        Assert.Throws<ArgumentOutOfRangeException>(() => index.GetPosition(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => index.GetPosition(4));
        Assert.Equal(new TextPosition(1, 4), index.GetPosition(3));
    }

    private static LineIndex Build(string text) => LineIndex.Build(text, TestContext.Current.CancellationToken);
}
