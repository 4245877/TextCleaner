using System.Text;
using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет обнаружение невидимых символов и учёт их уместного использования.
/// </summary>
public sealed class InvisibleRulesTests
{
    [Theory]
    [InlineData('\u200B', "invisible.zero-width-space", "[ZWSP]")]
    [InlineData('\u200C', "invisible.zero-width-non-joiner", "[ZWNJ]")]
    [InlineData('\u200D', "invisible.zero-width-joiner", "[ZWJ]")]
    [InlineData('\u2060', "invisible.word-joiner", "[WJ]")]
    [InlineData('\uFEFF', "invisible.byte-order-mark", "[BOM]")]
    [InlineData('\u00AD', "invisible.soft-hyphen", "[SHY]")]
    [InlineData('\u034F', "invisible.combining-grapheme-joiner", "[CGJ]")]
    [InlineData('\u180E', "invisible.mongolian-vowel-separator", "[MVS]")]
    public void RequiredInvisibleCharacters_AreDetected(char character, string ruleId, string display)
    {
        var result = TestAnalysis.Analyze("word" + character + "word");

        var issue = Assert.Single(result.Issues);
        Assert.Equal(ruleId, issue.RuleId);
        Assert.Equal(IssueCategory.InvisibleCharacters, issue.Category);
        Assert.Equal(new TextSpan(4, 1), issue.Span);
        Assert.Equal(display, issue.DisplayText);
        Assert.Contains("Default_Ignorable_Code_Point", issue.UnicodeProperties);
    }

    [Fact]
    public void EveryDefaultIgnorableCodePoint_ProducesExactlyOneIssue()
    {
        var data = UnicodeReferenceData.Instance;
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (!data.HasProperty(codePoint, UnicodeProperty.DefaultIgnorableCodePoint))
            {
                continue;
            }

            var character = char.ConvertFromUtf32(codePoint);
            var result = TestAnalysis.Analyze("x" + character + "y");

            var issue = Assert.Single(result.Issues);
            Assert.Equal(new TextSpan(1, character.Length), issue.Span);
            Assert.Equal([codePoint], issue.CodePoints);
        }
    }

    [Fact]
    public void ZeroWidthSpaceInsideWord_IsWarning()
    {
        var result = TestAnalysis.Analyze("сло\u200Bво");

        var issue = result.SingleOf("invisible.zero-width-space");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal("ZERO WIDTH SPACE", issue.CharacterName);
        Assert.Equal("U+200B", issue.CodePointNotation);
    }

    [Theory]
    [InlineData("\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u200B\u0E04\u0E23\u0E31\u0E1A")]
    [InlineData("\u65E5\u672C\u200B\u8A9E")]
    [InlineData("\u1780\u17D2\u1798\u17C2\u179A\u200B\u1797\u17B6\u179F\u17B6")]
    public void ZeroWidthSpaceBetweenWordsOfSpacelessScripts_IsInformation(string text)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.Equal(IssueSeverity.Information, result.SingleOf("invisible.zero-width-space").Severity);
    }

    [Fact]
    public void RepeatedZeroWidthSpaces_AreOneWarning()
    {
        var result = TestAnalysis.Analyze("\u0E2A\u0E27\u200B\u200B\u200B\u0E04");

        var issue = result.SingleOf("invisible.zero-width-space");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(3, issue.RepeatCount);
        Assert.Equal(new TextSpan(2, 3), issue.Span);
    }

    [Theory]
    [InlineData("\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645", IssueSeverity.Information)]
    [InlineData("\u0915\u094D\u200C\u0937", IssueSeverity.Information)]
    [InlineData("Auf\u200Clage", IssueSeverity.Warning)]
    [InlineData("сло\u200Cво", IssueSeverity.Warning)]
    [InlineData(" \u200C ", IssueSeverity.Warning)]
    public void ZeroWidthNonJoiner_DependsOnScript(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.zero-width-non-joiner").Severity);
    }

    [Theory]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", 2)]
    [InlineData("\U0001F469\U0001F3FD\u200D\U0001F4BB", 1)]
    [InlineData("\U0001F3F3\uFE0F\u200D\U0001F308", 1)]
    [InlineData("\U0001F3F4\u200D\u2620\uFE0F", 1)]
    public void ZeroWidthJoinerInEmojiSequence_IsInformation(string text, int joiners)
    {
        var issues = TestAnalysis.Analyze(text).IssuesOf("invisible.zero-width-joiner");

        Assert.Equal(joiners, issues.Length);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Information, issue.Severity));
    }

    [Theory]
    [InlineData("\u0915\u094D\u200D\u0937", IssueSeverity.Information)]
    [InlineData("\u0DC1\u0DCA\u200D\u0DBB\u0DD3", IssueSeverity.Information)]
    [InlineData("сло\u200Dво", IssueSeverity.Warning)]
    [InlineData("\U0001F600\u200D", IssueSeverity.Warning)]
    [InlineData("\u200D\U0001F600", IssueSeverity.Warning)]
    public void ZeroWidthJoinerOutsideEmoji_DependsOnScript(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.zero-width-joiner").Severity);
    }

    [Theory]
    [InlineData("1\u2060\u20132", IssueSeverity.Information)]
    [InlineData("a\u2060b", IssueSeverity.Warning)]
    [InlineData("\u2060abc", IssueSeverity.Warning)]
    [InlineData("abc\u2060\n", IssueSeverity.Warning)]
    public void WordJoiner_DependsOnPosition(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.word-joiner").Severity);
    }

    [Fact]
    public void ByteOrderMarkAtStart_IsInformation()
    {
        var result = TestAnalysis.Analyze("\uFEFFТекст");

        var issue = result.SingleOf("invisible.byte-order-mark");
        Assert.Equal(IssueSeverity.Information, issue.Severity);
        Assert.Equal(new TextPosition(1, 1), issue.Position);
    }

    [Fact]
    public void ByteOrderMarkInsideText_IsWarning()
    {
        Assert.Equal(IssueSeverity.Warning, TestAnalysis.Analyze("Те\uFEFFкст").SingleOf("invisible.byte-order-mark").Severity);
    }

    [Theory]
    [InlineData("пере\u00ADнос", IssueSeverity.Information)]
    [InlineData("hyphen\u00ADation", IssueSeverity.Information)]
    [InlineData("word \u00AD", IssueSeverity.Warning)]
    [InlineData("\u00AD", IssueSeverity.Warning)]
    public void SoftHyphen_DependsOnPosition(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.soft-hyphen").Severity);
    }

    [Theory]
    [InlineData("a\u034F\u0301", IssueSeverity.Information)]
    [InlineData("a\u034Fb", IssueSeverity.Warning)]
    public void CombiningGraphemeJoiner_DependsOnFollowingMark(string text, IssueSeverity expected)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.Equal(expected, result.SingleOf("invisible.combining-grapheme-joiner").Severity);
        Assert.Single(result.Issues);
    }

    [Theory]
    [InlineData("\u182A\u180E\u1820", IssueSeverity.Information)]
    [InlineData("a\u180Eb", IssueSeverity.Warning)]
    public void MongolianVowelSeparator_DependsOnScript(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.mongolian-vowel-separator").Severity);
    }

    [Theory]
    [InlineData("\uD55C\u3164\uAE00", IssueSeverity.Information)]
    [InlineData("Name\u3164", IssueSeverity.Warning)]
    [InlineData("\u3164", IssueSeverity.Warning)]
    public void HangulFiller_DependsOnScript(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.default-ignorable").Severity);
    }

    [Theory]
    [InlineData("\u2764\uFE0F", IssueSeverity.Information)]
    [InlineData("\u263A\uFE0E", IssueSeverity.Information)]
    [InlineData("1\uFE0F\u20E3", IssueSeverity.Information)]
    [InlineData("\u845B\U000E0100", IssueSeverity.Information)]
    [InlineData("\u1820\u180B", IssueSeverity.Information)]
    [InlineData("A\uFE0F", IssueSeverity.Warning)]
    [InlineData("\U0001F600\uFE0F", IssueSeverity.Warning)]
    [InlineData("\uFE0F\u2764", IssueSeverity.Warning)]
    [InlineData(" \uFE0F", IssueSeverity.Warning)]
    [InlineData("\u2764\uFE0F\uFE0F", IssueSeverity.Warning)]
    public void VariationSelector_DependsOnRegisteredSequence(string text, IssueSeverity expected)
    {
        Assert.Equal(expected, TestAnalysis.Analyze(text).SingleOf("invisible.variation-selector").Severity);
    }

    [Fact]
    public void SecondDifferentVariationSelector_HasNoBase()
    {
        var issues = TestAnalysis.Analyze("\u2764\uFE0E\uFE0F").IssuesOf("invisible.variation-selector");

        Assert.Equal([IssueSeverity.Information, IssueSeverity.Warning], issues.Select(issue => issue.Severity));
    }

    [Fact]
    public void EmojiTagSequence_IsInformation()
    {
        var flag = "\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F";

        var issue = TestAnalysis.Analyze(flag).SingleOf("invisible.tag");

        Assert.Equal(IssueSeverity.Information, issue.Severity);
        Assert.Equal(new TextSpan(2, 12), issue.Span);
        Assert.Equal(6, issue.CodePoints.Count);
    }

    [Fact]
    public void HiddenTagText_IsWarningWithDecodedText()
    {
        var hidden = new StringBuilder("Hello");
        foreach (var character in "ignore this")
        {
            hidden.Append(char.ConvertFromUtf32(0xE0000 + character));
        }

        var issue = TestAnalysis.Analyze(hidden.ToString()).SingleOf("invisible.tag");

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal("Скрытый текст тегов: «ignore this»", issue.Details);
        Assert.Equal(new TextSpan(5, 22), issue.Span);
    }

    [Theory]
    [InlineData("a\u2062b")]
    [InlineData("a\u206Ab")]
    [InlineData("a\u17B4b")]
    [InlineData("a\U000E0080b")]
    [InlineData("a\uFFF9b")]
    public void OtherInvisibleCharacters_AreWarnings(string text)
    {
        var issue = Assert.Single(TestAnalysis.Analyze(text).Issues);

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(IssueCategory.InvisibleCharacters, issue.Category);
    }

    [Fact]
    public void PrependedConcatenationMarks_AreVisibleAndNotReported()
    {
        Assert.Empty(TestAnalysis.Analyze("\u0600\u0661\u0662 \u06DD\u0663").Issues);
    }
}
