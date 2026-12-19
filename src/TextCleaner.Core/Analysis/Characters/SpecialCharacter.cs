namespace TextCleaner.Core.Analysis.Characters;

/// <summary>
/// Вхождение в текст кодовой точки, класс которой интересен правилам анализа.
/// </summary>
/// <param name="Offset">Смещение в UTF-16.</param>
/// <param name="Length">Длина в UTF-16: 2 для суррогатной пары, иначе 1.</param>
/// <param name="CodePoint">Кодовая точка; для непарного суррогата — значение кодовой единицы (D800–DFFF).</param>
/// <param name="Class">Класс кодовой точки.</param>
internal readonly record struct SpecialCharacter(int Offset, int Length, int CodePoint, CharacterClass Class)
{
    /// <summary>Смещение первой кодовой единицы после символа.</summary>
    public int End => Offset + Length;
}
