namespace TextCleaner.Core.Models;

/// <summary>
/// Статистика исходного текста. Правила подсчёта описаны в docs/UNICODE-RULES.md (раздел «Статистика»).
/// </summary>
public sealed class TextStatistics
{
    internal TextStatistics(
        int utf16Length,
        int scalarValueCount,
        int invalidUtf16CodeUnitCount,
        int graphemeCount,
        int wordCount,
        int lineCount,
        LineBreakCounts lineBreaks,
        IssueCounts issues)
    {
        Utf16Length = utf16Length;
        ScalarValueCount = scalarValueCount;
        InvalidUtf16CodeUnitCount = invalidUtf16CodeUnitCount;
        GraphemeCount = graphemeCount;
        WordCount = wordCount;
        LineCount = lineCount;
        LineBreaks = lineBreaks;
        Issues = issues;
    }

    /// <summary>Длина текста в кодовых единицах UTF-16 (<see cref="string.Length"/>).</summary>
    public int Utf16Length { get; }

    /// <summary>Число скалярных значений Unicode (кодовых точек без суррогатов); суррогатная пара — одно значение.</summary>
    public int ScalarValueCount { get; }

    /// <summary>Число кодовых единиц UTF-16, не образующих корректную суррогатную пару.</summary>
    public int InvalidUtf16CodeUnitCount { get; }

    /// <summary>Число графем — расширенных кластеров графем (воспринимаемых пользователем символов) по .NET <see cref="System.Globalization.StringInfo"/>.</summary>
    public int GraphemeCount { get; }

    /// <summary>Число слов по правилам из docs/UNICODE-RULES.md (раздел «Статистика»).</summary>
    public int WordCount { get; }

    /// <summary>Число строк: 0 для пустого текста, иначе число переносов CR, LF, CRLF плюс один.</summary>
    public int LineCount { get; }

    /// <summary>Число переносов строк каждого варианта, включая NEL, LS и PS.</summary>
    public LineBreakCounts LineBreaks { get; }

    /// <summary>Число замечаний по уровням важности и категориям.</summary>
    public IssueCounts Issues { get; }
}
