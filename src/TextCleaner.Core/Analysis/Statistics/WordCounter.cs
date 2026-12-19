using System.Globalization;
using TextCleaner.Core.Analysis.Characters;

namespace TextCleaner.Core.Analysis.Statistics;

/// <summary>
/// Подсчёт слов по правилам из docs/UNICODE-RULES.md (раздел «Статистика»).
/// </summary>
/// <remarks>
/// <para>
/// Слово — непрерывная последовательность букв (категории L*), цифр (N*) и комбинируемых знаков (M*), в которой
/// есть хотя бы одна буква. Внутри слова допускаются одиночные апострофы (', ’, ʼ, ‘, `, ´), дефисы (-, ‐, ‑)
/// и соединительные знаки (категория Pc, например «_»), если с обеих сторон от них буквы или цифры.
/// Невидимые символы (игнорируемые по умолчанию, кроме ZWSP, и символы форматирования) слово не прерывают.
/// Все остальные символы — пробелы, знаки препинания, символы, эмодзи, ZWSP, управляющие символы,
/// непарные суррогаты — разделяют слова.
/// </para>
/// <para>
/// Правила не повторяют алгоритм границ слов UAX #29 и подсчёт слов Microsoft Word: например, «т. е.» —
/// два слова, а число «2026» словом не считается.
/// </para>
/// </remarks>
internal static class WordCounter
{
    private const int CancellationCheckInterval = 1 << 16;

    private enum Kind
    {
        Separator,
        Letter,
        Digit,
        Mark,
        Joiner,
        Transparent,
    }

    /// <summary>Подсчитывает слова в тексте.</summary>
    public static int Count(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        var count = 0;
        var inWord = false;
        var hasLetter = false;
        var pendingJoiner = false;
        var untilCancellationCheck = CancellationCheckInterval;

        for (var offset = 0; offset < text.Length;)
        {
            if (--untilCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            int codePoint = text[offset];
            if (char.IsHighSurrogate(text[offset]) && offset + 1 < text.Length && char.IsLowSurrogate(text[offset + 1]))
            {
                codePoint = char.ConvertToUtf32(text[offset], text[offset + 1]);
                offset += 2;
            }
            else
            {
                offset++;
            }

            switch (Classify(codePoint))
            {
                case Kind.Letter:
                    inWord = true;
                    hasLetter = true;
                    pendingJoiner = false;
                    break;
                case Kind.Digit:
                    inWord = true;
                    pendingJoiner = false;
                    break;
                case Kind.Mark:
                    if (pendingJoiner)
                    {
                        // Знак после апострофа или дефиса не продолжает слово.
                        count += hasLetter ? 1 : 0;
                        inWord = hasLetter = pendingJoiner = false;
                    }

                    break;
                case Kind.Joiner:
                    if (inWord && !pendingJoiner)
                    {
                        pendingJoiner = true;
                    }
                    else if (inWord)
                    {
                        count += hasLetter ? 1 : 0;
                        inWord = hasLetter = pendingJoiner = false;
                    }

                    break;
                case Kind.Transparent:
                    break;
                default:
                    if (inWord)
                    {
                        count += hasLetter ? 1 : 0;
                        inWord = hasLetter = pendingJoiner = false;
                    }

                    break;
            }
        }

        return inWord && hasLetter ? count + 1 : count;
    }

    private static Kind Classify(int codePoint)
    {
        if (codePoint < 0x80)
        {
            return codePoint switch
            {
                >= 'a' and <= 'z' or >= 'A' and <= 'Z' => Kind.Letter,
                >= '0' and <= '9' => Kind.Digit,
                '\'' or '-' or '_' or '`' => Kind.Joiner,
                _ => Kind.Separator,
            };
        }

        switch (CharacterClassifier.Table[codePoint])
        {
            case CharacterClass.Ordinary:
                break;
            case CharacterClass.CombiningMark:
                return Kind.Mark;
            case CharacterClass.DefaultIgnorable:
                return codePoint == 0x200B ? Kind.Separator : Kind.Transparent;
            case CharacterClass.VariationSelector or CharacterClass.Tag or CharacterClass.BidiControl or CharacterClass.Format:
                return Kind.Transparent;
            default:
                return Kind.Separator;
        }

        if (codePoint is 0x2019 or 0x02BC or 0x2018 or 0x00B4 or 0x2010 or 0x2011)
        {
            return Kind.Joiner;
        }

        return CharUnicodeInfo.GetUnicodeCategory(codePoint) switch
        {
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter => Kind.Letter,
            UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => Kind.Digit,
            UnicodeCategory.ConnectorPunctuation => Kind.Joiner,
            _ => Kind.Separator,
        };
    }
}
