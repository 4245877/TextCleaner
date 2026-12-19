using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>Слово текста.</summary>
/// <param name="Span">Фрагмент от первой буквы до последней.</param>
/// <param name="Traits">Объединённые признаки букв слова.</param>
/// <param name="LetterCount">Число букв; 0, если слова нет.</param>
internal readonly record struct Word(TextSpan Span, LetterTraits Traits, int LetterCount)
{
    /// <summary>В слове есть и латинские, и кириллические буквы.</summary>
    public bool IsMixed => (Traits & LetterTraits.Latin) != 0 && (Traits & LetterTraits.Cyrillic) != 0;

    /// <summary>Все буквы слова — латинские, похожие на кириллические.</summary>
    public bool IsLatinLookalike =>
        (Traits & ~(LetterTraits.Uppercase | LetterTraits.Lowercase)) == LetterTraits.LatinLookalike;
}
