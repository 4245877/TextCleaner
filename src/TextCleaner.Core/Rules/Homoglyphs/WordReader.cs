using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>
/// Делит текст на слова для поиска смешанных алфавитов.
/// </summary>
/// <remarks>
/// Слово — подряд идущие буквы с их комбинируемыми знаками. Невидимые символы (например, U+00AD и U+200B) слово
/// не разделяют: очистка может их удалить, и деление на слова не должно от этого измениться. Дефис всегда разделяет
/// слова («IT-індустрія» — два слова). Апостроф соединяет части слова, только если до него уже есть кириллическая
/// буква: «п'ять» — одно слово, а в «Word'ом» кириллическое окончание отделено от иностранного названия.
/// </remarks>
internal static class WordReader
{
    /// <summary>Первый символ, который может быть невидимым в смысле <see cref="AnalysisContext.IsIgnorable"/>.</summary>
    private const char FirstIgnorable = '\u00AD';

    /// <summary>
    /// Читает слово, начинающееся со смещения; если там не буква, возвращает слово без букв.
    /// </summary>
    /// <param name="context">Данные анализа.</param>
    /// <param name="offset">Смещение начала слова.</param>
    /// <param name="letters">Список, в который добавляются буквы слова, или <see langword="null"/>.</param>
    public static Word Read(AnalysisContext context, int offset, List<WordLetter>? letters = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        var count = 0;
        var word = LetterTraits.None;
        var end = offset;
        for (var next = offset; next < context.Text.Length; next = SkipInsideWord(context, end, word))
        {
            var traits = ReadLetter(context, next, out var letterEnd);
            if (traits == LetterTraits.None)
            {
                break;
            }

            letters?.Add(new WordLetter(TextSpan.FromBounds(next, letterEnd), traits));
            word |= traits;
            count++;
            end = letterEnd;
        }

        // В слове без кириллицы «ï» — обычная латинская буква («naïve»), а не признак украинского текста.
        return new Word(
            TextSpan.FromBounds(offset, end),
            (word & LetterTraits.Cyrillic) == 0 ? word & ~LetterTraits.Ukrainian : word,
            count);
    }

    private static LetterTraits ReadLetter(AnalysisContext context, int offset, out int end)
    {
        var text = context.Text;
        var codePoint = context.CodePointAt(offset);
        end = offset + (codePoint > 0xFFFF ? 2 : 1);
        var traits = HomoglyphTable.GetTraits(codePoint);
        if (traits == LetterTraits.None)
        {
            return traits;
        }

        var marksEnd = end;
        while (marksEnd < text.Length && !IsPlain(text[marksEnd]))
        {
            var mark = context.CodePointAt(marksEnd);
            if (AnalysisContext.ClassOf(mark) != CharacterClass.CombiningMark)
            {
                break;
            }

            marksEnd += mark > 0xFFFF ? 2 : 1;
        }

        if (marksEnd == end)
        {
            return traits;
        }

        end = marksEnd;
        return HomoglyphTable.GetLetterTraits(text[offset..end]);
    }

    /// <summary>
    /// Пропускает после буквы невидимые символы, отделённые ими знаки и один апостроф внутри слова. Возвращает
    /// смещение символа, который продолжает слово, если он окажется буквой.
    /// </summary>
    private static int SkipInsideWord(AnalysisContext context, int offset, LetterTraits word)
    {
        var next = SkipIgnorable(context, offset);
        return next < context.Text.Length
            && context.Text[next] is '\'' or '\u2019' or HomoglyphTable.ModifierApostrophe
            && (word & LetterTraits.Cyrillic) != 0
                ? SkipIgnorable(context, next + 1)
                : next;
    }

    private static int SkipIgnorable(AnalysisContext context, int offset)
    {
        var text = context.Text;
        while (offset < text.Length && !IsPlain(text[offset]))
        {
            var codePoint = context.CodePointAt(offset);
            var characterClass = AnalysisContext.ClassOf(codePoint);
            if (characterClass != CharacterClass.CombiningMark && !AnalysisContext.IsIgnorable(characterClass))
            {
                break;
            }

            offset += codePoint > 0xFFFF ? 2 : 1;
        }

        return offset;
    }

    /// <summary>
    /// Быстрая проверка самых частых символов: до U+00AD и среди греческих и основных кириллических букв
    /// (U+0370–U+0482) нет ни комбинируемых знаков, ни невидимых символов.
    /// </summary>
    private static bool IsPlain(char character) => character is < FirstIgnorable or (>= '\u0370' and < '\u0483');
}
