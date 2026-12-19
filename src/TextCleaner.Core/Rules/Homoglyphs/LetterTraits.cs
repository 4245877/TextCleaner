namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>
/// Признаки буквы, по которым распознаётся смешение алфавитов. Признаки букв слова, строки и текста объединяются.
/// </summary>
[Flags]
internal enum LetterTraits
{
    /// <summary>Не буква.</summary>
    None = 0,

    /// <summary>Латинская буква, у которой есть кириллическая буква того же начертания, например «c» (U+0063).</summary>
    LatinLookalike = 1 << 0,

    /// <summary>Латинская буква, не похожая ни на одну кириллическую, например «w».</summary>
    LatinOnly = 1 << 1,

    /// <summary>Кириллическая буква, у которой есть латинская буква того же начертания, например «с» (U+0441).</summary>
    CyrillicLookalike = 1 << 2,

    /// <summary>Кириллическая буква, не похожая ни на одну латинскую, например «ж».</summary>
    CyrillicOnly = 1 << 3,

    /// <summary>Буква другой письменности.</summary>
    OtherScript = 1 << 4,

    /// <summary>
    /// Буква, по которой узнаётся украинский текст: і, ї, є, ґ, а в кириллическом слове — и латинская «ï»:
    /// соответствующая ей «ї» есть только в украинском алфавите.
    /// </summary>
    Ukrainian = 1 << 5,

    /// <summary>Кириллическая буква, которой нет в украинском алфавите, например ы, э, ъ, ё.</summary>
    NotUkrainian = 1 << 6,

    /// <summary>Заглавная буква.</summary>
    Uppercase = 1 << 7,

    /// <summary>Строчная буква или буква без регистра.</summary>
    Lowercase = 1 << 8,

    /// <summary>Любая латинская буква.</summary>
    Latin = LatinLookalike | LatinOnly,

    /// <summary>Любая кириллическая буква.</summary>
    Cyrillic = CyrillicLookalike | CyrillicOnly,
}
