using System.Globalization;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Protection;
using TextCleaner.Core.Rules.UnicodeNormalization;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Analysis;

/// <summary>
/// Общие данные одного анализа: исходный текст, индекс строк, особые символы, защищённые фрагменты
/// и итог проверки NFC. Создаётся анализатором и передаётся всем правилам.
/// </summary>
internal sealed class AnalysisContext
{
    private readonly Lazy<NormalizationCheck> _normalization;

    /// <summary>Подготавливает данные анализа текста.</summary>
    public AnalysisContext(string text, UnicodeReferenceData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(data);

        Text = text;
        Data = data;
        CancellationToken = cancellationToken;
        Lines = LineIndex.Build(text, cancellationToken);
        Characters = CharacterScan.Scan(text, cancellationToken);
        ProtectedSpans = ProtectedSpanDetector.Detect(text, Lines, cancellationToken);
        _normalization = new Lazy<NormalizationCheck>(
            () => NormalizationChecker.Check(text, data, cancellationToken),
            LazyThreadSafetyMode.None);
    }

    /// <summary>Исходный текст (не изменяется).</summary>
    public string Text { get; }

    /// <summary>Справочные данные Unicode.</summary>
    public UnicodeReferenceData Data { get; }

    /// <summary>Токен отмены анализа.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>Индекс строк.</summary>
    public LineIndex Lines { get; }

    /// <summary>Особые символы текста.</summary>
    public CharacterScan Characters { get; }

    /// <summary>Защищённые фрагменты, упорядоченные по положению.</summary>
    public IReadOnlyList<ProtectedSpan> ProtectedSpans { get; }

    /// <summary>Итог проверки NFC и найденные фрагменты не в NFC (вычисляется при первом обращении).</summary>
    public NormalizationCheck Normalization => _normalization.Value;

    /// <summary>Возвращает класс кодовой точки.</summary>
    public static CharacterClass ClassOf(int codePoint) => CharacterClassifier.Table[codePoint];

    /// <summary>
    /// Возвращает кодовую точку, начинающуюся со смещения <paramref name="offset"/>, или -1 за концом текста.
    /// Для непарного суррогата возвращается значение кодовой единицы.
    /// </summary>
    public int CodePointAt(int offset)
    {
        if ((uint)offset >= (uint)Text.Length)
        {
            return -1;
        }

        var unit = Text[offset];
        return char.IsHighSurrogate(unit) && offset + 1 < Text.Length && char.IsLowSurrogate(Text[offset + 1])
            ? char.ConvertToUtf32(unit, Text[offset + 1])
            : unit;
    }

    /// <summary>
    /// Возвращает смещение начала кодовой точки, которая заканчивается перед <paramref name="offset"/>,
    /// или -1, если <paramref name="offset"/> — начало текста.
    /// </summary>
    public int StartOfCodePointBefore(int offset)
    {
        if (offset <= 0)
        {
            return -1;
        }

        return offset >= 2 && char.IsLowSurrogate(Text[offset - 1]) && char.IsHighSurrogate(Text[offset - 2])
            ? offset - 2
            : offset - 1;
    }

    /// <summary>Возвращает кодовую точку перед смещением или -1 в начале текста.</summary>
    public int CodePointBefore(int offset)
    {
        var start = StartOfCodePointBefore(offset);
        return start < 0 ? -1 : CodePointAt(start);
    }

    /// <summary>
    /// Ищет перед смещением первую кодовую точку, класс которой не пропускается условием <paramref name="skip"/>.
    /// Просматривает не больше <paramref name="limit"/> кодовых точек; возвращает -1, если точка не найдена.
    /// </summary>
    public int FindCodePointBefore(int offset, Func<CharacterClass, bool> skip, int limit = 32)
    {
        ArgumentNullException.ThrowIfNull(skip);

        var position = offset;
        for (var step = 0; step < limit; step++)
        {
            var start = StartOfCodePointBefore(position);
            if (start < 0)
            {
                return -1;
            }

            var codePoint = CodePointAt(start);
            if (!skip(ClassOf(codePoint)))
            {
                return codePoint;
            }

            position = start;
        }

        return -1;
    }

    /// <summary>
    /// Ищет начиная со смещения первую кодовую точку, класс которой не пропускается условием <paramref name="skip"/>.
    /// Просматривает не больше <paramref name="limit"/> кодовых точек; возвращает -1, если точка не найдена.
    /// </summary>
    public int FindCodePointAfter(int offset, Func<CharacterClass, bool> skip, int limit = 32)
    {
        ArgumentNullException.ThrowIfNull(skip);

        var position = offset;
        for (var step = 0; step < limit && position < Text.Length; step++)
        {
            var codePoint = CodePointAt(position);
            if (!skip(ClassOf(codePoint)))
            {
                return codePoint;
            }

            position += codePoint > 0xFFFF ? 2 : 1;
        }

        return -1;
    }

    /// <summary>
    /// Возвращает письменность буквы перед смещением, пропуская комбинируемые знаки и игнорируемые символы,
    /// или -1, если перед смещением не буква.
    /// </summary>
    public int GetLetterScriptBefore(int offset)
    {
        var codePoint = FindCodePointBefore(offset, IsTransparentForLetters);
        return IsLetter(codePoint) ? Data.GetScriptId(codePoint) : -1;
    }

    /// <summary>
    /// Возвращает письменность буквы, начинающейся со смещения (игнорируемые символы пропускаются),
    /// или -1, если там не буква.
    /// </summary>
    public int GetLetterScriptAfter(int offset)
    {
        var codePoint = FindCodePointAfter(offset, IsIgnorable);
        return IsLetter(codePoint) ? Data.GetScriptId(codePoint) : -1;
    }

    /// <summary>Возвращает кодовые точки фрагмента; непарные суррогаты передаются значениями кодовых единиц.</summary>
    public int[] GetCodePoints(TextSpan span)
    {
        var result = new List<int>(span.Length);
        for (var offset = span.Start; offset < span.End;)
        {
            var codePoint = CodePointAt(offset);
            result.Add(codePoint);
            offset += codePoint > 0xFFFF ? 2 : 1;
        }

        return [.. result];
    }

    /// <summary>
    /// Возвращает защищённый фрагмент, пересекающийся с <paramref name="span"/> (первый по положению),
    /// или <see langword="null"/>.
    /// </summary>
    public ProtectedSpan? FindProtectedSpan(TextSpan span)
    {
        var spans = ProtectedSpans;
        var low = 0;
        var high = spans.Count - 1;

        // Фрагменты не пересекаются и упорядочены, поэтому их концы тоже упорядочены:
        // ищем первый фрагмент, который заканчивается после начала span.
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            if (spans[middle].Span.End <= span.Start)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (low >= spans.Count)
        {
            return null;
        }

        var candidate = spans[low];
        var overlaps = span.Length == 0
            ? candidate.Span.Start <= span.Start && span.Start < candidate.Span.End
            : candidate.Span.OverlapsWith(span);
        return overlaps ? candidate : null;
    }

    /// <summary>Проверяет, относится ли фрагмент к защищённому коду (блоку кода или коду в обратных кавычках).</summary>
    public bool IsInCode(TextSpan span) =>
        FindProtectedSpan(span) is { Kind: ProtectedSpanKind.CodeBlock or ProtectedSpanKind.InlineCode };

    /// <summary>Проверяет, является ли кодовая точка буквой (категории Lu, Ll, Lt, Lm, Lo).</summary>
    public static bool IsLetter(int codePoint) =>
        codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.UppercaseLetter
            or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter;

    /// <summary>Классы невидимых символов, которые не влияют на то, какой символ считать соседним.</summary>
    public static bool IsIgnorable(CharacterClass characterClass) => characterClass is CharacterClass.DefaultIgnorable
        or CharacterClass.VariationSelector or CharacterClass.BidiControl or CharacterClass.Tag;

    private static bool IsTransparentForLetters(CharacterClass characterClass) =>
        characterClass == CharacterClass.CombiningMark || IsIgnorable(characterClass);
}
