namespace TextCleaner.Desktop.ViewModels;

/// <summary>
/// Итог последней вставки или копирования, о котором нужно сообщить пользователю.
/// Удачная вставка сообщения не требует: текст появляется в поле.
/// </summary>
public enum ClipboardStatus
{
    /// <summary>Сообщать не о чем: вставки и копирования не было или текст с тех пор изменился.</summary>
    None,

    /// <summary>В буфере обмена нет текста, вставлять нечего.</summary>
    NothingToPaste,

    /// <summary>Вставить не удалось: буфер обмена недоступен.</summary>
    PasteFailed,

    /// <summary>Текст не вставлен: поле не может показать такую длинную строку без зависания.</summary>
    LineTooLong,

    /// <summary>Обработанный текст скопирован в буфер обмена.</summary>
    Copied,

    /// <summary>Скопировать не удалось: буфер обмена недоступен.</summary>
    CopyFailed,
}
