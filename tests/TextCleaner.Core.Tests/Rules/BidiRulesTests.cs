using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет символы управления направлением текста (UAX #9).
/// </summary>
public sealed class BidiRulesTests
{
    [Fact]
    public void MarkInLeftToRightText_IsWarning()
    {
        var result = TestAnalysis.Analyze("Привет\u200F мир");

        var issue = result.SingleOf("bidi.mark");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(IssueCategory.BidirectionalText, issue.Category);
        Assert.Equal("[RLM]", issue.DisplayText);
    }

    [Fact]
    public void MarkInRightToLeftText_IsInformation()
    {
        var result = TestAnalysis.Analyze("שלום\u200E 123 עולם");

        Assert.Equal(IssueSeverity.Information, result.SingleOf("bidi.mark").Severity);
    }

    [Fact]
    public void ArabicLetterMark_IsInformationInArabicText()
    {
        var result = TestAnalysis.Analyze("\u0627\u0644\u0639\u0631\u0628\u064A\u0629\u061C 2026");

        Assert.Equal(IssueSeverity.Information, result.SingleOf("bidi.mark").Severity);
    }

    [Fact]
    public void Override_IsAlwaysWarning()
    {
        var result = TestAnalysis.Analyze("invoice\u202Etxt.exe\u202C שלום");

        var issue = result.SingleOf("bidi.override");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal("[RLO]", issue.DisplayText);
        Assert.Equal(new TextSpan(7, 1), issue.Span);
        Assert.Equal(IssueSeverity.Information, result.SingleOf("bidi.embedding").Severity);
    }

    [Fact]
    public void UnclosedEmbedding_IsWarning()
    {
        var result = TestAnalysis.Analyze("\u202Bשלום עולם\nnext");

        var issue = result.SingleOf("bidi.embedding");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Contains("не закрыто", issue.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void BalancedIsolateInRightToLeftText_IsInformation()
    {
        var result = TestAnalysis.Analyze("שלום \u2066abc\u2069 עולם");

        var issues = result.IssuesOf("bidi.isolate");
        Assert.Equal(2, issues.Length);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Information, issue.Severity));
    }

    [Fact]
    public void IsolateClosedOnAnotherLine_IsUnbalanced()
    {
        var result = TestAnalysis.Analyze("שלום \u2067abc\nעולם\u2069");

        var issues = result.IssuesOf("bidi.isolate");
        Assert.Equal(2, issues.Length);
        Assert.All(issues, issue => Assert.Equal(IssueSeverity.Warning, issue.Severity));
    }

    [Fact]
    public void PopWithoutInitiator_IsWarning()
    {
        var result = TestAnalysis.Analyze("עולם\u202C");

        Assert.Equal(IssueSeverity.Warning, result.SingleOf("bidi.embedding").Severity);
    }

    [Theory]
    [InlineData("a\u202Eb\u202Cc", 3, "Конец встраивания или переопределения направления текста (PDF)")]
    [InlineData("a\u202Ab\u202Cc", 1, "Встраивание направления текста (LRE)")]
    [InlineData("a\u2066b\u2069c", 3, "Конец изоляции направления текста (PDI)")]
    [InlineData("a\u2067b\u2069c", 1, "Изоляция направления текста (RLI)")]
    public void ClosingControl_IsDescribedAsEndOfDirectionalFragment(string text, int offset, string expectedStart)
    {
        var issue = Assert.Single(TestAnalysis.Analyze(text).Issues, candidate => candidate.Span.Start == offset);

        Assert.StartsWith(expectedStart, issue.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void PdfDoesNotCloseEmbeddingAcrossIsolate()
    {
        // PDF внутри изоляции не закрывает встраивание снаружи неё (UAX #9, правило X7).
        var result = TestAnalysis.Analyze("שלום \u202B\u2066\u202C\u2069");

        var embedding = result.IssuesOf("bidi.embedding");
        Assert.Equal(2, embedding.Length);
        Assert.All(embedding, issue => Assert.Equal(IssueSeverity.Warning, issue.Severity));
        Assert.All(result.IssuesOf("bidi.isolate"), issue => Assert.Equal(IssueSeverity.Information, issue.Severity));
    }

    [Fact]
    public void EveryBidiControl_IsReportedOnceAndDisplayedSafely()
    {
        int[] controls = [0x061C, 0x200E, 0x200F, 0x202A, 0x202B, 0x202C, 0x202D, 0x202E, 0x2066, 0x2067, 0x2068, 0x2069];
        foreach (var control in controls)
        {
            var result = TestAnalysis.Analyze("a" + (char)control + "b");

            var issue = Assert.Single(result.Issues);
            Assert.Equal(IssueCategory.BidirectionalText, issue.Category);
            Assert.StartsWith("[", issue.DisplayText, StringComparison.Ordinal);
            Assert.DoesNotContain((char)control, issue.DisplayText + issue.Description + issue.Details);
        }
    }
}
