using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Protection;

/// <summary>
/// Находит защищённые фрагменты: блоки кода Markdown, код в обратных кавычках, URL, адреса электронной почты,
/// DOI и ISBN с подписью «ISBN». Правила распознавания описаны в docs/UNICODE-RULES.md (раздел «Отчёт анализа»).
/// </summary>
/// <remarks>
/// Защищённые фрагменты не исключаются из анализа: замечания внутри них создаются как обычно и отмечаются
/// принадлежностью к фрагменту. Если фрагменты разных типов пересекаются, остаётся фрагмент с большим приоритетом
/// (в порядке: блок кода, код в строке, URL, адрес почты, DOI, ISBN). При неоднозначности правила выбирают
/// меньший фрагмент или отказываются от распознавания.
/// </remarks>
internal static class ProtectedSpanDetector
{
    /// <summary>Находит защищённые фрагменты; результат упорядочен по положению, фрагменты не пересекаются.</summary>
    public static IReadOnlyList<ProtectedSpan> Detect(string text, LineIndex lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lines);

        var codeBlocks = MarkdownCodeScanner.FindCodeBlocks(text, lines, cancellationToken);
        var accepted = Merge(codeBlocks, MarkdownCodeScanner.FindInlineCode(text, lines, codeBlocks, cancellationToken));
        accepted = Merge(accepted, LinkScanner.FindUrls(text, cancellationToken));
        accepted = Merge(accepted, LinkScanner.FindEmails(text, cancellationToken));
        accepted = Merge(accepted, IdentifierScanner.FindDois(text, cancellationToken));
        accepted = Merge(accepted, IdentifierScanner.FindIsbns(text, cancellationToken));
        return accepted;
    }

    /// <summary>
    /// Добавляет к принятым фрагментам кандидатов, которые не пересекаются с принятыми.
    /// Оба списка упорядочены по положению, фрагменты внутри каждого списка не пересекаются.
    /// </summary>
    internal static List<ProtectedSpan> Merge(List<ProtectedSpan> accepted, List<ProtectedSpan> candidates)
    {
        if (candidates.Count == 0)
        {
            return accepted;
        }

        var result = new List<ProtectedSpan>(accepted.Count + candidates.Count);
        var next = 0;
        foreach (var candidate in candidates)
        {
            while (next < accepted.Count && accepted[next].Span.End <= candidate.Span.Start)
            {
                result.Add(accepted[next++]);
            }

            if (next < accepted.Count && accepted[next].Span.Start < candidate.Span.End)
            {
                continue;
            }

            result.Add(candidate);
        }

        while (next < accepted.Count)
        {
            result.Add(accepted[next++]);
        }

        return result;
    }
}
