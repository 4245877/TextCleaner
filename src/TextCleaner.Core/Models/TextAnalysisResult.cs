namespace TextCleaner.Core.Models;

/// <summary>
/// Результат анализа текста: диагностические замечания, статистика, защищённые фрагменты и итог проверки NFC.
/// </summary>
/// <remarks>
/// Результат неизменяем и полностью определяется исходным текстом: повторный анализ того же текста
/// даёт те же замечания в том же порядке.
/// </remarks>
public sealed class TextAnalysisResult
{
    internal TextAnalysisResult(
        string text,
        IReadOnlyList<AnalysisIssue> issues,
        TextStatistics statistics,
        NormalizationCheckResult normalization,
        IReadOnlyList<ProtectedSpan> protectedSpans,
        string unicodeVersion)
    {
        Text = text;
        Issues = issues;
        Statistics = statistics;
        Normalization = normalization;
        ProtectedSpans = protectedSpans;
        UnicodeVersion = unicodeVersion;
    }

    /// <summary>Проанализированный текст (тот же экземпляр строки, что был передан анализатору).</summary>
    public string Text { get; }

    /// <summary>
    /// Замечания, упорядоченные по начальному смещению, затем по убыванию длины, затем по идентификатору правила.
    /// </summary>
    public IReadOnlyList<AnalysisIssue> Issues { get; }

    /// <summary>Статистика текста.</summary>
    public TextStatistics Statistics { get; }

    /// <summary>Итог проверки соответствия форме NFC.</summary>
    public NormalizationCheckResult Normalization { get; }

    /// <summary>Защищённые фрагменты, упорядоченные по положению; фрагменты не пересекаются.</summary>
    public IReadOnlyList<ProtectedSpan> ProtectedSpans { get; }

    /// <summary>Версия Unicode Character Database встроенных справочных данных, например «16.0.0».</summary>
    public string UnicodeVersion { get; }
}
