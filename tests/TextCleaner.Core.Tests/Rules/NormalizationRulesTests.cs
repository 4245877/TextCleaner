using System.Text;
using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет проверку формы NFC без изменения текста.
/// </summary>
public sealed class NormalizationRulesTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Plain ASCII text.")]
    [InlineData("Україна: її, є, ґанок, й, ё, Ї, Й")]
    [InlineData("е\u0301 — ударение, а\u0301 и\u0301")]
    [InlineData("\u0627\u064E\u0644\u0652")]
    [InlineData("\u0928\u092E\u0938\u094D\u0924\u0947")]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467 \u2764\uFE0F")]
    [InlineData("\uFFFE\u0301")]
    public void NormalizedText_IsNormalized(string text)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.Equal(NormalizationStatus.Normalized, result.Normalization.Status);
        Assert.Equal(NormalizationUndeterminedReason.None, result.Normalization.UndeterminedReason);
        Assert.Empty(result.IssuesOf("normalization.not-nfc"));
    }

    [Fact]
    public void DecomposedUkrainianLetters_AreReported()
    {
        // «її» и «й» в разложенном виде: і + U+0308, и + U+0306.
        var text = "\u0456\u0308\u0456\u0308 \u0438\u0306";

        var result = TestAnalysis.Analyze(text);

        Assert.Equal(NormalizationStatus.NotNormalized, result.Normalization.Status);
        Assert.Equal(3, result.Normalization.NonNormalizedFragmentCount);
        var issues = result.IssuesOf("normalization.not-nfc");
        Assert.Equal([new TextSpan(0, 2), new TextSpan(2, 2), new TextSpan(5, 2)], issues.Select(issue => issue.Span));
        Assert.Equal("U+0456 U+0308", issues[0].CodePointNotation);
        Assert.Equal("Форма NFC: U+0457 (ї)", issues[0].Details);
        Assert.Equal("Форма NFC: U+0439 (й)", issues[2].Details);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Warning, issue.Severity));
        Assert.Equal(text, result.Text);
    }

    [Fact]
    public void SingletonDecomposition_IsReportedWithoutNeighbours()
    {
        var result = TestAnalysis.Analyze("10 \u212B, 5 \u2126");

        var issues = result.IssuesOf("normalization.not-nfc");
        Assert.Equal([new TextSpan(3, 1), new TextSpan(8, 1)], issues.Select(issue => issue.Span));
        Assert.Equal("ANGSTROM SIGN", issues[0].CharacterName);
        Assert.Equal("Форма NFC: U+00C5 (Å)", issues[0].Details);
    }

    [Fact]
    public void MarkAfterLineBreak_IsReportedOnItsOwnLine()
    {
        // U+0341 заменяется на U+0301 сам по себе: перенос строки перед ним в нарушении не участвует.
        var issue = TestAnalysis.Analyze("a\n\u0341").SingleOf("normalization.not-nfc");

        Assert.Equal(new TextSpan(2, 1), issue.Span);
        Assert.Equal(new TextPosition(2, 1), issue.Position);
        Assert.Equal("U+0341", issue.CodePointNotation);
    }

    [Theory]
    [InlineData("\u1100\u1161\u0341", "Форма NFC: U+AC00 U+0301")]
    [InlineData("A\u0F73\u0323", "Форма NFC: U+1EA0 U+0F71 U+0F72")]
    public void CharacterInteractingWithPrevious_IsNotSeparatedFromIt(string text, string expectedDetails)
    {
        // У вторых символов класс комбинирования 0, но чамо соединяются в слог, а знаки из разложения U+0F73
        // не мешают A и U+0323 соединиться: без первого символа форма NFC фрагмента была бы неверной.
        var issue = TestAnalysis.Analyze(text).SingleOf("normalization.not-nfc");

        Assert.Equal(new TextSpan(0, 3), issue.Span);
        Assert.StartsWith(expectedDetails, issue.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void NonCanonicalMarkOrder_IsReported()
    {
        // q + U+0301 (класс 230) + U+0323 (класс 220): канонический порядок — сначала U+0323.
        var issue = TestAnalysis.Analyze("q\u0301\u0323").SingleOf("normalization.not-nfc");

        Assert.Equal(new TextSpan(0, 3), issue.Span);
        Assert.Contains("каноническом порядке", issue.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void HangulJamoSequence_IsReported()
    {
        var issue = TestAnalysis.Analyze("\u1100\u1161\u11A8").SingleOf("normalization.not-nfc");

        Assert.Equal(new TextSpan(0, 3), issue.Span);
        Assert.Equal("Форма NFC: U+AC01 (각)", issue.Details);
    }

    [Fact]
    public void InvalidUtf16_MakesResultUndetermined()
    {
        var result = TestAnalysis.Analyze("abc\uD800def");

        Assert.Equal(NormalizationStatus.Undetermined, result.Normalization.Status);
        Assert.Equal(NormalizationUndeterminedReason.InvalidUtf16, result.Normalization.UndeterminedReason);
    }

    [Fact]
    public void InvalidUtf16_DoesNotHideFragmentsNotInNfc()
    {
        var result = TestAnalysis.Analyze("e\u0301\uD800e\u0301");

        Assert.Equal(NormalizationStatus.NotNormalized, result.Normalization.Status);
        Assert.Equal([new TextSpan(0, 2), new TextSpan(3, 2)], result.IssuesOf("normalization.not-nfc").Select(issue => issue.Span));
    }

    [Fact]
    public void NoncharacterFffe_DoesNotPreventCheck()
    {
        // Нормализация .NET не принимает текст с U+FFFE, поэтому части до и после него проверяются отдельно.
        var result = TestAnalysis.Analyze("e\u0301 \uFFFE\u0341");

        Assert.Equal(NormalizationStatus.NotNormalized, result.Normalization.Status);
        Assert.Equal([new TextSpan(0, 2), new TextSpan(4, 1)], result.IssuesOf("normalization.not-nfc").Select(issue => issue.Span));
    }

    [Fact]
    public void LargeDecomposedText_IsCheckedCompletely()
    {
        var builder = new StringBuilder();
        for (var index = 0; index < 20_000; index++)
        {
            builder.Append("word ");
            if (index % 1000 == 999)
            {
                builder.Append("e\u0301 ");
            }
        }

        var result = TestAnalysis.Analyze(builder.ToString());

        Assert.Equal(20, result.Normalization.NonNormalizedFragmentCount);
        Assert.Equal(20, result.IssuesOf("normalization.not-nfc").Length);
    }

    [Fact]
    public void NormalizationCheck_MatchesDotNetForMixedText()
    {
        string[] samples = ["Cafe\u0301", "\u00C5ngstr\u00F6m \u212B", "\u0915\u093C", "\u0958", "a\u0300\u0301\u0302", "\uF900"];
        foreach (var sample in samples)
        {
            var expected = sample.IsNormalized(NormalizationForm.FormC) ? NormalizationStatus.Normalized : NormalizationStatus.NotNormalized;

            Assert.Equal(expected, TestAnalysis.Analyze(sample).Normalization.Status);
        }
    }
}
