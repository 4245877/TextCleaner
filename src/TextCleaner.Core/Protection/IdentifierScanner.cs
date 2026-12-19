using System.Buffers;
using System.Globalization;
using System.Text;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Protection;

/// <summary>
/// Находит идентификаторы публикаций: DOI и ISBN.
/// </summary>
/// <remarks>
/// <para>
/// DOI — «10.», код регистранта из 4–9 цифр (возможно, с подразделами через точку), «/» и суффикс до пробельного
/// или управляющего символа, угловой скобки или кавычки; завершающие знаки препинания не включаются.
/// </para>
/// <para>
/// ISBN распознаётся только после явной подписи «ISBN» (в том числе «ISBN-10», «ISBN-13», «ISBN:»), поэтому
/// случайные последовательности цифр защищёнными не считаются. Номер — 13 цифр, начинающихся с 978 или 979,
/// или 10 знаков (последний может быть X); цифры могут разделяться одиночными дефисами или пробелами.
/// Контрольная цифра не проверяется: номер с опечаткой остаётся номером ISBN. Фрагмент включает только номер.
/// </para>
/// </remarks>
internal static class IdentifierScanner
{
    private static readonly SearchValues<char> DoiTerminators = SearchValues.Create("<>\"'`\u00AB\u00BB\u2018\u2019\u201C\u201D\u201E\u2039\u203A");

    /// <summary>Разделители цифр номера ISBN: дефисы и пробелы.</summary>
    private static readonly SearchValues<char> IsbnSeparators = SearchValues.Create("-\u2010\u2011\u2012\u2013 \u00A0\u202F");

    /// <summary>Находит DOI; результат упорядочен по положению, фрагменты не пересекаются.</summary>
    public static List<ProtectedSpan> FindDois(string text, CancellationToken cancellationToken)
    {
        var candidates = new List<TextSpan>();
        for (var index = text.IndexOf("10.", StringComparison.Ordinal); index >= 0;
            index = text.IndexOf("10.", index + 3, StringComparison.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (index > 0 && (char.IsLetterOrDigit(text[index - 1]) || text[index - 1] == '.'))
            {
                continue;
            }

            var position = index + 3;
            var registrantStart = position;
            while (position < text.Length && char.IsAsciiDigit(text[position]))
            {
                position++;
            }

            if (position - registrantStart is < 4 or > 9)
            {
                continue;
            }

            while (position + 1 < text.Length && text[position] == '.' && char.IsAsciiDigit(text[position + 1]))
            {
                position++;
                while (position < text.Length && char.IsAsciiDigit(text[position]))
                {
                    position++;
                }
            }

            if (position >= text.Length || text[position] != '/')
            {
                continue;
            }

            var suffixStart = position + 1;
            var end = suffixStart;
            while (end < text.Length && !char.IsWhiteSpace(text[end]) && !char.IsControl(text[end])
                && !DoiTerminators.Contains(text[end]))
            {
                end++;
            }

            end = LinkScanner.TrimTrailing(text, suffixStart, end);
            if (end > suffixStart)
            {
                candidates.Add(TextSpan.FromBounds(index, end));
            }
        }

        return LinkScanner.ToNonOverlapping(candidates, ProtectedSpanKind.Doi);
    }

    /// <summary>Находит номера ISBN с подписью «ISBN»; результат упорядочен по положению, фрагменты не пересекаются.</summary>
    public static List<ProtectedSpan> FindIsbns(string text, CancellationToken cancellationToken)
    {
        var candidates = new List<TextSpan>();
        for (var index = text.IndexOf("ISBN", StringComparison.OrdinalIgnoreCase); index >= 0;
            index = text.IndexOf("ISBN", index + 4, StringComparison.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (FollowsLetterOrDigit(text, index))
            {
                continue;
            }

            var position = index + 4;
            if (position + 2 < text.Length && text[position] is '-' or '\u2010' or '\u2011'
                && (text.AsSpan(position + 1, 2) is "10" or "13"))
            {
                position += 3;
            }

            position = SkipSpaces(text, position);
            if (position < text.Length && text[position] == ':')
            {
                position = SkipSpaces(text, position + 1);
            }

            if (TryReadIsbnNumber(text, position, out var end))
            {
                candidates.Add(TextSpan.FromBounds(position, end));
            }
        }

        return LinkScanner.ToNonOverlapping(candidates, ProtectedSpanKind.Isbn);
    }

    private static bool TryReadIsbnNumber(string text, int start, out int end)
    {
        end = start;
        if (start >= text.Length || !char.IsAsciiDigit(text[start]))
        {
            return false;
        }

        Span<char> prefix = stackalloc char[3];
        var digits = 0;
        var tenEnd = -1;
        var position = start;
        while (position < text.Length)
        {
            var character = text[position];
            if (char.IsAsciiDigit(character) || (character is 'X' or 'x' && digits == 9))
            {
                if (digits < prefix.Length)
                {
                    prefix[digits] = character;
                }

                digits++;
                position++;
                if (digits == 10)
                {
                    tenEnd = position;
                    var isIsbn13Prefix = prefix is "978" or "979";
                    if (character is 'X' or 'x' || !isIsbn13Prefix)
                    {
                        break;
                    }
                }

                if (digits == 13)
                {
                    break;
                }

                continue;
            }

            if (IsbnSeparators.Contains(character) && digits > 0 && position + 1 < text.Length
                && (char.IsAsciiDigit(text[position + 1]) || (text[position + 1] is 'X' or 'x' && digits == 9)))
            {
                position++;
                continue;
            }

            break;
        }

        // После номера не должно идти ещё цифр или букв: иначе это не номер ISBN, а часть другого числа или слова.
        bool IsTerminated(int offset) => offset >= text.Length || !char.IsLetterOrDigit(text[offset]);

        if (digits == 13 && IsTerminated(position))
        {
            end = position;
            return true;
        }

        if (tenEnd > 0 && digits == 10 && IsTerminated(tenEnd))
        {
            end = tenEnd;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Перед подписью «ISBN» стоит буква или цифра, то есть подпись — часть другого слова. Комбинируемые знаки
    /// и мягкие переносы (U+00AD) пропускаются: они принадлежат предыдущей букве. Иначе распознавание зависело бы
    /// от формы нормализации («e» с U+0301 и «é» — одна буква) и менялось бы после очистки текста. В отличие от
    /// других защищённых фрагментов, подпись не входит во фрагмент, поэтому обработка не может защитить её соседей.
    /// </summary>
    private static bool FollowsLetterOrDigit(string text, int index)
    {
        while (index > 0)
        {
            Rune.DecodeLastFromUtf16(text.AsSpan(0, index), out var rune, out var length);
            if (rune.Value != '\u00AD' && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
            {
                return Rune.IsLetterOrDigit(rune);
            }

            index -= length;
        }

        return false;
    }

    private static int SkipSpaces(string text, int position)
    {
        while (position < text.Length && text[position] is ' ' or '\u00A0' or '\u202F' or '\t')
        {
            position++;
        }

        return position;
    }
}
