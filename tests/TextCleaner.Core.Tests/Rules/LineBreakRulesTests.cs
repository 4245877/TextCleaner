using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет распознавание, подсчёт и смешение переносов строк CRLF, LF, CR, NEL, LS, PS.
/// </summary>
public sealed class LineBreakRulesTests
{
    [Theory]
    [InlineData("a\r\nb\r\nc")]
    [InlineData("a\nb\nc\n")]
    [InlineData("a\rb\rc")]
    public void SingleLineBreakStyle_IsNotReported(string text)
    {
        Assert.Empty(TestAnalysis.Analyze(text).Issues);
    }

    [Fact]
    public void MixedLineBreaks_AreReportedOnceAtFirstMinorityBreak()
    {
        var result = TestAnalysis.Analyze("one\r\ntwo\r\nthree\nfour\r\nfive\rsix");

        var issue = Assert.Single(result.Issues);
        Assert.Equal("line-break.mixed", issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(new TextSpan(15, 1), issue.Span);
        Assert.Equal(new TextPosition(3, 6), issue.Position);
        Assert.Contains("CRLF — 3, LF — 1, CR — 1", issue.Description, StringComparison.Ordinal);
        Assert.Equal("[LF]", issue.DisplayText);
    }

    [Fact]
    public void MixedLineBreaks_WithEqualCountsPreferCrLf()
    {
        var issue = TestAnalysis.Analyze("a\nb\r\nc").SingleOf("line-break.mixed");

        Assert.Equal(new TextSpan(1, 1), issue.Span);
    }

    [Theory]
    [InlineData('\u0085', "line-break.next-line", "[NEL]")]
    [InlineData('\u2028', "line-break.line-separator", "[U+2028]")]
    [InlineData('\u2029', "line-break.paragraph-separator", "[U+2029]")]
    public void UnicodeLineBreaks_AreWarnings(char lineBreak, string ruleId, string display)
    {
        var result = TestAnalysis.Analyze("first" + lineBreak + "second");

        var issue = Assert.Single(result.Issues);
        Assert.Equal(ruleId, issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(IssueCategory.LineBreaks, issue.Category);
        Assert.Equal(display, issue.DisplayText);
        Assert.Equal(new TextPosition(1, 6), issue.Position);
        Assert.Equal(1, result.Statistics.LineCount);
    }

    [Fact]
    public void LineBreakCounts_IncludeAllKinds()
    {
        var statistics = TestAnalysis.Analyze("a\r\nb\nc\rd\u0085e\u2028f\u2029g\r\n").Statistics;

        Assert.Equal(new LineBreakCounts(2, 1, 1, 1, 1, 1), statistics.LineBreaks);
        Assert.Equal(7, statistics.LineBreaks.Total);
        Assert.Equal(6, statistics.LineBreaks.KindCount);
        Assert.Equal(5, statistics.LineCount);
    }

    [Fact]
    public void CrLf_IsOneLineBreak()
    {
        var statistics = TestAnalysis.Analyze("\r\n\r\n").Statistics;

        Assert.Equal(2, statistics.LineBreaks.CarriageReturnLineFeed);
        Assert.Equal(0, statistics.LineBreaks.LineFeed);
        Assert.Equal(0, statistics.LineBreaks.CarriageReturn);
        Assert.Equal(3, statistics.LineCount);
    }
}
