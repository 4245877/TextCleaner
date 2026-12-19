using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Analysis.Statistics;
using TextCleaner.Core.Models;
using TextCleaner.Core.Rules;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Analysis;

/// <summary>
/// Анализирует текст: находит особенности Unicode (невидимые и управляющие символы, нестандартные пробелы,
/// переносы строк, нарушения UTF-16, фрагменты не в NFC и т. д.), защищённые фрагменты и вычисляет статистику.
/// </summary>
/// <remarks>
/// <para>
/// Анализ только читает текст: строка не изменяется, исправленный текст не формируется. Все позиции замечаний
/// отсчитываются от исходного текста. Результат детерминирован: один и тот же текст всегда даёт одинаковые
/// замечания в одинаковом порядке.
/// </para>
/// <para>
/// Экземпляр не хранит состояния между вызовами и может использоваться из нескольких потоков одновременно.
/// Для больших текстов анализ стоит выполнять в фоновом потоке и передавать токен отмены: он проверяется
/// регулярно на всех этапах.
/// </para>
/// </remarks>
public sealed class TextAnalyzer : ITextAnalyzer
{
    private readonly UnicodeReferenceData _data;
    private readonly IReadOnlyList<IIssueDetector> _detectors;

    /// <summary>Создаёт анализатор со всеми правилами из <see cref="AnalysisRuleCatalog"/>.</summary>
    public TextAnalyzer()
        : this(UnicodeReferenceData.Instance, AnalysisRuleCatalog.Detectors)
    {
    }

    /// <summary>Создаёт анализатор с указанными детекторами (для тестов отдельных правил).</summary>
    internal TextAnalyzer(UnicodeReferenceData data, IReadOnlyList<IIssueDetector> detectors)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(detectors);

        _data = data;
        _detectors = detectors;
    }

    /// <inheritdoc />
    public string UnicodeVersion => _data.Version;

    /// <inheritdoc />
    public TextAnalysisResult Analyze(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        var context = new AnalysisContext(text, _data, cancellationToken);
        var collector = new IssueCollector(context);
        foreach (var detector in _detectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            detector.Detect(context, collector);
        }

        var issues = collector.ToSortedArray();
        var statistics = TextStatisticsCalculator.Calculate(context, issues);
        return new TextAnalysisResult(text, issues, statistics, context.Normalization.Result, context.ProtectedSpans, _data.Version);
    }
}
