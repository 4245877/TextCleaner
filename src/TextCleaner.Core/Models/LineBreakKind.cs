namespace TextCleaner.Core.Models;

/// <summary>
/// Вариант переноса строки.
/// </summary>
public enum LineBreakKind
{
    /// <summary>CR LF (U+000D U+000A) — перенос строки Windows; считается одним переносом.</summary>
    CarriageReturnLineFeed,

    /// <summary>LF (U+000A) — перенос строки Unix, Linux, macOS.</summary>
    LineFeed,

    /// <summary>CR (U+000D) без следующего LF — перенос строки классической Mac OS.</summary>
    CarriageReturn,

    /// <summary>NEL (U+0085, NEXT LINE) — перенос строки из наборов символов EBCDIC.</summary>
    NextLine,

    /// <summary>LS (U+2028, LINE SEPARATOR) — разделитель строк Unicode.</summary>
    LineSeparator,

    /// <summary>PS (U+2029, PARAGRAPH SEPARATOR) — разделитель абзацев Unicode.</summary>
    ParagraphSeparator,
}
