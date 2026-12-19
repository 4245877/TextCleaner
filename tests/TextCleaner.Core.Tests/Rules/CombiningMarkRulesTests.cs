using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет последовательности комбинируемых знаков.
/// </summary>
public sealed class CombiningMarkRulesTests
{
    [Theory]
    [InlineData("\u0301abc", 0)]
    [InlineData("abc \u0301", 4)]
    [InlineData("abc\n\u0308def", 4)]
    [InlineData("a\t\u0301", 2)]
    [InlineData("\u200B\u0301", 1)]
    public void MarkWithoutBase_IsWarning(string text, int offset)
    {
        var issue = TestAnalysis.Analyze(text).SingleOf("combining.orphan-mark");

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(offset, issue.Span.Start);
        Assert.StartsWith("\u25CC", issue.DisplayText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("е\u0301")]
    [InlineData("\u00A0\u0301")]
    [InlineData("\u25CC\u0301")]
    [InlineData("\u0627\u064E\u0644\u0652")]
    [InlineData("\u0928\u092E\u0938\u094D\u0924\u0947")]
    [InlineData("\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35")]
    [InlineData("vie\u0323\u0302t")]
    [InlineData("\u05E9\u05C1\u05B8\u05DC\u05D5\u05B9\u05DD")]
    [InlineData("1\uFE0F\u20E3")]
    [InlineData("a\u200D\u0301")]
    public void MarksWithBase_AreNotReported(string text)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.Empty(result.IssuesOf("combining.orphan-mark"));
        Assert.Empty(result.IssuesOf("combining.excessive-marks"));
        Assert.Empty(result.IssuesOf("combining.repeated-mark"));
    }

    [Fact]
    public void MoreThanFourNonspacingMarks_AreWarning()
    {
        var text = "Z\u0300\u0301\u0302\u0303\u0304\u0305\u0306algo";

        var issue = TestAnalysis.Analyze(text).SingleOf("combining.excessive-marks");

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(new TextSpan(1, 7), issue.Span);
        Assert.Contains("7", issue.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void FourNonspacingMarks_AreAllowed()
    {
        Assert.Empty(TestAnalysis.Analyze("a\u0300\u0301\u0302\u0303").IssuesOf("combining.excessive-marks"));
    }

    [Fact]
    public void RepeatedNonspacingMark_IsWarning()
    {
        var issue = TestAnalysis.Analyze("\u0435\u0301\u0301").SingleOf("combining.repeated-mark");

        Assert.Equal(new TextSpan(1, 2), issue.Span);
        Assert.Equal(2, issue.RepeatCount);
        Assert.Equal("U+0301×2", issue.CodePointNotation);
    }

    [Fact]
    public void ExcessiveRun_IsNotAlsoReportedAsRepeated()
    {
        var result = TestAnalysis.Analyze("a\u0301\u0301\u0301\u0301\u0301\u0301");

        Assert.Single(result.IssuesOf("combining.excessive-marks"));
        Assert.Empty(result.IssuesOf("combining.repeated-mark"));
    }
}
