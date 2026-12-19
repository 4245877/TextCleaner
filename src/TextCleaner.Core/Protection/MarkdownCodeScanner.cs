using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Protection;

/// <summary>
/// Находит код в разметке Markdown (по правилам CommonMark в упрощённом виде): блоки кода между строками
/// из трёх и более символов ` или ~ и код в строке между одинаковыми последовательностями обратных кавычек.
/// </summary>
/// <remarks>
/// Не поддерживаются блоки кода внутри цитат и списков, блоки с отступом в четыре пробела и экранирование
/// обратной кавычки обратной косой чертой. Незакрытый блок кода продолжается до конца текста, как в CommonMark.
/// Код в строке не может пересекать пустую строку или блок кода.
/// </remarks>
internal static class MarkdownCodeScanner
{
    private const int MinFenceLength = 3;
    private const int MaxFenceIndent = 3;

    /// <summary>Находит блоки кода.</summary>
    public static List<ProtectedSpan> FindCodeBlocks(string text, LineIndex lines, CancellationToken cancellationToken)
    {
        var result = new List<ProtectedSpan>();
        if (!text.Contains("```", StringComparison.Ordinal) && !text.Contains("~~~", StringComparison.Ordinal))
        {
            return result;
        }

        for (var line = 0; line < lines.LineCount; line++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var content = lines.GetLineContent(line);
            if (line == 0 && ByteOrderMark.IsAtStart(text))
            {
                // Метка порядка байтов — признак кодировки, а не часть первой строки: блок кода может начинаться
                // сразу после неё (так же, как после удаления метки при очистке текста).
                content = TextSpan.FromBounds(1, content.End);
            }

            if (!TryReadFence(text, content, out var fenceCharacter, out var fenceLength, out var infoStart)
                || (fenceCharacter == '`' && text.AsSpan(infoStart, content.End - infoStart).Contains('`')))
            {
                continue;
            }

            var end = text.Length;
            var closingLine = lines.LineCount;
            for (var next = line + 1; next < lines.LineCount; next++)
            {
                var candidate = lines.GetLineContent(next);
                if (TryReadFence(text, candidate, out var character, out var length, out var rest)
                    && character == fenceCharacter && length >= fenceLength
                    && text.AsSpan(rest, candidate.End - rest).IndexOfAnyExcept(' ', '\t') < 0)
                {
                    end = candidate.End;
                    closingLine = next;
                    break;
                }
            }

            result.Add(new ProtectedSpan(ProtectedSpanKind.CodeBlock, TextSpan.FromBounds(content.Start, end)));
            line = closingLine;
        }

        return result;
    }

    /// <summary>Находит код в строке вне блоков кода.</summary>
    public static List<ProtectedSpan> FindInlineCode(
        string text,
        LineIndex lines,
        IReadOnlyList<ProtectedSpan> codeBlocks,
        CancellationToken cancellationToken)
    {
        var result = new List<ProtectedSpan>();
        var runs = FindBacktickRuns(text, codeBlocks);
        if (runs.Count < 2)
        {
            return result;
        }

        var barriers = FindBarriers(text, lines, codeBlocks);
        var runsByLength = new Dictionary<int, List<int>>();
        for (var index = 0; index < runs.Count; index++)
        {
            if (!runsByLength.TryGetValue(runs[index].Length, out var list))
            {
                list = [];
                runsByLength.Add(runs[index].Length, list);
            }

            list.Add(index);
        }

        var cursors = new Dictionary<int, int>();
        for (var opener = 0; opener < runs.Count;)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var length = runs[opener].Length;
            var candidates = runsByLength[length];
            var cursor = cursors.GetValueOrDefault(length);
            while (cursor < candidates.Count && candidates[cursor] <= opener)
            {
                cursor++;
            }

            cursors[length] = cursor;
            if (cursor < candidates.Count)
            {
                var closer = candidates[cursor];
                if (!HasBarrierBetween(barriers, runs[opener].End, runs[closer].Start))
                {
                    result.Add(new ProtectedSpan(ProtectedSpanKind.InlineCode, TextSpan.FromBounds(runs[opener].Start, runs[closer].End)));
                    opener = closer + 1;
                    continue;
                }
            }

            opener++;
        }

        return result;
    }

    private static bool TryReadFence(string text, TextSpan line, out char character, out int length, out int rest)
    {
        character = '\0';
        length = 0;
        rest = line.Start;

        var position = line.Start;
        while (position < line.End && text[position] == ' ' && position - line.Start < MaxFenceIndent)
        {
            position++;
        }

        if (position >= line.End || text[position] is not ('`' or '~'))
        {
            return false;
        }

        character = text[position];
        var end = position;
        while (end < line.End && text[end] == character)
        {
            end++;
        }

        length = end - position;
        rest = end;
        return length >= MinFenceLength;
    }

    /// <summary>Последовательности обратных кавычек вне блоков кода.</summary>
    private static List<TextSpan> FindBacktickRuns(string text, IReadOnlyList<ProtectedSpan> codeBlocks)
    {
        var runs = new List<TextSpan>();
        var block = 0;
        var position = text.IndexOf('`', StringComparison.Ordinal);
        while (position >= 0)
        {
            while (block < codeBlocks.Count && codeBlocks[block].Span.End <= position)
            {
                block++;
            }

            if (block < codeBlocks.Count && codeBlocks[block].Span.Start <= position)
            {
                var after = codeBlocks[block].Span.End;
                position = after < text.Length ? text.IndexOf('`', after) : -1;
                continue;
            }

            var end = position + 1;
            while (end < text.Length && text[end] == '`')
            {
                end++;
            }

            runs.Add(TextSpan.FromBounds(position, end));
            position = end < text.Length ? text.IndexOf('`', end) : -1;
        }

        return runs;
    }

    /// <summary>Начала пустых строк и блоков кода: код в строке не может их пересекать.</summary>
    private static List<int> FindBarriers(string text, LineIndex lines, IReadOnlyList<ProtectedSpan> codeBlocks)
    {
        var barriers = new List<int>();
        for (var line = 0; line < lines.LineCount; line++)
        {
            var content = lines.GetLineContent(line);
            if (text.AsSpan(content.Start, content.Length).IndexOfAnyExcept(' ', '\t') < 0)
            {
                barriers.Add(content.Start);
            }
        }

        barriers.AddRange(codeBlocks.Select(block => block.Span.Start));
        barriers.Sort();
        return barriers;
    }

    private static bool HasBarrierBetween(List<int> barriers, int start, int end)
    {
        var index = barriers.BinarySearch(start);
        if (index < 0)
        {
            index = ~index;
        }

        return index < barriers.Count && barriers[index] < end;
    }
}
