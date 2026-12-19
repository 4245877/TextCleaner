using System.Globalization;
using System.Text;
using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Statistics;
using TextCleaner.Core.Models;
using TextCleaner.Core.Profiles;
using TextCleaner.Core.Rules.InvisibleCharacters;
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
/// (<see cref="GapCleaner"/>), нормализация NFC фрагментов, найденных анализом. Правки, которые пересекают
/// защищённый фрагмент (ссылку, адрес почты, DOI, ISBN, код) или примыкают к нему, не применяются.
/// Если правки пересекаются, остаётся правка промежутка: её результат уже в форме NFC.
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
        var gapEdits = GapCleaner.FindEdits(analysis.Text, analysis.ProtectedSpans, UnicodeReferenceData.Instance, isStandard, cancellationToken);
        var normalizationEdits = FindNormalizationEdits(analysis, cancellationToken);

        // Обе последовательности упорядочены и внутри себя не пересекаются; правка NFC, пересекающая правку
        // промежутка (например, U+2000, который заменяется обычным пробелом), отбрасывается.
        var result = new List<PlannedEdit>(gapEdits.Count + normalizationEdits.Count);
        var next = 0;
        foreach (var edit in normalizationEdits)
        {
            while (next < gapEdits.Count && gapEdits[next].Span.End <= edit.Span.Start)
            {
                result.Add(gapEdits[next++]);
            }

            if (next < gapEdits.Count && gapEdits[next].Span.Start < edit.Span.End)
            {
                continue;
            }

            result.Add(edit);
        }

        result.AddRange(gapEdits.Skip(next));
        return result;
    }

    /// <summary>
    /// Правки NFC для фрагментов, которые нашёл анализ (правило normalization.not-nfc). Фрагмент нормализуется
    /// по частям между символами промежутков (пробелами, U+200B, U+00AD): эти символы ни с чем не соединяются
    /// при нормализации, поэтому результат тот же, а правка промежутка (например, замена U+2000 обычным пробелом)
    /// не мешает нормализовать соседние буквы в том же проходе.
    /// </summary>
    private static List<PlannedEdit> FindNormalizationEdits(TextAnalysisResult analysis, CancellationToken cancellationToken)
    {
        var text = analysis.Text;
        var result = new List<PlannedEdit>();
        foreach (var issue in analysis.Issues)
        {
            if (!string.Equals(issue.RuleId, NormalizationDetector.NotNfc.Id, StringComparison.Ordinal))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            for (var start = issue.Span.Start; start < issue.Span.End;)
            {
                var end = start + 1;
                if (!GapCleaner.IsGapCharacter(text[start]))
                {
                    while (end < issue.Span.End && !GapCleaner.IsGapCharacter(text[end]))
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
