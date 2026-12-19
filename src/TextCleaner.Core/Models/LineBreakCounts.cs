namespace TextCleaner.Core.Models;

/// <summary>
/// Число переносов строк каждого варианта.
/// </summary>
/// <param name="CarriageReturnLineFeed">Число CRLF (пара считается одним переносом).</param>
/// <param name="LineFeed">Число LF, не входящих в CRLF.</param>
/// <param name="CarriageReturn">Число CR, не входящих в CRLF.</param>
/// <param name="NextLine">Число NEL (U+0085).</param>
/// <param name="LineSeparator">Число LS (U+2028).</param>
/// <param name="ParagraphSeparator">Число PS (U+2029).</param>
public sealed record LineBreakCounts(
    int CarriageReturnLineFeed,
    int LineFeed,
    int CarriageReturn,
    int NextLine,
    int LineSeparator,
    int ParagraphSeparator)
{
    /// <summary>Общее число переносов строк всех вариантов.</summary>
    public int Total => CarriageReturnLineFeed + LineFeed + CarriageReturn + NextLine + LineSeparator + ParagraphSeparator;

    /// <summary>Число использованных вариантов переноса строки (от 0 до 6). Больше одного — форматы смешаны.</summary>
    public int KindCount => Enum.GetValues<LineBreakKind>().Count(kind => GetCount(kind) > 0);

    /// <summary>Возвращает число переносов указанного варианта.</summary>
    public int GetCount(LineBreakKind kind) => kind switch
    {
        LineBreakKind.CarriageReturnLineFeed => CarriageReturnLineFeed,
        LineBreakKind.LineFeed => LineFeed,
        LineBreakKind.CarriageReturn => CarriageReturn,
        LineBreakKind.NextLine => NextLine,
        LineBreakKind.LineSeparator => LineSeparator,
        LineBreakKind.ParagraphSeparator => ParagraphSeparator,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
