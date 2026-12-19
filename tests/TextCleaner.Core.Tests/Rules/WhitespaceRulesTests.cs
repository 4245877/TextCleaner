using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет нестандартные пробелы и подозрительные последовательности пробельных символов.
/// </summary>
public sealed class WhitespaceRulesTests
{
    [Fact]
    public void SingleNoBreakSpace_IsInformation()
    {
        var result = TestAnalysis.Analyze("15\u00A0км, Іван\u00A0— учень");

        var issues = result.IssuesOf("whitespace.no-break-space");
        Assert.Equal(2, issues.Length);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Information, issue.Severity));
        Assert.Empty(result.Problems());
    }

    [Fact]
    public void RepeatedNoBreakSpaces_AreWarning()
    {
        var issue = TestAnalysis.Analyze("a\u00A0\u00A0\u00A0b").SingleOf("whitespace.no-break-space");

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(3, issue.RepeatCount);
        Assert.Equal("U+00A0×3", issue.CodePointNotation);
    }

    [Theory]
    [InlineData('\u202F', "whitespace.narrow-no-break-space")]
    [InlineData('\u2003', "whitespace.typographic-space")]
    [InlineData('\u2007', "whitespace.typographic-space")]
    [InlineData('\u2009', "whitespace.typographic-space")]
    [InlineData('\u200A', "whitespace.typographic-space")]
    [InlineData('\u205F', "whitespace.typographic-space")]
    public void TypographicSpaces_AreInformation(char space, string ruleId)
    {
        var issue = Assert.Single(TestAnalysis.Analyze("1" + space + "000").Issues);

        Assert.Equal(ruleId, issue.RuleId);
        Assert.Equal(IssueSeverity.Information, issue.Severity);
        Assert.Equal(IssueCategory.Whitespace, issue.Category);
        Assert.StartsWith("[", issue.DisplayText, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySpaceSeparatorExceptSpace_IsReportedOnce()
    {
        for (var codePoint = 0; codePoint <= 0xFFFF; codePoint++)
        {
            if (char.GetUnicodeCategory((char)codePoint) != System.Globalization.UnicodeCategory.SpaceSeparator || codePoint == ' ')
            {
                continue;
            }

            var issue = Assert.Single(TestAnalysis.Analyze("a" + (char)codePoint + "b").Issues,
                issue => issue.Category == IssueCategory.Whitespace);
            Assert.Equal(new TextSpan(1, 1), issue.Span);
        }
    }

    [Theory]
    [InlineData('\u2000', '\u2002')]
    [InlineData('\u2001', '\u2003')]
    public void QuadSpaces_AreAlsoReportedAsNotNfc(char quad, char normalized)
    {
        // U+2000 и U+2001 канонически эквивалентны U+2002 и U+2003: это и особый пробел, и фрагмент не в NFC.
        var result = TestAnalysis.Analyze("1" + quad + "000");

        Assert.Equal(IssueSeverity.Information, result.SingleOf("whitespace.typographic-space").Severity);
        var nfc = result.SingleOf("normalization.not-nfc");
        Assert.Equal(new TextSpan(1, 1), nfc.Span);
        Assert.Contains(((int)normalized).ToString("X4", System.Globalization.CultureInfo.InvariantCulture), nfc.Details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\u65E5\u672C\u3000\u8A9E", IssueSeverity.Information)]
    [InlineData("\u3002\u3000\u3042", IssueSeverity.Information)]
    [InlineData("word\u3000word", IssueSeverity.Warning)]
    public void IdeographicSpace_DependsOnScript(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("whitespace.ideographic-space").Severity);
    }

    [Theory]
    [InlineData("\u1681\u1680\u1682", IssueSeverity.Information)]
    [InlineData("a\u1680b", IssueSeverity.Warning)]
    public void OghamSpace_DependsOnScript(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("whitespace.other-space").Severity);
    }

    [Fact]
    public void RepeatedSpaces_AreWarning()
    {
        var result = TestAnalysis.Analyze("Hello   world");

        var issue = Assert.Single(result.Issues);
        Assert.Equal("whitespace.repeated-spaces", issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(new TextSpan(5, 3), issue.Span);
        Assert.Equal(3, issue.RepeatCount);
        Assert.Equal("\u2423", issue.DisplayText);
    }

    [Fact]
    public void RepeatedSpacesInCode_AreInformation()
    {
        var result = TestAnalysis.Analyze("Code: `a  =  b` and\n```\nx   = 1\n```\n");

        var issues = result.IssuesOf("whitespace.repeated-spaces");
        Assert.Equal(3, issues.Length);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Information, issue.Severity));
        Assert.All(issues, issue => Assert.True(issue.IsInProtectedSpan));
    }

    [Fact]
    public void TrailingWhitespace_IsInformation()
    {
        var result = TestAnalysis.Analyze("line one  \r\nline two\t\nline three ");

        var issues = result.IssuesOf("whitespace.trailing");
        Assert.Equal(3, issues.Length);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Information, issue.Severity));
        Assert.Equal(new TextSpan(8, 2), issues[0].Span);
        Assert.Equal(new TextPosition(2, 9), issues[1].Position);
        Assert.Single(result.Issues, issue => issue.Span.Start == 8);
    }

    [Fact]
    public void Indentation_IsNotReported()
    {
        var result = TestAnalysis.Analyze("    indented\n\tтабуляция\n  \tmixed indentation\n");

        Assert.Empty(result.Issues);
    }

    [Fact]
    public void TabsBetweenWords_AreNotReported()
    {
        Assert.Empty(TestAnalysis.Analyze("name\tvalue\tunit\nвысота\t15\tм").Issues);
    }

    [Theory]
    [InlineData("a \u00A0b")]
    [InlineData("a\u00A0 b")]
    [InlineData("a \tb")]
    [InlineData("a\u2009 \u2009b")]
    public void MixedWhitespaceSequence_IsOneWarning(string text)
    {
        var result = TestAnalysis.Analyze(text);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("whitespace.mixed-sequence", issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(TextSpan.FromBounds(1, text.Length - 1), issue.Span);
        Assert.Null(issue.CharacterName);
    }

    [Fact]
    public void SingleSpacesBetweenWords_AreNotReported()
    {
        Assert.Empty(TestAnalysis.Analyze("Звичайний текст з одинарними пробілами.").Issues);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("   ")]
    [InlineData("\t \t")]
    public void WhitespaceOnlyText_IsTrailingWhitespace(string text)
    {
        var issue = Assert.Single(TestAnalysis.Analyze(text).Issues);

        Assert.Equal("whitespace.trailing", issue.RuleId);
        Assert.Equal(new TextSpan(0, text.Length), issue.Span);
    }
}
