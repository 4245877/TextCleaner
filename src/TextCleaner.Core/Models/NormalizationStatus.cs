namespace TextCleaner.Core.Models;

/// <summary>
/// Результат проверки соответствия текста форме нормализации NFC.
/// </summary>
public enum NormalizationStatus
{
    /// <summary>Текст соответствует форме NFC.</summary>
    Normalized,

    /// <summary>Текст содержит хотя бы один фрагмент, не соответствующий форме NFC.</summary>
    NotNormalized,

    /// <summary>Проверку невозможно выполнить полностью; причина — в <see cref="NormalizationCheckResult.UndeterminedReason"/>.</summary>
    Undetermined,
}
