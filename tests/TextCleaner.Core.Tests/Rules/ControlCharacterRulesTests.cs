using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет обнаружение управляющих символов C0 и C1.
/// </summary>
public sealed class ControlCharacterRulesTests
{
    [Fact]
    public void Null_IsCritical()
    {
        var result = TestAnalysis.Analyze("abc\0def");

        var issue = Assert.Single(result.Issues);
        Assert.Equal("control.null", issue.RuleId);
        Assert.Equal(IssueSeverity.Critical, issue.Severity);
        Assert.Equal(IssueCategory.ControlCharacters, issue.Category);
        Assert.Equal(new TextSpan(3, 1), issue.Span);
        Assert.Equal("[NUL]", issue.DisplayText);
        Assert.Equal("NULL", issue.CharacterName);
    }

    [Theory]
    [InlineData('\u000B', "control.vertical-tab", "[VT]")]
    [InlineData('\u000C', "control.form-feed", "[FF]")]
    [InlineData('\u007F', "control.delete", "[DEL]")]
    [InlineData('\u0001', "control.c0", "[SOH]")]
    [InlineData('\u001B', "control.c0", "[ESC]")]
    [InlineData('\u0080', "control.c1", "[PAD]")]
    [InlineData('\u009B', "control.c1", "[CSI]")]
    public void ControlCharacters_AreWarnings(char control, string ruleId, string display)
    {
        var result = TestAnalysis.Analyze("a" + control + "b");

        var issue = Assert.Single(result.Issues);
        Assert.Equal(ruleId, issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(display, issue.DisplayText);
    }

    [Fact]
    public void AllControlCharactersExceptTabAndLineBreaks_AreReportedOnce()
    {
        for (var codePoint = 0; codePoint <= 0x9F; codePoint++)
        {
            if (codePoint is >= 0x20 and < 0x7F)
            {
                continue;
            }

            var result = TestAnalysis.Analyze("a" + (char)codePoint + "b");

            if (codePoint is '\t' or '\n' or '\r')
            {
                Assert.Empty(result.Issues);
            }
            else
            {
                var issue = Assert.Single(result.Issues);
                Assert.Equal(new TextSpan(1, 1), issue.Span);
                Assert.Equal(codePoint == 0x85 ? IssueCategory.LineBreaks : IssueCategory.ControlCharacters, issue.Category);
            }
        }
    }

    [Fact]
    public void RepeatedControlCharacters_AreGrouped()
    {
        var result = TestAnalysis.Analyze("a\u0007\u0007\u0007b\u0007");

        Assert.Equal(2, result.Issues.Count);
        Assert.Equal((new TextSpan(1, 3), 3, "U+0007×3"), (result.Issues[0].Span, result.Issues[0].RepeatCount, result.Issues[0].CodePointNotation));
        Assert.Equal((new TextSpan(5, 1), 1), (result.Issues[1].Span, result.Issues[1].RepeatCount));
    }

    [Fact]
    public void TabsAndLineBreaks_AreNotControlIssues()
    {
        var result = TestAnalysis.Analyze("a\tb\r\nc\td\r\n");

        Assert.Empty(result.Issues);
    }
}
