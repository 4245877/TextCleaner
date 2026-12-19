using System.Globalization;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Rules;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Analysis;

/// <summary>
/// Собирает замечания правил: дополняет их позицией, записью кодов, безопасным представлением, именем символа,
/// свойствами Unicode и принадлежностью к защищённому фрагменту; упорядочивает результат.
/// </summary>
internal sealed class IssueCollector
{
    private readonly AnalysisContext _context;
    private readonly List<AnalysisIssue> _issues = [];
    private readonly Dictionary<int, CodePointInfo> _codePointInfos = [];

    /// <summary>Создаёт сборщик замечаний для анализа <paramref name="context"/>.</summary>
    public IssueCollector(AnalysisContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    /// <summary>Число собранных замечаний.</summary>
    public int Count => _issues.Count;

    /// <summary>Добавляет замечание о последовательности одинаковых символов.</summary>
    public void AddRun(AnalysisRule rule, IssueSeverity severity, CharacterRun run, string description, string? details = null) =>
        AddCodePoint(rule, severity, run.Span, run.CodePoint, run.Count, description, details);

    /// <summary>Добавляет замечание о символе <paramref name="codePoint"/>, повторённом <paramref name="repeatCount"/> раз.</summary>
    public void AddCodePoint(
        AnalysisRule rule,
        IssueSeverity severity,
        TextSpan span,
        int codePoint,
        int repeatCount,
        string description,
        string? details = null)
    {
        var info = GetInfo(codePoint);
        var notation = repeatCount == 1 ? info.Notation : CodePointFormatter.FormatSequence(info.CodePoints, repeatCount);
        AddIssue(rule, severity, span, info.CodePoints, repeatCount, notation, info.Display, info.Name, info.Properties, description, details);
    }

    /// <summary>Добавляет замечание о фрагменте из произвольных кодовых точек.</summary>
    public void AddFragment(
        AnalysisRule rule,
        IssueSeverity severity,
        TextSpan span,
        IReadOnlyList<int> codePoints,
        string description,
        string? details = null)
    {
        ArgumentNullException.ThrowIfNull(codePoints);
        ArgumentOutOfRangeException.ThrowIfZero(codePoints.Count);

        if (codePoints.All(codePoint => codePoint == codePoints[0]))
        {
            AddCodePoint(rule, severity, span, codePoints[0], codePoints.Count, description, details);
            return;
        }

        var data = _context.Data;
        AddIssue(
            rule,
            severity,
            span,
            [.. codePoints],
            1,
            CodePointFormatter.FormatSequence(codePoints),
            CodePointFormatter.ToSafeDisplay(codePoints, data),
            null,
            [],
            description,
            details);
    }

    /// <summary>
    /// Возвращает замечания, упорядоченные по началу фрагмента, затем по убыванию длины, затем по идентификатору
    /// правила. Повторные замечания одного правила об одном и том же фрагменте отбрасываются.
    /// </summary>
    public AnalysisIssue[] ToSortedArray()
    {
        var sorted = _issues.ToArray();
        Array.Sort(sorted, Compare);

        var result = new List<AnalysisIssue>(sorted.Length);
        foreach (var issue in sorted)
        {
            if (result.Count > 0 && result[^1].Span == issue.Span
                && string.Equals(result[^1].RuleId, issue.RuleId, StringComparison.Ordinal))
            {
                continue;
            }

            result.Add(issue);
        }

        return [.. result];
    }

    private static int Compare(AnalysisIssue left, AnalysisIssue right)
    {
        var byStart = left.Span.Start.CompareTo(right.Span.Start);
        if (byStart != 0)
        {
            return byStart;
        }

        var byLength = right.Span.Length.CompareTo(left.Span.Length);
        return byLength != 0 ? byLength : string.CompareOrdinal(left.RuleId, right.RuleId);
    }

    private void AddIssue(
        AnalysisRule rule,
        IssueSeverity severity,
        TextSpan span,
        IReadOnlyList<int> codePoints,
        int repeatCount,
        string notation,
        string display,
        string? name,
        IReadOnlyList<string> properties,
        string description,
        string? details)
    {
        ArgumentNullException.ThrowIfNull(rule);

        _issues.Add(new AnalysisIssue(
            rule.Id,
            rule.Category,
            severity,
            span,
            _context.Lines.GetPosition(span.Start),
            codePoints,
            repeatCount,
            notation,
            display,
            name,
            description,
            details,
            properties,
            _context.FindProtectedSpan(span)));
    }

    /// <summary>Сведения о кодовой точке; кэшируются, чтобы одинаковые замечания не создавали одинаковых строк.</summary>
    private CodePointInfo GetInfo(int codePoint)
    {
        if (_codePointInfos.TryGetValue(codePoint, out var info))
        {
            return info;
        }

        var data = _context.Data;
        int[] codePoints = [codePoint];
        var category = UnicodeCategoryNames.GetShortName(CharUnicodeInfo.GetUnicodeCategory(codePoint));
        info = new CodePointInfo(
            codePoints,
            CodePointFormatter.Format(codePoint),
            CodePointFormatter.ToSafeDisplay(codePoints, data),
            data.GetName(codePoint),
            [.. data.GetPropertyNames(codePoint), "General_Category=" + category]);
        _codePointInfos.Add(codePoint, info);
        return info;
    }

    private sealed record CodePointInfo(
        int[] CodePoints,
        string Notation,
        string Display,
        string? Name,
        IReadOnlyList<string> Properties);
}
