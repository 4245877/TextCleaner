namespace TextCleaner.Core.Models;

/// <summary>
/// Итог проверки текста на соответствие форме нормализации NFC.
/// </summary>
/// <param name="Status">Результат проверки.</param>
/// <param name="UndeterminedReason">Причина, если результат — <see cref="NormalizationStatus.Undetermined"/>.</param>
/// <param name="NonNormalizedFragmentCount">Число найденных фрагментов, не соответствующих NFC.</param>
public sealed record NormalizationCheckResult(
    NormalizationStatus Status,
    NormalizationUndeterminedReason UndeterminedReason,
    int NonNormalizedFragmentCount);
