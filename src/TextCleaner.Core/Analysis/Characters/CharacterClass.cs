namespace TextCleaner.Core.Analysis.Characters;

/// <summary>
/// Основной класс кодовой точки для анализа.
/// </summary>
/// <remarks>
/// Каждая кодовая точка относится ровно к одному классу, даже если у неё несколько свойств Unicode
/// (например, U+200E — и Default_Ignorable_Code_Point, и Bidi_Control). Класс определяет, какое правило
/// сообщает о символе, поэтому один символ не порождает несколько одинаковых замечаний.
/// Порядок проверки свойств задан в <see cref="CharacterClassifier.Classify"/>.
/// </remarks>
internal enum CharacterClass : byte
{
    /// <summary>Обычный символ: буква, цифра, знак препинания, символ, эмодзи.</summary>
    Ordinary,

    /// <summary>Пробел U+0020.</summary>
    Space,

    /// <summary>Табуляция U+0009.</summary>
    Tab,

    /// <summary>LF U+000A.</summary>
    LineFeed,

    /// <summary>CR U+000D.</summary>
    CarriageReturn,

    /// <summary>NEL U+0085.</summary>
    NextLine,

    /// <summary>LS U+2028.</summary>
    LineSeparator,

    /// <summary>PS U+2029.</summary>
    ParagraphSeparator,

    /// <summary>Пробел категории Zs, кроме U+0020: U+00A0, U+1680, U+2000–U+200A, U+202F, U+205F, U+3000.</summary>
    SpecialSpace,

    /// <summary>Управляющий символ (Cc), кроме табуляции и переносов строк.</summary>
    Control,

    /// <summary>Символ управления направлением текста (Bidi_Control).</summary>
    BidiControl,

    /// <summary>Селектор варианта (Variation_Selector).</summary>
    VariationSelector,

    /// <summary>Теговый символ: U+E0001 и U+E0020–U+E007F.</summary>
    Tag,

    /// <summary>Прочий игнорируемый по умолчанию символ (Default_Ignorable_Code_Point).</summary>
    DefaultIgnorable,

    /// <summary>Символ форматирования (Cf), не игнорируемый по умолчанию и не являющийся видимым знаком перед числом.</summary>
    Format,

    /// <summary>Комбинируемый знак (Mn, Mc, Me).</summary>
    CombiningMark,

    /// <summary>Несимвол (Noncharacter_Code_Point).</summary>
    Noncharacter,

    /// <summary>Символ области частного использования (Co).</summary>
    PrivateUse,

    /// <summary>Неназначенная кодовая точка (Cn), не являющаяся несимволом.</summary>
    Unassigned,

    /// <summary>Символ замены U+FFFD.</summary>
    ReplacementCharacter,

    /// <summary>Символ замещения объекта U+FFFC.</summary>
    ObjectReplacementCharacter,

    /// <summary>Суррогатная кодовая единица UTF-16 (только в таблице классов; при разборе текста уточняется).</summary>
    Surrogate,

    /// <summary>Старший суррогат без следующего за ним младшего.</summary>
    UnpairedHighSurrogate,

    /// <summary>Младший суррогат без предшествующего старшего.</summary>
    UnpairedLowSurrogate,
}
