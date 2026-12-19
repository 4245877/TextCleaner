using System.Globalization;

namespace TextCleaner.Core.Models;

/// <summary>
/// Фрагмент исходного текста: начальное смещение и длина в кодовых единицах UTF-16.
/// </summary>
/// <remarks>
/// Смещения совпадают с индексами символов <see cref="string"/> и со смещениями (offset) документа AvalonEdit,
/// поэтому фрагмент можно выделить или подсветить в редакторе без пересчёта.
/// </remarks>
public readonly record struct TextSpan
{
    /// <summary>Создаёт фрагмент.</summary>
    /// <param name="start">Начальное смещение, начиная с 0.</param>
    /// <param name="length">Длина в кодовых единицах UTF-16.</param>
    public TextSpan(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        Start = start;
        Length = length;
    }

    /// <summary>Начальное смещение в кодовых единицах UTF-16, начиная с 0.</summary>
    public int Start { get; }

    /// <summary>Длина в кодовых единицах UTF-16.</summary>
    public int Length { get; }

    /// <summary>Смещение первой кодовой единицы после фрагмента.</summary>
    public int End => Start + Length;

    /// <summary>Создаёт фрагмент по начальному и конечному (не включаемому) смещению.</summary>
    public static TextSpan FromBounds(int start, int end) => new(start, end - start);

    /// <summary>Проверяет, пересекаются ли фрагменты хотя бы одной кодовой единицей.</summary>
    public bool OverlapsWith(TextSpan other) => Start < other.End && other.Start < End;

    /// <summary>Проверяет, содержит ли фрагмент другой фрагмент целиком.</summary>
    public bool Contains(TextSpan other) => other.Start >= Start && other.End <= End;

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[{Start}..{End})");
}
