using System.Globalization;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Tests.Unicode;

/// <summary>
/// Проверяет запись кодовых точек и безопасное представление символов для интерфейса.
/// </summary>
public sealed class CodePointFormatterTests
{
    private static readonly UnicodeReferenceData Data = UnicodeReferenceData.Instance;

    [Theory]
    [InlineData(0x0041, "U+0041")]
    [InlineData(0x200B, "U+200B")]
    [InlineData(0x1F600, "U+1F600")]
    [InlineData(0x10FFFF, "U+10FFFF")]
    public void Format_UsesAtLeastFourHexDigits(int codePoint, string expected)
    {
        Assert.Equal(expected, CodePointFormatter.Format(codePoint));
    }

    [Fact]
    public void FormatSequence_CompressesRepeatedCodePoints()
    {
        Assert.Equal("U+0020×3", CodePointFormatter.FormatSequence([0x20], 3));
        Assert.Equal("U+0061 U+0301×2", CodePointFormatter.FormatSequence([0x61, 0x301, 0x301]));
        Assert.Equal("(U+0065 U+0301)×2", CodePointFormatter.FormatSequence([0x65, 0x301], 2));
    }

    [Fact]
    public void FormatSequence_TruncatesLongSequences()
    {
        var codePoints = Enumerable.Range(0x41, 40).ToArray();

        var notation = CodePointFormatter.FormatSequence(codePoints);

        Assert.EndsWith(" \u2026", notation, StringComparison.Ordinal);
        Assert.Equal(CodePointFormatter.MaxDisplayedItems, notation.Split(' ').Count(part => part.StartsWith("U+", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(new[] { 0x200B }, "[ZWSP]")]
    [InlineData(new[] { 0x00A0 }, "[NBSP]")]
    [InlineData(new[] { 0x0020 }, "\u2423")]
    [InlineData(new[] { 0x0009 }, "[TAB]")]
    [InlineData(new[] { 0x202E }, "[RLO]")]
    [InlineData(new[] { 0x2003 }, "[U+2003]")]
    [InlineData(new[] { 0xD800 }, "[U+D800]")]
    [InlineData(new[] { 0x0301 }, "\u25CC\u0301")]
    [InlineData(new[] { 0x0065, 0x0301 }, "e\u0301")]
    [InlineData(new[] { 0x0456, 0x0308 }, "\u0456\u0308")]
    [InlineData(new[] { 0x1F600 }, "\U0001F600")]
    [InlineData(new[] { 0xFE0F }, "[VS16]")]
    public void ToSafeDisplay_LabelsInvisibleCharacters(int[] codePoints, string expected)
    {
        Assert.Equal(expected, CodePointFormatter.ToSafeDisplay(codePoints, Data));
    }

    [Fact]
    public void ToSafeDisplay_NeverContainsInvisibleOrControlCharacters()
    {
        // Для всех символов, которые могут исказить отображение интерфейса (управляющие, форматирования,
        // пробельные, разделители, игнорируемые по умолчанию, управление направлением, суррогаты,
        // частного использования и неназначенные), безопасное представление состоит только из видимых символов.
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
            var isDangerous = category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate
                || Data.HasProperty(codePoint, UnicodeProperty.DefaultIgnorableCodePoint)
                || Data.HasProperty(codePoint, UnicodeProperty.BidiControl);
            if (!isDangerous && codePoint % 4096 != 0)
            {
                continue;
            }

            var display = CodePointFormatter.ToSafeDisplay([codePoint], Data);
            foreach (var character in display)
            {
                Assert.False(char.IsControl(character) || char.IsSurrogate(character) && !IsPartOfPair(display, character)
                    || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.Format or UnicodeCategory.SpaceSeparator
                        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                    || Data.HasProperty(character, UnicodeProperty.DefaultIgnorableCodePoint)
                    || Data.HasProperty(character, UnicodeProperty.BidiControl),
                    $"U+{codePoint:X4}: «{display}»");
            }
        }
    }

    [Fact]
    public void ToSafeDisplay_TruncatesLongSequences()
    {
        var display = CodePointFormatter.ToSafeDisplay([.. Enumerable.Repeat((int)'a', 40)], Data);

        Assert.Equal(new string('a', CodePointFormatter.MaxDisplayedItems) + "\u2026", display);
    }

    private static bool IsPartOfPair(string text, char surrogate)
    {
        var index = text.IndexOf(surrogate, StringComparison.Ordinal);
        return char.IsHighSurrogate(surrogate)
            ? index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            : index > 0 && char.IsHighSurrogate(text[index - 1]);
    }
}
