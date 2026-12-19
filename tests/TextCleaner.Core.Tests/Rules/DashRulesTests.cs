using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>Проверяет диагностику редких форм тире и дефисов.</summary>
public sealed class DashRulesTests
{
    [Theory]
    [InlineData("слово \uFE58 слово", "U+FE58", "Обычный знак: U+2014 (\u2014)")]
    [InlineData("по\uFE63перше", "U+FE63", "Обычный знак: U+002D (-)")]
    [InlineData("2020\uFF0D2026", "U+FF0D", "Обычный знак: U+002D (-)")]
    public void PresentationDash_IsWarningWithStandardForm(string text, string notation, string details)
    {
        var issue = Assert.Single(TestAnalysis.Analyze(text).Issues);

        Assert.Equal("typography.presentation-dash", issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(IssueCategory.Typography, issue.Category);
        Assert.Equal(notation, issue.CodePointNotation);
        Assert.Equal(details, issue.Details);
    }

    [Theory]
    [InlineData("\u4E2D\u6587\uFF0D\u65E5\u672C")] // между иероглифами
    [InlineData("\uFF11\uFF0D\uFF12")] // между полноширинными цифрами
    [InlineData("\u30C6\u30B9\u30C8 \uFE63 text")] // достаточно одного восточноазиатского соседа, пробелы пропускаются
    public void PresentationDash_InEastAsianText_IsNotReported(string text)
    {
        Assert.Empty(TestAnalysis.Analyze(text).Issues);
    }

    [Theory]
    [InlineData('\u2010')]
    [InlineData('\u2011')]
    public void SpecialHyphen_IsInformation(char hyphen)
    {
        var issue = Assert.Single(TestAnalysis.Analyze("північно" + hyphen + "східний").Issues);

        Assert.Equal("typography.special-hyphen", issue.RuleId);
        Assert.Equal(IssueSeverity.Information, issue.Severity);
    }

    [Fact]
    public void OrdinaryDashesAndApostrophes_AreNotReported()
    {
        const string Text = "2020\u20132026, \u221215 °C, північно-східний, Технології \u2014 основа; п'ять, п\u2019ять, п\u02BCять";

        Assert.Empty(TestAnalysis.Analyze(Text).Issues);
    }
}
