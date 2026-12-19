using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>Буква слова вместе с её комбинируемыми знаками.</summary>
/// <param name="Span">Фрагмент текста.</param>
/// <param name="Traits">Признаки буквы.</param>
internal readonly record struct WordLetter(TextSpan Span, LetterTraits Traits)
{
    /// <summary>Буква латинская.</summary>
    public bool IsLatin => (Traits & LetterTraits.Latin) != 0;

    /// <summary>Буква заглавная.</summary>
    public bool IsUppercase => (Traits & LetterTraits.Uppercase) != 0;
}
