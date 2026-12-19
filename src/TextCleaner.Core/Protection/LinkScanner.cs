using System.Buffers;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Protection;

/// <summary>
/// Находит URL и адреса электронной почты.
/// </summary>
/// <remarks>
/// <para>
/// URL — это схема из списка <see cref="Schemes"/> с «://» или начало «www.» на границе слова, продолженные
/// до пробельного или управляющего символа, угловой скобки или кавычки. Невидимые символы внутри URL
/// не завершают его, чтобы замечания о них были отмечены принадлежностью к URL. Завершающие знаки препинания
/// и непарные закрывающие скобки в URL не включаются (как в расширении автоссылок GitHub Flavored Markdown).
/// </para>
/// <para>
/// Адрес почты — локальная часть из букв, цифр и символов «._%+-», «@» и домен из не менее чем двух частей
/// с доменом верхнего уровня из двух и более букв. Предшествующее «mailto:» включается в фрагмент.
/// </para>
/// </remarks>
internal static class LinkScanner
{
    /// <summary>Схемы URL, которые распознаются перед «://».</summary>
    private static readonly string[] Schemes = ["http", "https", "ftp", "ftps", "sftp", "ssh", "file", "ws", "wss"];

    /// <summary>Символы, завершающие URL (кроме пробельных и управляющих).</summary>
    private static readonly SearchValues<char> UrlTerminators = SearchValues.Create("<>\"`'\u00AB\u00BB\u2018\u2019\u201C\u201D\u201E\u2039\u203A");

    /// <summary>Знаки препинания, которые не включаются в конец URL.</summary>
    private static readonly SearchValues<char> TrailingPunctuation = SearchValues.Create(".,;:!?*_~\u2026\u2013\u2014");

    /// <summary>Находит URL; результат упорядочен по положению, фрагменты не пересекаются.</summary>
    public static List<ProtectedSpan> FindUrls(string text, CancellationToken cancellationToken)
    {
        var candidates = new List<TextSpan>();

        for (var index = text.IndexOf("://", StringComparison.Ordinal); index >= 0;
            index = text.IndexOf("://", index + 3, StringComparison.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var schemeStart = index;
            while (schemeStart > 0 && char.IsAsciiLetterOrDigit(text[schemeStart - 1]))
            {
                schemeStart--;
            }

            if (schemeStart == index || (schemeStart > 0 && char.IsLetterOrDigit(text[schemeStart - 1]))
                || !IsKnownScheme(text.AsSpan(schemeStart, index - schemeStart)))
            {
                continue;
            }

            var end = ScanUrlBody(text, index + 3);
            if (end > index + 3)
            {
                candidates.Add(TextSpan.FromBounds(schemeStart, end));
            }
        }

        for (var index = text.IndexOf("www.", StringComparison.OrdinalIgnoreCase); index >= 0;
            index = text.IndexOf("www.", index + 4, StringComparison.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (index > 0 && (char.IsLetterOrDigit(text[index - 1]) || text[index - 1] is '.' or '-' or '/' or '@'))
            {
                continue;
            }

            var end = ScanUrlBody(text, index + 4);
            if (end > index + 4 && char.IsLetterOrDigit(text[index + 4]))
            {
                candidates.Add(TextSpan.FromBounds(index, end));
            }
        }

        return ToNonOverlapping(candidates, ProtectedSpanKind.Url);
    }

    /// <summary>Находит адреса электронной почты; результат упорядочен по положению, фрагменты не пересекаются.</summary>
    public static List<ProtectedSpan> FindEmails(string text, CancellationToken cancellationToken)
    {
        var candidates = new List<TextSpan>();
        var searchFrom = 0;
        for (var at = text.IndexOf('@', StringComparison.Ordinal); at >= 0;
            at = at + 1 < text.Length ? text.IndexOf('@', at + 1) : -1)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var start = at;
            while (start > searchFrom && IsLocalPartCharacter(text[start - 1]))
            {
                start--;
            }

            while (start < at && text[start] == '.')
            {
                start++;
            }

            if (start == at || text[at - 1] == '.')
            {
                continue;
            }

            var end = at + 1;
            while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] is '-' or '.'))
            {
                end++;
            }

            while (end > at + 1 && text[end - 1] is '.' or '-')
            {
                end--;
            }

            if (!IsDomain(text.AsSpan(at + 1, end - at - 1)))
            {
                continue;
            }

            const string MailTo = "mailto:";
            if (start >= MailTo.Length && text.AsSpan(start - MailTo.Length, MailTo.Length).Equals(MailTo, StringComparison.OrdinalIgnoreCase))
            {
                start -= MailTo.Length;
            }

            candidates.Add(TextSpan.FromBounds(start, end));
            searchFrom = end;
        }

        return ToNonOverlapping(candidates, ProtectedSpanKind.Email);
    }

    /// <summary>
    /// Упорядочивает кандидатов по положению и отбрасывает пересекающиеся с предыдущими
    /// (при одинаковом начале остаётся более длинный).
    /// </summary>
    internal static List<ProtectedSpan> ToNonOverlapping(List<TextSpan> candidates, ProtectedSpanKind kind)
    {
        candidates.Sort((left, right) => left.Start != right.Start
            ? left.Start.CompareTo(right.Start)
            : right.Length.CompareTo(left.Length));

        var result = new List<ProtectedSpan>(candidates.Count);
        var lastEnd = 0;
        foreach (var candidate in candidates)
        {
            if (result.Count > 0 && candidate.Start < lastEnd)
            {
                continue;
            }

            result.Add(new ProtectedSpan(kind, candidate));
            lastEnd = candidate.End;
        }

        return result;
    }

    /// <summary>Возвращает конец URL, начинающегося с <paramref name="start"/>, без завершающих знаков препинания.</summary>
    internal static int ScanUrlBody(string text, int start)
    {
        var end = start;
        while (end < text.Length)
        {
            var character = text[end];
            if (char.IsWhiteSpace(character) || char.IsControl(character) || UrlTerminators.Contains(character))
            {
                break;
            }

            end++;
        }

        return TrimTrailing(text, start, end);
    }

    /// <summary>
    /// Убирает с конца фрагмента знаки препинания и закрывающие скобки, для которых в фрагменте нет открывающих.
    /// </summary>
    internal static int TrimTrailing(string text, int start, int end)
    {
        while (end > start)
        {
            var last = text[end - 1];
            if (TrailingPunctuation.Contains(last))
            {
                end--;
                continue;
            }

            var opening = last switch
            {
                ')' => '(',
                ']' => '[',
                '}' => '{',
                _ => '\0',
            };

            if (opening == '\0')
            {
                break;
            }

            var span = text.AsSpan(start, end - start);
            if (span.Count(last) <= span.Count(opening))
            {
                break;
            }

            end--;
        }

        return end;
    }

    private static bool IsKnownScheme(ReadOnlySpan<char> scheme)
    {
        foreach (var known in Schemes)
        {
            if (scheme.Equals(known, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsLocalPartCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '.' or '_' or '%' or '+' or '-';

    /// <summary>Домен: части из букв, цифр и дефисов через точку, не меньше двух частей, последняя — из двух и более букв.</summary>
    private static bool IsDomain(ReadOnlySpan<char> domain)
    {
        var lastDot = domain.LastIndexOf('.');
        if (lastDot <= 0 || domain.Length - lastDot - 1 < 2)
        {
            return false;
        }

        foreach (var character in domain[(lastDot + 1)..])
        {
            if (!char.IsLetter(character))
            {
                return false;
            }
        }

        foreach (var range in domain.Split('.'))
        {
            var label = domain[range];
            if (label.IsEmpty || label[0] == '-' || label[^1] == '-')
            {
                return false;
            }
        }

        return true;
    }
}
