using System.Globalization;
using System.Text;
using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Statistics;
using TextCleaner.Core.Models;
using TextCleaner.Core.Profiles;
using TextCleaner.Core.Rules.Homoglyphs;
using TextCleaner.Core.Rules.InvisibleCharacters;
using TextCleaner.Core.Rules.Typography;
using TextCleaner.Core.Rules.UnicodeNormalization;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Pipeline;

/// <summary>
/// Техническая очистка текста: применяет к исходному тексту исправления, разрешённые профилем,
/// и формирует обработанный текст, список правок и их статистику.
/// </summary>
/// <remarks>
/// <para>
/// Порядок: удаление начальной метки порядка байтов, правки промежутков между видимыми символами
/// (<see cref="GapCleaner"/>), в стандартном профиле — замена латинских букв в кириллических словах и презентационных
/// форм тире, которые анализ признал однозначными, затем нормализация NFC фрагментов, найденных анализом. Правки,
/// которые пересекают защищённый фрагмент (ссылку, адрес почты, DOI, ISBN, код) или могут повлиять на его
/// распознавание, не применяются. Правки не пересекаются: части текста, которые уже меняет другая правка, NFC пропускает.
/// </para>
/// <para>
/// Все правки задаются в координатах исходного текста и применяются за один проход. Обработка идемпотентна:
/// повторная обработка результата тем же профилем ничего не меняет. Экземпляр не хранит состояния между
/// вызовами и может использоваться из нескольких потоков одновременно.
/// </para>
/// </remarks>
public sealed class TextProcessor : ITextProcessor
{
    private const int CancellationCheckInterval = 1 << 12;

    private readonly TextAnalyzer _analyzer = new();

    /// <summary>Анализирует и обрабатывает текст.</summary>
    /// <param name="text">Исходный текст; не изменяется.</param>
    /// <param name="profile">Профиль обработки: <see cref="ProcessingProfileKind.Safe"/> или <see cref="ProcessingProfileKind.Standard"/>.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <exception cref="NotSupportedException">Профиль ещё не реализован.</exception>
    public ProcessingResult Process(string text, ProcessingProfileKind profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        EnsureSupported(profile);

        return Process(_analyzer.Analyze(text, cancellationToken), profile, cancellationToken);
    }

    /// <inheritdoc />
    public ProcessingResult Process(TextAnalysisResult analysis, ProcessingProfileKind profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        EnsureSupported(profile);
        cancellationToken.ThrowIfCancellationRequested();

        var text = analysis.Text;
        var edits = new List<PlannedEdit>();
        var content = analysis;
        var shift = 0;
        if (ByteOrderMark.IsAtStart(text))
        {
            edits.Add(new PlannedEdit(new TextSpan(0, 1), string.Empty, InvisibleCharacterDetector.ByteOrderMark.Id));

            // Метка порядка байтов — признак кодировки, а не часть содержания: остальной текст анализируется
            // и обрабатывается так, будто метки нет, то есть так же, как при повторной обработке результата.
            // Иначе метка была бы соседом первого символа: например, мешала бы удалить U+200B в начале текста
            // или вошла бы во фрагмент нормализации вместе с комбинируемыми знаками после неё.
            content = _analyzer.Analyze(text[1..], cancellationToken);
            shift = 1;
        }

        foreach (var edit in PlanContentEdits(content, profile == ProcessingProfileKind.Standard, cancellationToken))
        {
            edits.Add(shift == 0 ? edit : edit with { Span = new TextSpan(edit.Span.Start + shift, edit.Span.Length) });
        }

        return Apply(analysis, profile, edits, cancellationToken);
    }

    private static void EnsureSupported(ProcessingProfileKind profile)
    {
        if (profile is not (ProcessingProfileKind.Safe or ProcessingProfileKind.Standard))
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture, $"Профиль обработки {profile} ещё не реализован."));
        }
    }

    /// <summary>Правки текста без начальной метки порядка байтов, упорядоченные по положению.</summary>
    private static List<PlannedEdit> PlanContentEdits(TextAnalysisResult analysis, bool isStandard, CancellationToken cancellationToken)
    {
        var edits = GapCleaner.FindEdits(analysis.Text, analysis.ProtectedSpans, UnicodeReferenceData.Instance, isStandard, cancellationToken);
        if (isStandard)
        {
            edits.AddRange(FindReplacementEdits(analysis, cancellationToken));
            SortByPosition(edits);
        }

        edits.AddRange(FindNormalizationEdits(analysis, edits, cancellationToken));
        SortByPosition(edits);
        return edits;
    }

    /// <summary>Упорядочивает правки. Правки не пересекаются, поэтому их начала различны и порядок однозначен.</summary>
    private static void SortByPosition(List<PlannedEdit> edits) =>
        edits.Sort(static (left, right) => left.Span.Start.CompareTo(right.Span.Start));

    /// <summary>
    /// Замены символов по замечаниям, в которых анализ признал замену однозначной: латинских букв в кириллических
    /// словах (homoglyph.latin-in-cyrillic) и презентационных форм тире (typography.presentation-dash).
    /// </summary>
    private static List<PlannedEdit> FindReplacementEdits(TextAnalysisResult analysis, CancellationToken cancellationToken)
    {
        var text = analysis.Text;
        var result = new List<PlannedEdit>();
        foreach (var issue in analysis.Issues)
        {
            string? replacement = null;
            if (string.Equals(issue.RuleId, HomoglyphDetector.LatinInCyrillic.Id, StringComparison.Ordinal))
            {
                // Буква остаётся буквой, поэтому замена рядом с защищённым фрагментом на его распознавание не влияет.
                if (issue.ProtectedSpan is null)
                {
                    replacement = HomoglyphTable.ToCyrillic(text.Substring(issue.Span.Start, issue.Span.Length));
                }
            }
            else if (string.Equals(issue.RuleId, DashDetector.PresentationDash.Id, StringComparison.Ordinal)
                && CanReplaceDash(analysis, issue.Span))
            {
                replacement = new string(DashDetector.GetStandardForm(text[issue.Span.Start])!.Value, issue.Span.Length);
            }

            if (replacement is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                result.Add(new PlannedEdit(issue.Span, replacement, issue.RuleId));
            }
        }

        return result;
    }

    /// <summary>
    /// Тире можно заменить, если это не изменит распознавание соседнего защищённого фрагмента: дефис может продолжить
    /// адрес почты или помешать распознать «www.».
    /// </summary>
    private static bool CanReplaceDash(TextAnalysisResult analysis, TextSpan span) =>
        !ProtectedSpanLookup.OverlapsOrTouches(analysis.ProtectedSpans, span)
        && !ProtectedSpanLookup.FollowsEmailAddress(analysis.Text, analysis.ProtectedSpans, span.Start);

    /// <summary>
    /// Правки NFC для фрагментов, которые нашёл анализ (правило normalization.not-nfc). Фрагмент нормализуется
    /// по частям между символами промежутков (пробелами, U+200B, U+00AD): эти символы ни с чем не соединяются
    /// при нормализации, поэтому результат тот же. Части, которые уже меняют правки <paramref name="edits"/>
    /// (например, U+2000 заменяется обычным пробелом, а «i» с U+0308 — буквой «ї»), пропускаются: их замены уже
    /// в форме NFC, а остаток фрагмента нормализуется в том же проходе.
    /// </summary>
    private static List<PlannedEdit> FindNormalizationEdits(
        TextAnalysisResult analysis,
        List<PlannedEdit> edits,
        CancellationToken cancellationToken)
    {
        var text = analysis.Text;
        var result = new List<PlannedEdit>();
        var next = 0;
        foreach (var issue in analysis.Issues)
        {
            if (!string.Equals(issue.RuleId, NormalizationDetector.NotNfc.Id, StringComparison.Ordinal))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            for (var start = issue.Span.Start; start < issue.Span.End;)
            {
                while (next < edits.Count && edits[next].Span.End <= start)
                {
                    next++;
                }

                if (next < edits.Count && edits[next].Span.Start <= start)
                {
                    start = edits[next].Span.End;
                    continue;
                }

                var limit = next < edits.Count ? Math.Min(issue.Span.End, edits[next].Span.Start) : issue.Span.End;
                var end = start + 1;
                if (!GapCleaner.IsGapCharacter(text[start]))
                {
                    while (end < limit && !GapCleaner.IsGapCharacter(text[end]))
                    {
                        end++;
                    }
                }

                AddNormalization(analysis, TextSpan.FromBounds(start, end), result);
                start = end;
            }
        }

        return result;
    }

    /// <summary>
    /// Добавляет правку NFC части фрагмента. Не применяется к части у защищённого фрагмента, к совместимым иероглифам
    /// CJK (нормализация заменяет их унифицированными иероглифами другого начертания) и там, где нормализация дала бы
    /// обратную кавычку (U+1FEF → U+0060): обратная кавычка — разметка кода Markdown.
    /// </summary>
    private static void AddNormalization(TextAnalysisResult analysis, TextSpan span, List<PlannedEdit> edits)
    {
        if (ProtectedSpanLookup.OverlapsOrTouches(analysis.ProtectedSpans, span))
        {
            return;
        }

        var fragment = analysis.Text.Substring(span.Start, span.Length);
        if (ContainsCompatibilityIdeograph(fragment))
        {
            return;
        }

        var normalized = fragment.Normalize(NormalizationForm.FormC);
        if (!string.Equals(normalized, fragment, StringComparison.Ordinal) && !normalized.Contains('`', StringComparison.Ordinal))
        {
            edits.Add(new PlannedEdit(span, normalized, NormalizationDetector.NotNfc.Id));
        }
    }

    private static bool ContainsCompatibilityIdeograph(string fragment)
    {
        foreach (var rune in fragment.EnumerateRunes())
        {
            if (rune.Value is (>= 0xF900 and <= 0xFAFF) or (>= 0x2F800 and <= 0x2FA1F))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Применяет упорядоченные непересекающиеся правки за один проход и вычисляет их положение в результате.</summary>
    private static ProcessingResult Apply(
        TextAnalysisResult analysis,
        ProcessingProfileKind profile,
        List<PlannedEdit> planned,
        CancellationToken cancellationToken)
    {
        var source = analysis.Text;
        var builder = new StringBuilder(source.Length);
        var edits = new TextEdit[planned.Count];
        var copied = 0;
        var removed = 0;
        var replaced = 0;
        for (var index = 0; index < planned.Count; index++)
        {
            if (index % CancellationCheckInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var edit = planned[index];
            builder.Append(source, copied, edit.Span.Start - copied);
            var resultStart = builder.Length;
            builder.Append(edit.Replacement);
            edits[index] = new TextEdit(edit.RuleId, edit.Span, edit.Replacement, new TextSpan(resultStart, edit.Replacement.Length));
            copied = edit.Span.End;

            var codePoints = CountCodePoints(source.AsSpan(edit.Span.Start, edit.Span.Length));
            if (edit.Replacement.Length == 0)
            {
                removed += codePoints;
            }
            else
            {
                replaced += codePoints;
            }
        }

        string text;
        if (planned.Count == 0)
        {
            text = source;
        }
        else
        {
            builder.Append(source, copied, source.Length - copied);
            text = builder.ToString();
        }

        return new ProcessingResult(
            analysis,
            profile,
            text,
            edits,
            removed,
            replaced,
            TextStatisticsCalculator.CountGraphemes(text, cancellationToken),
            WordCounter.Count(text, cancellationToken));
    }

    private static int CountCodePoints(ReadOnlySpan<char> span)
    {
        var count = 0;
        for (var index = 0; index < span.Length; index++)
        {
            if (!(char.IsLowSurrogate(span[index]) && index > 0 && char.IsHighSurrogate(span[index - 1])))
            {
                count++;
            }
        }

        return count;
    }
}
