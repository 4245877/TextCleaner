using TextCleaner.Core.Models;

namespace TextCleaner.Core.Abstractions;

/// <summary>
/// Анализ текста без его изменения: замечания, статистика, защищённые фрагменты и итог проверки NFC.
/// </summary>
/// <remarks>
/// Интерфейс отделяет потребителей (модель представления главного окна) от реализации
/// <see cref="Analysis.TextAnalyzer"/>: в тестах интерфейса реализацию можно заменить, например чтобы
/// воспроизвести долгий или завершившийся ошибкой анализ.
/// </remarks>
public interface ITextAnalyzer
{
    /// <summary>Версия Unicode Character Database справочных данных анализатора, например «16.0.0».</summary>
    string UnicodeVersion { get; }

    /// <summary>Анализирует текст.</summary>
    /// <param name="text">Исходный текст; не изменяется.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Результат анализа; позиции замечаний отсчитываются от <paramref name="text"/>.</returns>
    /// <exception cref="OperationCanceledException">Анализ отменён.</exception>
    TextAnalysisResult Analyze(string text, CancellationToken cancellationToken = default);
}
