namespace TextCleaner.Core.Models;

/// <summary>
/// Причина, по которой соответствие форме NFC не удалось определить.
/// </summary>
public enum NormalizationUndeterminedReason
{
    /// <summary>Проверка выполнена; причины нет.</summary>
    None,

    /// <summary>
    /// Текст содержит некорректный UTF-16 (непарные суррогаты). Нормализация определена только для корректного
    /// текста Unicode; корректные части текста соответствуют NFC.
    /// </summary>
    InvalidUtf16,

    /// <summary>
    /// Нормализация недоступна в среде выполнения, например в режиме инвариантной глобализации .NET.
    /// </summary>
    NormalizationUnavailable,
}
