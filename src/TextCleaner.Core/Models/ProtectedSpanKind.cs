namespace TextCleaner.Core.Models;

/// <summary>
/// Тип защищённого фрагмента — содержимого, которое на следующих этапах нельзя изменять без особой осторожности.
/// </summary>
public enum ProtectedSpanKind
{
    /// <summary>Фрагмент кода в Markdown, ограниченный тремя и более обратными кавычками или тильдами.</summary>
    CodeBlock,

    /// <summary>Фрагмент кода в строке, заключённый в обратные кавычки: `код`.</summary>
    InlineCode,

    /// <summary>Адрес в Интернете: http(s)://…, ftp://…, www.…</summary>
    Url,

    /// <summary>Адрес электронной почты.</summary>
    Email,

    /// <summary>Идентификатор цифрового объекта (DOI), например 10.1000/182.</summary>
    Doi,

    /// <summary>Международный стандартный книжный номер (ISBN), явно обозначенный словом ISBN.</summary>
    Isbn,
}
