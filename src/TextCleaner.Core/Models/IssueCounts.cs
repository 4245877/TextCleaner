using System.Collections.Immutable;

namespace TextCleaner.Core.Models;

/// <summary>
/// Число диагностических замечаний по уровням важности и категориям.
/// </summary>
/// <remarks>
/// Словари содержат все значения перечислений, в том числе нулевые, и упорядочены по значению перечисления,
/// поэтому их перебор всегда даёт одинаковый порядок.
/// </remarks>
public sealed class IssueCounts
{
    internal IssueCounts(IEnumerable<AnalysisIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);

        var bySeverity = Enum.GetValues<IssueSeverity>().ToDictionary(severity => severity, _ => 0);
        var byCategory = Enum.GetValues<IssueCategory>().ToDictionary(category => category, _ => 0);
        var total = 0;
        foreach (var issue in issues)
        {
            bySeverity[issue.Severity]++;
            byCategory[issue.Category]++;
            total++;
        }

        Total = total;
        BySeverity = bySeverity.ToImmutableSortedDictionary();
        ByCategory = byCategory.ToImmutableSortedDictionary();
    }

    /// <summary>Общее число замечаний.</summary>
    public int Total { get; }

    /// <summary>Число замечаний каждого уровня важности.</summary>
    public IReadOnlyDictionary<IssueSeverity, int> BySeverity { get; }

    /// <summary>Число замечаний каждой категории.</summary>
    public IReadOnlyDictionary<IssueCategory, int> ByCategory { get; }
}
