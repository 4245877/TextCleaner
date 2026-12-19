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

    /// <summary>Защищённый фрагмент вида <paramref name="kind"/> заканчивается ровно на смещении <paramref name="offset"/>.</summary>
    public static bool EndsAt(IReadOnlyList<ProtectedSpan> protectedSpans, int offset, ProtectedSpanKind kind)
    {
        var index = FindFirstEndingAfter(protectedSpans, offset, inclusive: true);
        return index < protectedSpans.Count && protectedSpans[index].Span.End == offset && protectedSpans[index].Kind == kind;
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
