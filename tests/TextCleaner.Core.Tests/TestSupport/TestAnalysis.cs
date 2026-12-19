using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Tests.TestSupport;

/// <summary>Анализ текста в тестах и выборка замечаний.</summary>
internal static class TestAnalysis
{
    private static readonly TextAnalyzer Analyzer = new();

    /// <summary>Анализирует текст всеми правилами.</summary>
    public static TextAnalysisResult Analyze(string text) => Analyzer.Analyze(text, TestContext.Current.CancellationToken);

    /// <summary>Замечания указанного правила.</summary>
    public static AnalysisIssue[] IssuesOf(this TextAnalysisResult result, string ruleId) =>
        [.. result.Issues.Where(issue => issue.RuleId == ruleId)];

    /// <summary>Единственное замечание указанного правила.</summary>
    public static AnalysisIssue SingleOf(this TextAnalysisResult result, string ruleId) =>
        Assert.Single(result.Issues, issue => issue.RuleId == ruleId);

    /// <summary>Замечания уровней «Предупреждение» и «Критическое».</summary>
    public static AnalysisIssue[] Problems(this TextAnalysisResult result) =>
        [.. result.Issues.Where(issue => issue.Severity != IssueSeverity.Information)];

    /// <summary>Фрагмент текста, к которому относится замечание.</summary>
    public static string TextOf(this TextAnalysisResult result, AnalysisIssue issue) =>
        result.Text.Substring(issue.Span.Start, issue.Span.Length);

    /// <summary>Краткое описание замечаний для сообщений об ошибках тестов.</summary>
    public static string Describe(this IEnumerable<AnalysisIssue> issues) => string.Join("; ", issues.Select(issue => issue.ToString()));
}
