using TextCleaner.Core.Profiles;

namespace TextCleaner.Core.Models;

/// <summary>
/// Результат технической очистки текста: обработанный текст, применённые правки и их статистика.
/// </summary>
/// <remarks>
/// Исходный текст не изменяется. Обработанный текст — это исходный текст с применёнными правками
/// <see cref="Edits"/>; по правкам сопоставляются позиции обоих текстов (<see cref="MapToResult"/>,
/// <see cref="MapToSource"/>).
/// </remarks>
public sealed class ProcessingResult
{
    internal ProcessingResult(
        TextAnalysisResult analysis,
        ProcessingProfileKind profile,
        string text,
        IReadOnlyList<TextEdit> edits,
        int removedCount,
        int replacedCount,
        int graphemeCount,
        int wordCount)
    {
        Analysis = analysis;
        Profile = profile;
        Text = text;
        Edits = edits;
        RemovedCount = removedCount;
        ReplacedCount = replacedCount;
        GraphemeCount = graphemeCount;
        WordCount = wordCount;
    }

    /// <summary>Анализ исходного текста, на основе которого выполнена обработка.</summary>
    public TextAnalysisResult Analysis { get; }

    /// <summary>Исходный текст (не изменяется).</summary>
    public string SourceText => Analysis.Text;

    /// <summary>Профиль обработки.</summary>
    public ProcessingProfileKind Profile { get; }

    /// <summary>Обработанный текст.</summary>
    public string Text { get; }

    /// <summary>Применённые правки, упорядоченные по положению в исходном тексте; правки не пересекаются.</summary>
    public IReadOnlyList<TextEdit> Edits { get; }

    /// <summary>Сколько кодовых точек удалено правками-удалениями.</summary>
    public int RemovedCount { get; }

    /// <summary>Сколько кодовых точек исходного текста заменено другими символами.</summary>
    public int ReplacedCount { get; }

    /// <summary>Число графем обработанного текста (правила подсчёта — как в статистике анализа).</summary>
    public int GraphemeCount { get; }

    /// <summary>Число слов обработанного текста (правила подсчёта — как в статистике анализа).</summary>
    public int WordCount { get; }

    /// <summary>Текст изменён хотя бы одной правкой.</summary>
    public bool IsChanged => Edits.Count > 0;

    /// <summary>
    /// Переводит смещение в исходном тексте в смещение в обработанном тексте. Смещение внутри заменённого
    /// фрагмента переводится в начало его замены.
    /// </summary>
    /// <param name="sourceOffset">Смещение от 0 до длины исходного текста включительно.</param>
    public int MapToResult(int sourceOffset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sourceOffset, SourceText.Length);

        return Map(sourceOffset, static edit => edit.SourceSpan, static edit => edit.ResultSpan);
    }

    /// <summary>
    /// Переводит смещение в обработанном тексте в смещение в исходном тексте. Смещение внутри замены
    /// переводится в начало заменённого фрагмента.
    /// </summary>
    /// <param name="resultOffset">Смещение от 0 до длины обработанного текста включительно.</param>
    public int MapToSource(int resultOffset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resultOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(resultOffset, Text.Length);

        return Map(resultOffset, static edit => edit.ResultSpan, static edit => edit.SourceSpan);
    }

    /// <summary>
    /// Карта смещений по правкам: между правками тексты совпадают и сдвинуты на суммарную разницу длин
    /// предыдущих правок. Правки упорядочены, поэтому нужная находится двоичным поиском.
    /// </summary>
    private int Map(int offset, Func<TextEdit, TextSpan> from, Func<TextEdit, TextSpan> to)
    {
        // Число правок, которые заканчиваются не позже смещения.
        var low = 0;
        var high = Edits.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (from(Edits[middle]).End <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low < Edits.Count && from(Edits[low]).Start < offset)
        {
            return to(Edits[low]).Start;
        }

        return low == 0 ? offset : offset - from(Edits[low - 1]).End + to(Edits[low - 1]).End;
    }
}
