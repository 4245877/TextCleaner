using System.Globalization;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Analysis.Statistics;

/// <summary>
/// Вычисляет статистику текста. Правила подсчёта описаны в docs/UNICODE-RULES.md (раздел «Статистика»).
/// </summary>
internal static class TextStatisticsCalculator
{
    private const int CancellationCheckInterval = 1 << 14;

    /// <summary>Вычисляет статистику по данным анализа и найденным замечаниям.</summary>
    public static TextStatistics Calculate(AnalysisContext context, IReadOnlyList<AnalysisIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        var text = context.Text;
        var characters = context.Characters;
        var lines = context.Lines;

        var lineBreaks = new LineBreakCounts(
            lines.CarriageReturnLineFeedCount,
            lines.LineFeedCount,
            lines.CarriageReturnCount,
            characters.Count(CharacterClass.NextLine),
            characters.Count(CharacterClass.LineSeparator),
            characters.Count(CharacterClass.ParagraphSeparator));

        return new TextStatistics(
            text.Length,
            text.Length - characters.SurrogatePairCount - characters.UnpairedSurrogateCount,
            characters.UnpairedSurrogateCount,
            CountGraphemes(text, context.CancellationToken),
            WordCounter.Count(text, context.CancellationToken),
            lines.LineCount,
            lineBreaks,
            new IssueCounts(issues));
    }

    /// <summary>
    /// Подсчитывает расширенные кластеры графем (UAX #29) средствами .NET. CRLF — одна графема;
    /// непарный суррогат — отдельная графема.
    /// </summary>
    public static int CountGraphemes(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        var count = 0;
        var remaining = text.AsSpan();
        var untilCancellationCheck = CancellationCheckInterval;
        while (!remaining.IsEmpty)
        {
            if (--untilCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            remaining = remaining[StringInfo.GetNextTextElementLength(remaining)..];
            count++;
        }

        return count;
    }
}
