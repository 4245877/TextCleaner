using TextCleaner.Core.Models;

namespace TextCleaner.Core.Analysis.Characters;

/// <summary>
/// Несколько одинаковых особых символов, идущих в тексте подряд (или один символ).
/// </summary>
/// <param name="First">Первый символ последовательности.</param>
/// <param name="Count">Число символов.</param>
/// <param name="Span">Фрагмент, занимаемый последовательностью.</param>
internal readonly record struct CharacterRun(SpecialCharacter First, int Count, TextSpan Span)
{
    /// <summary>Кодовая точка символов последовательности.</summary>
    public int CodePoint => First.CodePoint;

    /// <summary>Класс символов последовательности.</summary>
    public CharacterClass Class => First.Class;
}
