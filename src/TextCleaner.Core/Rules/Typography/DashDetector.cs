using System.Buffers;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.Typography;

/// <summary>
/// Сообщает о редких формах тире и дефисов: презентационных (U+FE58, U+FE63, U+FF0D) и особых дефисах
/// (U+2010, U+2011).
/// </summary>
/// <remarks>
/// Презентационные формы существуют для вертикального и полноширинного набора иероглифов; в остальных текстах
/// они остаются после преобразований и заменяются обычными знаками. Рядом с иероглифами, слоговыми знаками
/// и полноширинными символами они уместны, и замечание не создаётся. Дефис-минус U+002D, короткое и длинное тире,
/// минус U+2212 и апострофы замечаниями не считаются.
/// </remarks>
internal sealed class DashDetector : IIssueDetector
{
    /// <summary>Презентационная форма тире или дефиса вне восточноазиатского текста.</summary>
    public static readonly AnalysisRule PresentationDash =
        new("typography.presentation-dash", IssueCategory.Typography, "Презентационная форма тире или дефиса");

    /// <summary>Типографский дефис U+2010 или неразрывный дефис U+2011.</summary>
    public static readonly AnalysisRule SpecialHyphen =
        new("typography.special-hyphen", IssueCategory.Typography, "Типографский или неразрывный дефис");

    private const int CancellationCheckInterval = 1 << 12;

    private static readonly SearchValues<char> ReportedCharacters = SearchValues.Create("\u2010\u2011\uFE58\uFE63\uFF0D");

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [PresentationDash, SpecialHyphen];

    /// <summary>Возвращает обычный знак для презентационной формы или <see langword="null"/> для других символов.</summary>
    public static char? GetStandardForm(char character) => character switch
    {
        '\uFE58' => '\u2014',
        '\uFE63' or '\uFF0D' => '-',
        _ => null,
    };

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        var text = context.Text;
        var untilCancellationCheck = CancellationCheckInterval;
        for (var position = 0; position < text.Length;)
        {
            var found = text.AsSpan(position).IndexOfAny(ReportedCharacters);
            if (found < 0)
            {
                break;
            }

            if (--untilCancellationCheck == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            var start = position + found;
            if (GetStandardForm(text[start]) is null)
            {
                position = SkipSame(text, start);
                ReportSpecialHyphen(issues, text[start], TextSpan.FromBounds(start, position));
            }
            else
            {
                position = AnalyzeGroup(context, issues, start);
            }
        }
    }

    /// <summary>
    /// Проверяет презентационные формы, между которыми нет других видимых символов: у них общие соседи,
    /// и решение для всех одно. Возвращает конец группы.
    /// </summary>
    private static int AnalyzeGroup(AnalysisContext context, IssueCollector issues, int start)
    {
        var text = context.Text;
        var end = start;
        while (end < text.Length && (GetStandardForm(text[end]) is not null || IsSkipped(context.CodePointAt(end))))
        {
            end += context.CodePointAt(end) > 0xFFFF ? 2 : 1;
        }

        var before = start;
        do
        {
            before = context.StartOfCodePointBefore(before);
        }
        while (before >= 0 && IsSkipped(context.CodePointAt(before)));

        if (IsEastAsian(context, context.CodePointAt(before)) || IsEastAsian(context, context.CodePointAt(end)))
        {
            return end;
        }

        for (var offset = start; offset < end;)
        {
            if (GetStandardForm(text[offset]) is not { } standard)
            {
                offset++;
                continue;
            }

            var runEnd = SkipSame(text, offset);
            var name = standard == '-' ? "дефиса-минуса" : "длинного тире";
            issues.AddCodePoint(PresentationDash, IssueSeverity.Warning, TextSpan.FromBounds(offset, runEnd), text[offset],
                runEnd - offset,
                $"{(text[offset] == '\uFF0D' ? "Полноширинная" : "Малая")} форма {name}: предназначена для набора иероглифов; "
                + "поиск и сравнение текста не считают её обычным знаком.",
                $"Обычный знак: {CodePointFormatter.Format(standard)} ({standard})");
            offset = runEnd;
        }

        return end;
    }

    private static void ReportSpecialHyphen(IssueCollector issues, char hyphen, TextSpan span) =>
        issues.AddCodePoint(SpecialHyphen, IssueSeverity.Information, span, hyphen, span.Length,
            hyphen == '\u2010'
                ? "Типографский дефис: выглядит как обычный дефис, но поиск и сравнение текста их различают."
                : "Неразрывный дефис: запрещает перенос строки в этом месте; выглядит как обычный дефис, "
                    + "но поиск и сравнение текста их различают.");

    private static int SkipSame(string text, int start)
    {
        var end = start + 1;
        while (end < text.Length && text[end] == text[start])
        {
            end++;
        }

        return end;
    }

    /// <summary>Символы, которые не считаются соседями: обычные и особые пробелы, кроме U+3000, и невидимые символы.</summary>
    private static bool IsSkipped(int codePoint) =>
        codePoint != 0x3000 && AnalysisContext.ClassOf(codePoint) is var characterClass
        && (characterClass is CharacterClass.Space or CharacterClass.SpecialSpace or CharacterClass.Tab
            || AnalysisContext.IsIgnorable(characterClass));

    /// <summary>Иероглиф, слоговой знак, восточноазиатская пунктуация или полноширинная форма.</summary>
    private static bool IsEastAsian(AnalysisContext context, int codePoint) =>
        codePoint is (>= 0x3000 and <= 0x303F) or (>= 0xFF00 and <= 0xFFEF)
        || (codePoint >= 0 && context.Data.GetScriptName(codePoint) is "Han" or "Hiragana" or "Katakana" or "Hangul" or "Bopomofo");
}
