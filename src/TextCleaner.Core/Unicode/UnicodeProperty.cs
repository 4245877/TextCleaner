namespace TextCleaner.Core.Unicode;

/// <summary>
/// Свойства Unicode, которые хранятся во встроенных справочных данных (<see cref="UnicodeReferenceData"/>).
/// </summary>
/// <remarks>
/// Общая категория (General_Category) здесь не хранится: её возвращает .NET
/// (<see cref="System.Globalization.CharUnicodeInfo"/>), версия Unicode в .NET 10 совпадает с версией данных.
/// </remarks>
[Flags]
internal enum UnicodeProperty
{
    None = 0,

    /// <summary>Default_Ignorable_Code_Point: символ не отображается, если программа его не поддерживает.</summary>
    DefaultIgnorableCodePoint = 1 << 0,

    /// <summary>White_Space: пробельный символ, включая переносы строк.</summary>
    WhiteSpace = 1 << 1,

    /// <summary>Bidi_Control: символ управления двунаправленным текстом.</summary>
    BidiControl = 1 << 2,

    /// <summary>Join_Control: ZWNJ (U+200C) и ZWJ (U+200D).</summary>
    JoinControl = 1 << 3,

    /// <summary>Variation_Selector: селектор варианта начертания.</summary>
    VariationSelector = 1 << 4,

    /// <summary>Noncharacter_Code_Point: несимвол, зарезервированный для внутреннего использования программ.</summary>
    NoncharacterCodePoint = 1 << 5,

    /// <summary>Prepended_Concatenation_Mark: видимый знак формата, который ставится перед числом (например, U+0600).</summary>
    PrependedConcatenationMark = 1 << 6,

    /// <summary>Regional_Indicator: буквы региональных индикаторов, из которых составляются флаги.</summary>
    RegionalIndicator = 1 << 7,

    /// <summary>Unified_Ideograph: унифицированный иероглиф CJK.</summary>
    UnifiedIdeograph = 1 << 8,

    /// <summary>Extended_Pictographic: пиктограмма, которая может входить в эмодзи-последовательность.</summary>
    ExtendedPictographic = 1 << 9,

    /// <summary>Emoji_Modifier: модификатор цвета кожи.</summary>
    EmojiModifier = 1 << 10,

    /// <summary>Emoji_Modifier_Base: эмодзи, к которому применяется модификатор цвета кожи.</summary>
    EmojiModifierBase = 1 << 11,

    /// <summary>Bidi_Class=R: буква письменности с направлением справа налево (иврит и др.).</summary>
    BidiRightToLeft = 1 << 12,

    /// <summary>Bidi_Class=AL: буква арабского письма и родственных письменностей.</summary>
    BidiArabicLetter = 1 << 13,

    /// <summary>NFC_Quick_Check=No: символ не встречается в тексте, нормализованном по NFC.</summary>
    NfcQuickCheckNo = 1 << 14,

    /// <summary>NFC_Quick_Check=Maybe: символ может соединиться с предыдущим при нормализации NFC.</summary>
    NfcQuickCheckMaybe = 1 << 15,
}
