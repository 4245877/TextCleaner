using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет обработку некорректного UTF-16 и символов, обычно означающих потерю данных.
/// </summary>
public sealed class EncodingRulesTests
{
    [Fact]
    public void UnpairedHighSurrogate_IsCriticalWithExactPosition()
    {
        var result = TestAnalysis.Analyze("ab\uD83D cd");

        var issue = result.SingleOf("encoding.unpaired-high-surrogate");
        Assert.Equal(IssueSeverity.Critical, issue.Severity);
        Assert.Equal(new TextSpan(2, 1), issue.Span);
        Assert.Equal(new TextPosition(1, 3), issue.Position);
        Assert.Equal("U+D83D", issue.CodePointNotation);
        Assert.Equal("[U+D83D]", issue.DisplayText);
        Assert.Equal(1, result.Statistics.InvalidUtf16CodeUnitCount);
    }

    [Fact]
    public void UnpairedLowSurrogate_IsCritical()
    {
        var result = TestAnalysis.Analyze("x\uDE00");

        var issue = result.SingleOf("encoding.unpaired-low-surrogate");
        Assert.Equal(IssueSeverity.Critical, issue.Severity);
        Assert.Equal(new TextSpan(1, 1), issue.Span);
    }

    [Fact]
    public void ReversedSurrogatePair_IsTwoUnpairedSurrogates()
    {
        var result = TestAnalysis.Analyze("\uDE00\uD83D");

        Assert.Single(result.IssuesOf("encoding.unpaired-low-surrogate"));
        Assert.Single(result.IssuesOf("encoding.unpaired-high-surrogate"));
        Assert.Equal(2, result.Statistics.InvalidUtf16CodeUnitCount);
        Assert.Equal(0, result.Statistics.ScalarValueCount);
    }

    [Fact]
    public void ValidSurrogatePair_IsNotReported()
    {
        var result = TestAnalysis.Analyze("\U0001F600 \U00020000 \U0001D11E");

        Assert.Empty(result.Issues);
        Assert.Equal(0, result.Statistics.InvalidUtf16CodeUnitCount);
    }

    [Fact]
    public void RealReplacementCharacter_IsDistinguishedFromInvalidUtf16()
    {
        var result = TestAnalysis.Analyze("caf\uFFFD");

        var issue = Assert.Single(result.Issues);
        Assert.Equal("encoding.replacement-character", issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(0, result.Statistics.InvalidUtf16CodeUnitCount);
        Assert.Contains("не ошибка UTF-16", issue.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidUtf16_IsNotReplacedWithReplacementCharacter()
    {
        const string Text = "a\uD800b";

        var result = TestAnalysis.Analyze(Text);

        Assert.Same(Text, result.Text);
        Assert.Equal(0xD800, result.SingleOf("encoding.unpaired-high-surrogate").CodePoints.Single());
        Assert.Empty(result.IssuesOf("encoding.replacement-character"));
        Assert.DoesNotContain(result.Issues, issue => issue.DisplayText.Contains('\uFFFD', StringComparison.Ordinal));
    }

    [Fact]
    public void TextOfOnlySurrogates_IsAnalyzedWithoutExceptions()
    {
        // Младшие суррогаты перед старшими не образуют пар.
        var text = new string('\uDFFF', 1000) + new string('\uD800', 1000);

        var result = TestAnalysis.Analyze(text);

        Assert.Equal(2000, result.Statistics.InvalidUtf16CodeUnitCount);
        Assert.Equal(2, result.Issues.Count);
        Assert.All(result.Issues, issue => Assert.Equal(1000, issue.RepeatCount));
        Assert.Equal(NormalizationStatus.Undetermined, result.Normalization.Status);
    }

    [Theory]
    [InlineData("\uFFFC", "encoding.object-replacement-character")]
    [InlineData("\uFDD0", "encoding.noncharacter")]
    [InlineData("\uFFFF", "encoding.noncharacter")]
    [InlineData("\U0010FFFE", "encoding.noncharacter")]
    [InlineData("\uE000", "encoding.private-use")]
    [InlineData("\U000F0000", "encoding.private-use")]
    [InlineData("\u0378", "encoding.unassigned")]
    [InlineData("\U000E0080", "invisible.default-ignorable")]
    public void SuspiciousCodePoints_AreWarnings(string character, string ruleId)
    {
        var result = TestAnalysis.Analyze("a" + character + "b");

        var issue = Assert.Single(result.Issues);
        Assert.Equal(ruleId, issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(new TextSpan(1, character.Length), issue.Span);
    }
}
