using System.Globalization;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.CombiningMarks;

/// <summary>
/// Проверяет последовательности комбинируемых знаков (категории Mn, Mc, Me): знаки без основного символа,
/// слишком длинные последовательности и повторы одного знака (UTS #39, раздел 5.4).
/// </summary>
/// <remarks>
/// Обычные составные символы (буква с ударением, «й» в разложенном виде, огласовки арабского письма,
/// гласные письменностей Индии) замечаний этих правил не вызывают.
/// </remarks>
internal sealed class CombiningMarkDetector : IIssueDetector
{
    /// <summary>Комбинируемый знак без основного символа.</summary>
    public static readonly AnalysisRule OrphanMark =
        new("combining.orphan-mark", IssueCategory.CombiningMarks, "Комбинируемый знак без основного символа");

    /// <summary>Больше четырёх несамостоятельных знаков подряд.</summary>
    public static readonly AnalysisRule ExcessiveMarks =
        new("combining.excessive-marks", IssueCategory.CombiningMarks, "Слишком много комбинируемых знаков подряд");

    /// <summary>Один и тот же несамостоятельный знак повторяется подряд.</summary>
    public static readonly AnalysisRule RepeatedMark =
        new("combining.repeated-mark", IssueCategory.CombiningMarks, "Повторяющийся комбинируемый знак");

    /// <summary>Наибольшее допустимое число несамостоятельных знаков (Mn, Me) подряд по UTS #39, раздел 5.4.</summary>
    public const int MaxNonspacingMarks = 4;

    private const int CancellationCheckInterval = 1 << 16;

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [OrphanMark, ExcessiveMarks, RepeatedMark];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        var text = context.Text;
        var table = CharacterClassifier.Table;
        var untilCancellationCheck = CancellationCheckInterval;

        for (var offset = 0; offset < text.Length;)
        {
            if (--untilCancellationCheck == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            var unit = text[offset];
            if (unit < 0x0300)
            {
                offset++;
                continue;
            }

            var codePoint = context.CodePointAt(offset);
            var length = codePoint > 0xFFFF ? 2 : 1;
            if (table[codePoint] != CharacterClass.CombiningMark)
            {
                offset += length;
                continue;
            }

            var runEnd = offset + length;
            while (runEnd < text.Length)
            {
                var next = context.CodePointAt(runEnd);
                if (table[next] != CharacterClass.CombiningMark)
                {
                    break;
                }

                runEnd += next > 0xFFFF ? 2 : 1;
            }

            AnalyzeRun(context, issues, TextSpan.FromBounds(offset, runEnd));
            offset = runEnd;
        }
    }

    private static void AnalyzeRun(AnalysisContext context, IssueCollector issues, TextSpan run)
    {
        var codePoints = context.GetCodePoints(run);

        if (!HasBase(context, run.Start))
        {
            issues.AddFragment(OrphanMark, IssueSeverity.Warning, run, codePoints,
                "Комбинируемый знак без основного символа: стоит в начале строки, после пробела или управляющего "
                + "символа и отображается отдельно или присоединяется к соседнему символу.");
        }

        var nonspacing = codePoints.Count(IsNonspacing);
        if (nonspacing > MaxNonspacingMarks)
        {
            issues.AddFragment(ExcessiveMarks, IssueSeverity.Warning, run, codePoints,
                string.Create(CultureInfo.InvariantCulture,
                    $"Подряд {nonspacing} несамостоятельных комбинируемых знаков: так выглядит искажённый текст (zalgo). ")
                + "В обычном тексте больше четырёх таких знаков подряд почти не встречается (UTS #39, раздел 5.4).");
            return;
        }

        var offset = run.Start;
        for (var index = 0; index < codePoints.Length;)
        {
            var count = 1;
            while (index + count < codePoints.Length && codePoints[index + count] == codePoints[index])
            {
                count++;
            }

            var length = (codePoints[index] > 0xFFFF ? 2 : 1) * count;
            if (count > 1 && IsNonspacing(codePoints[index]))
            {
                issues.AddCodePoint(RepeatedMark, IssueSeverity.Warning, new TextSpan(offset, length), codePoints[index], count,
                    "Один и тот же комбинируемый знак повторяется подряд: вероятно, опечатка или искажённый текст "
                    + "(UTS #39, раздел 5.4).");
            }

            offset += length;
            index += count;
        }
    }

    /// <summary>
    /// Проверяет, есть ли у знаков основа: перед ними (без учёта невидимых символов) стоит видимый символ
    /// или неразрывный пробел, а не начало текста, перенос строки, пробел, табуляция или управляющий символ.
    /// </summary>
    private static bool HasBase(AnalysisContext context, int offset)
    {
        var previous = context.FindCodePointBefore(offset, characterClass =>
            characterClass == CharacterClass.CombiningMark || AnalysisContext.IsIgnorable(characterClass));
        if (previous < 0)
        {
            return false;
        }

        return AnalysisContext.ClassOf(previous) switch
        {
            CharacterClass.Ordinary or CharacterClass.PrivateUse or CharacterClass.Unassigned
                or CharacterClass.ReplacementCharacter or CharacterClass.ObjectReplacementCharacter => true,
            CharacterClass.SpecialSpace => previous == 0x00A0,
            _ => false,
        };
    }

    private static bool IsNonspacing(int codePoint) =>
        CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
}
