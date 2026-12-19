using TextCleaner.Core.Models;

namespace TextCleaner.Core.Pipeline;

/// <summary>
/// Проверяет положение фрагмента относительно защищённых фрагментов (упорядоченных и непересекающихся,
/// как их возвращает анализ).
/// </summary>
internal static class ProtectedSpanLookup
{
    /// <summary>Фрагмент пересекается с защищённым фрагментом хотя бы одной кодовой единицей.</summary>
    public static bool Overlaps(IReadOnlyList<ProtectedSpan> protectedSpans, TextSpan span)
    {
        var index = FindFirstEndingAfter(protectedSpans, span.Start, inclusive: false);
        return index < protectedSpans.Count && protectedSpans[index].Span.Start < span.End;
    }

    /// <summary>Фрагмент пересекается с защищённым фрагментом или примыкает к нему вплотную.</summary>
    public static bool OverlapsOrTouches(IReadOnlyList<ProtectedSpan> protectedSpans, TextSpan span)
    {
        var index = FindFirstEndingAfter(protectedSpans, span.Start, inclusive: true);
        return index < protectedSpans.Count && protectedSpans[index].Span.Start <= span.End;
    }

    /// <summary>
    /// Перед смещением — адрес электронной почты и, возможно, точки или дефисы после него (в адрес они не входят).
    /// После удаления невидимого символа или замены тире дефисом домен продолжился бы за них: «a@b.com-» и следующая
    /// буква дают «a@b.com-x», и адрес перестал бы распознаваться.
    /// </summary>
    public static bool FollowsEmailAddress(string text, IReadOnlyList<ProtectedSpan> protectedSpans, int offset)
    {
        var end = offset;
        while (end > 0 && text[end - 1] is '.' or '-')
        {
            end--;
        }

        var index = FindFirstEndingAfter(protectedSpans, end, inclusive: true);
        return index < protectedSpans.Count && protectedSpans[index].Span.End == end
            && protectedSpans[index].Kind == ProtectedSpanKind.Email;
    }

    /// <summary>
    /// Индекс первого защищённого фрагмента, который заканчивается после <paramref name="offset"/>
    /// (или в нём, если <paramref name="inclusive"/>). Фрагменты не пересекаются, поэтому их концы упорядочены.
    /// </summary>
    private static int FindFirstEndingAfter(IReadOnlyList<ProtectedSpan> protectedSpans, int offset, bool inclusive)
    {
        var low = 0;
        var high = protectedSpans.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            var end = protectedSpans[middle].Span.End;
            if (end < offset || (!inclusive && end == offset))
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
