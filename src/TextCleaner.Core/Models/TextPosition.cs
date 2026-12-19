using System.Globalization;

namespace TextCleaner.Core.Models;

/// <summary>
/// Номер строки и столбца в исходном тексте, оба начиная с 1.
/// </summary>
/// <remarks>
/// <para>
/// Строки разделяются только переносами CR, LF и CRLF; CRLF считается одним переносом.
/// Символы NEL (U+0085), LS (U+2028) и PS (U+2029) распознаются и учитываются в статистике,
/// но новую строку не начинают — так же, как в редакторе AvalonEdit, Блокноте Windows и VS Code.
/// </para>
/// <para>
/// Столбец — номер кодовой единицы UTF-16 от начала строки, начиная с 1. Символ за пределами
/// Basic Multilingual Plane (например, эмодзи) занимает два столбца, табуляция — один.
/// Такая нумерация совпадает с <c>TextLocation</c> в AvalonEdit.
/// </para>
/// </remarks>
public readonly record struct TextPosition
{
    /// <summary>Создаёт позицию.</summary>
    /// <param name="line">Номер строки, начиная с 1.</param>
    /// <param name="column">Номер столбца, начиная с 1.</param>
    public TextPosition(int line, int column)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(line, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);

        Line = line;
        Column = column;
    }

    /// <summary>Номер строки, начиная с 1.</summary>
    public int Line { get; }

    /// <summary>Номер столбца (кодовой единицы UTF-16 в строке), начиная с 1.</summary>
    public int Column { get; }

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Line}:{Column}");
}
