using System.Globalization;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Analysis.Characters;

/// <summary>
/// Определяет основной класс кодовой точки (<see cref="CharacterClass"/>).
/// </summary>
internal static class CharacterClassifier
{
    private static readonly Lazy<CodePointTable<CharacterClass>> LazyTable = new(BuildTable);

    /// <summary>
    /// Таблица классов всех кодовых точек; строится один раз (несколько десятков миллисекунд) при первом обращении.
    /// </summary>
    public static CodePointTable<CharacterClass> Table => LazyTable.Value;

    /// <summary>
    /// Определяет класс кодовой точки. Свойства проверяются в фиксированном порядке: сначала конкретные
    /// (переносы строк, Bidi_Control, Cc, Variation_Selector, теги), затем общие (Default_Ignorable_Code_Point,
    /// категории Zs, Cf, Co, Cn, M*). Первое совпадение определяет класс.
    /// </summary>
    public static CharacterClass Classify(int codePoint, UnicodeReferenceData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        switch (codePoint)
        {
            case >= 0xD800 and <= 0xDFFF:
                return CharacterClass.Surrogate;
            case ' ':
                return CharacterClass.Space;
            case '\t':
                return CharacterClass.Tab;
            case '\n':
                return CharacterClass.LineFeed;
            case '\r':
                return CharacterClass.CarriageReturn;
            case 0x0085:
                return CharacterClass.NextLine;
            case 0x2028:
                return CharacterClass.LineSeparator;
            case 0x2029:
                return CharacterClass.ParagraphSeparator;
            case 0xFFFC:
                return CharacterClass.ObjectReplacementCharacter;
            case 0xFFFD:
                return CharacterClass.ReplacementCharacter;
        }

        var properties = data.GetProperties(codePoint);
        var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);

        if ((properties & UnicodeProperty.BidiControl) != 0)
        {
            return CharacterClass.BidiControl;
        }

        if (category == UnicodeCategory.Control)
        {
            return CharacterClass.Control;
        }

        if ((properties & UnicodeProperty.VariationSelector) != 0)
        {
            return CharacterClass.VariationSelector;
        }

        if (codePoint is 0xE0001 or (>= 0xE0020 and <= 0xE007F))
        {
            return CharacterClass.Tag;
        }

        if ((properties & UnicodeProperty.DefaultIgnorableCodePoint) != 0)
        {
            return CharacterClass.DefaultIgnorable;
        }

        if ((properties & UnicodeProperty.NoncharacterCodePoint) != 0)
        {
            return CharacterClass.Noncharacter;
        }

        return category switch
        {
            UnicodeCategory.SpaceSeparator => CharacterClass.SpecialSpace,
            UnicodeCategory.Format when (properties & UnicodeProperty.PrependedConcatenationMark) == 0 => CharacterClass.Format,
            UnicodeCategory.PrivateUse => CharacterClass.PrivateUse,
            UnicodeCategory.OtherNotAssigned => CharacterClass.Unassigned,
            UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
                => CharacterClass.CombiningMark,
            _ => CharacterClass.Ordinary,
        };
    }

    private static CodePointTable<CharacterClass> BuildTable()
    {
        var data = UnicodeReferenceData.Instance;
        var builder = new CodePointTable<CharacterClass>.Builder();
        for (var codePoint = 0; codePoint < CodePointTable<CharacterClass>.CodeSpaceSize; codePoint++)
        {
            var characterClass = Classify(codePoint, data);
            if (characterClass != CharacterClass.Ordinary)
            {
                builder.Set(codePoint, characterClass);
            }
        }

        return builder.Build();
    }
}
