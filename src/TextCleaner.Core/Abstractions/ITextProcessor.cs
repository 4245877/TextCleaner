using TextCleaner.Core.Models;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Core.Abstractions;

/// <summary>
/// Техническая очистка текста по профилю обработки на основе результата анализа.
/// </summary>
/// <remarks>
/// Граница между ядром и приложением, как и <see cref="ITextAnalyzer"/>: модель представления главного окна
/// работает с интерфейсом, а реализация (<see cref="Pipeline.TextProcessor"/>) создаётся в корне композиции.
/// </remarks>
public interface ITextProcessor
{
    /// <summary>Применяет к проанализированному тексту исправления, разрешённые профилем.</summary>
    /// <param name="analysis">Результат анализа исходного текста; текст не изменяется.</param>
    /// <param name="profile">Профиль обработки.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Обработанный текст, применённые правки и их статистика.</returns>
    /// <exception cref="NotSupportedException">Профиль ещё не реализован.</exception>
    /// <exception cref="OperationCanceledException">Обработка отменена.</exception>
    ProcessingResult Process(TextAnalysisResult analysis, ProcessingProfileKind profile, CancellationToken cancellationToken = default);
}
