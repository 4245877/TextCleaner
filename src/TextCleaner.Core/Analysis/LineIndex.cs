using TextCleaner.Core.Models;

namespace TextCleaner.Core.Analysis;

/// <summary>
/// Индекс строк исходного текста: начало каждой строки и переносы CR, LF, CRLF.
/// Переводит смещение UTF-16 в номер строки и столбца (<see cref="TextPosition"/>).
/// </summary>
/// <remarks>
/// Строки разделяются так же, как в AvalonEdit: только CR, LF и CRLF (CRLF — один перенос).
/// NEL, LS и PS учитываются в статистике отдельно и строк не разделяют.
/// </remarks>
internal sealed class LineIndex
{
    private const int CancellationCheckInterval = 1 << 12;

    private readonly int[] _lineStarts;
    private readonly int[] _breakOffsets;
    private readonly LineBreakKind[] _breakKinds;
    private readonly int _textLength;

    private LineIndex(int textLength, List<int> lineStarts, List<int> breakOffsets, List<LineBreakKind> breakKinds)
    {
        _textLength = textLength;
        _lineStarts = [.. lineStarts];
        _breakOffsets = [.. breakOffsets];
        _breakKinds = [.. breakKinds];
        CarriageReturnLineFeedCount = breakKinds.Count(kind => kind == LineBreakKind.CarriageReturnLineFeed);
        LineFeedCount = breakKinds.Count(kind => kind == LineBreakKind.LineFeed);
        CarriageReturnCount = breakKinds.Count(kind => kind == LineBreakKind.CarriageReturn);
    }

    /// <summary>Число строк: 0 для пустого текста, иначе число переносов плюс один.</summary>
    public int LineCount => _textLength == 0 ? 0 : _lineStarts.Length;

    /// <summary>Число переносов CRLF.</summary>
    public int CarriageReturnLineFeedCount { get; }

    /// <summary>Число переносов LF вне CRLF.</summary>
    public int LineFeedCount { get; }

    /// <summary>Число переносов CR вне CRLF.</summary>
    public int CarriageReturnCount { get; }

    /// <summary>Число переносов CR, LF и CRLF.</summary>
    public int BreakCount => _breakOffsets.Length;

    /// <summary>Строит индекс строк.</summary>
    public static LineIndex Build(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lineStarts = new List<int> { 0 };
        var breakOffsets = new List<int>();
        var breakKinds = new List<LineBreakKind>();
        var untilCancellationCheck = CancellationCheckInterval;

        var position = 0;
        while (position < text.Length)
        {
            var found = text.AsSpan(position).IndexOfAny('\r', '\n');
            if (found < 0)
            {
                break;
            }

            var offset = position + found;
            LineBreakKind kind;
            if (text[offset] == '\n')
            {
                kind = LineBreakKind.LineFeed;
                position = offset + 1;
            }
            else if (offset + 1 < text.Length && text[offset + 1] == '\n')
            {
                kind = LineBreakKind.CarriageReturnLineFeed;
                position = offset + 2;
            }
            else
            {
                kind = LineBreakKind.CarriageReturn;
                position = offset + 1;
            }

            breakOffsets.Add(offset);
            breakKinds.Add(kind);
            lineStarts.Add(position);

            if (--untilCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }
        }

        return new LineIndex(text.Length, lineStarts, breakOffsets, breakKinds);
    }

    /// <summary>Возвращает номер строки (с 0), которой принадлежит смещение.</summary>
    public int GetLineIndex(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, _textLength);

        var index = Array.BinarySearch(_lineStarts, offset);
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>Возвращает строку и столбец смещения (оба с 1).</summary>
    public TextPosition GetPosition(int offset)
    {
        var line = GetLineIndex(offset);
        return new TextPosition(line + 1, offset - _lineStarts[line] + 1);
    }

    /// <summary>Возвращает смещение начала строки (с 0).</summary>
    public int GetLineStart(int lineIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lineIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lineIndex, _lineStarts.Length);

        return _lineStarts[lineIndex];
    }

    /// <summary>Возвращает содержимое строки (с 0) без завершающего переноса.</summary>
    public TextSpan GetLineContent(int lineIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lineIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lineIndex, _lineStarts.Length);

        var end = lineIndex < _breakOffsets.Length ? _breakOffsets[lineIndex] : _textLength;
        return TextSpan.FromBounds(_lineStarts[lineIndex], end);
    }

    /// <summary>Возвращает положение и вид переноса с номером <paramref name="breakIndex"/> (с 0).</summary>
    public (TextSpan Span, LineBreakKind Kind) GetBreak(int breakIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(breakIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(breakIndex, _breakOffsets.Length);

        var kind = _breakKinds[breakIndex];
        return (new TextSpan(_breakOffsets[breakIndex], kind == LineBreakKind.CarriageReturnLineFeed ? 2 : 1), kind);
    }
}
