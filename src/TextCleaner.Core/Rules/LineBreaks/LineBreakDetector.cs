using System.Globalization;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.LineBreaks;

/// <summary>
/// Сообщает о переносах строк NEL, LS, PS и о смешении вариантов CRLF, LF и CR в одном тексте.
/// </summary>
internal sealed class LineBreakDetector : IIssueDetector
{
    /// <summary>Перенос NEL U+0085.</summary>
    public static readonly AnalysisRule NextLine = new("line-break.next-line", IssueCategory.LineBreaks, "Перенос строки NEL");

    /// <summary>Разделитель строк LS U+2028.</summary>
    public static readonly AnalysisRule LineSeparator = new("line-break.line-separator", IssueCategory.LineBreaks, "Разделитель строк LS");

    /// <summary>Разделитель абзацев PS U+2029.</summary>
    public static readonly AnalysisRule ParagraphSeparator =
        new("line-break.paragraph-separator", IssueCategory.LineBreaks, "Разделитель абзацев PS");

    /// <summary>Смешение вариантов переноса строк.</summary>
    public static readonly AnalysisRule Mixed = new("line-break.mixed", IssueCategory.LineBreaks, "Смешанные переносы строк");

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [NextLine, LineSeparator, ParagraphSeparator, Mixed];

    /// <summary>Возвращает общепринятое обозначение варианта переноса строки: CRLF, LF, CR, NEL, LS, PS.</summary>
    public static string GetLabel(LineBreakKind kind) => kind switch
    {
        LineBreakKind.CarriageReturnLineFeed => "CRLF",
        LineBreakKind.LineFeed => "LF",
        LineBreakKind.CarriageReturn => "CR",
        LineBreakKind.NextLine => "NEL",
        LineBreakKind.LineSeparator => "LS",
        LineBreakKind.ParagraphSeparator => "PS",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        foreach (var run in context.Characters.GetRuns(characterClass => characterClass is CharacterClass.NextLine
            or CharacterClass.LineSeparator or CharacterClass.ParagraphSeparator))
        {
            switch (run.Class)
            {
                case CharacterClass.NextLine:
                    issues.AddRun(NextLine, IssueSeverity.Warning, run,
                        "Перенос строки NEL (U+0085): одни программы считают его переносом строки, другие — нет; "
                        + "в редакторе строку не разделяет. Часто появляется на месте многоточия «…» при неверном "
                        + "перекодировании текста из Windows-1252.");
                    break;
                case CharacterClass.LineSeparator:
                    issues.AddRun(LineSeparator, IssueSeverity.Warning, run,
                        "Разделитель строк LS (U+2028): одни программы показывают его как перенос строки, другие — "
                        + "как пробел или не показывают вовсе; в редакторе строку не разделяет.");
                    break;
                default:
                    issues.AddRun(ParagraphSeparator, IssueSeverity.Warning, run,
                        "Разделитель абзацев PS (U+2029): одни программы показывают его как перенос строки, другие — "
                        + "как пробел или не показывают вовсе; в редакторе строку не разделяет.");
                    break;
            }
        }

        DetectMixedLineBreaks(context, issues);
    }

    /// <summary>
    /// Если в тексте встречаются разные переносы CRLF, LF и CR, сообщает о первом переносе,
    /// отличающемся от преобладающего варианта. NEL, LS и PS отмечены своими правилами.
    /// </summary>
    private static void DetectMixedLineBreaks(AnalysisContext context, IssueCollector issues)
    {
        var lines = context.Lines;
        (LineBreakKind Kind, int Count)[] kinds =
        [
            (LineBreakKind.CarriageReturnLineFeed, lines.CarriageReturnLineFeedCount),
            (LineBreakKind.LineFeed, lines.LineFeedCount),
            (LineBreakKind.CarriageReturn, lines.CarriageReturnCount),
        ];

        if (kinds.Count(kind => kind.Count > 0) < 2)
        {
            return;
        }

        // При равенстве преобладающим считается вариант, указанный раньше: CRLF, затем LF, затем CR.
        var dominant = kinds[0];
        foreach (var kind in kinds)
        {
            if (kind.Count > dominant.Count)
            {
                dominant = kind;
            }
        }

        for (var index = 0; index < lines.BreakCount; index++)
        {
            var (span, kind) = lines.GetBreak(index);
            if (kind == dominant.Kind)
            {
                continue;
            }

            var counts = string.Join(", ", kinds.Where(item => item.Count > 0)
                .Select(item => string.Create(CultureInfo.InvariantCulture, $"{GetLabel(item.Kind)} — {item.Count}")));
            issues.AddFragment(Mixed, IssueSeverity.Warning, span, context.GetCodePoints(span),
                $"В тексте смешаны разные варианты переноса строк ({counts}). Здесь первый перенос, "
                + $"отличный от преобладающего варианта {GetLabel(dominant.Kind)}.");
            return;
        }
    }
}
