using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Tests.Analysis;

/// <summary>
/// Проверяет, что каждая кодовая точка относится ровно к одному классу и порядок проверки свойств соблюдается.
/// </summary>
public sealed class CharacterClassifierTests
{
    [Theory]
    [InlineData('a', nameof(CharacterClass.Ordinary))]
    [InlineData(' ', nameof(CharacterClass.Space))]
    [InlineData('\t', nameof(CharacterClass.Tab))]
    [InlineData('\n', nameof(CharacterClass.LineFeed))]
    [InlineData('\r', nameof(CharacterClass.CarriageReturn))]
    [InlineData(0x0085, nameof(CharacterClass.NextLine))]
    [InlineData(0x2028, nameof(CharacterClass.LineSeparator))]
    [InlineData(0x2029, nameof(CharacterClass.ParagraphSeparator))]
    [InlineData(0x00A0, nameof(CharacterClass.SpecialSpace))]
    [InlineData(0x3000, nameof(CharacterClass.SpecialSpace))]
    [InlineData(0x0000, nameof(CharacterClass.Control))]
    [InlineData(0x009F, nameof(CharacterClass.Control))]
    [InlineData(0x200E, nameof(CharacterClass.BidiControl))]
    [InlineData(0x061C, nameof(CharacterClass.BidiControl))]
    [InlineData(0xFE0F, nameof(CharacterClass.VariationSelector))]
    [InlineData(0x180B, nameof(CharacterClass.VariationSelector))]
    [InlineData(0xE0001, nameof(CharacterClass.Tag))]
    [InlineData(0xE0041, nameof(CharacterClass.Tag))]
    [InlineData(0x200B, nameof(CharacterClass.DefaultIgnorable))]
    [InlineData(0x034F, nameof(CharacterClass.DefaultIgnorable))]
    [InlineData(0x3164, nameof(CharacterClass.DefaultIgnorable))]
    [InlineData(0xE0000, nameof(CharacterClass.DefaultIgnorable))]
    [InlineData(0xFFF9, nameof(CharacterClass.Format))]
    [InlineData(0x0600, nameof(CharacterClass.Ordinary))]
    [InlineData(0x0301, nameof(CharacterClass.CombiningMark))]
    [InlineData(0x0903, nameof(CharacterClass.CombiningMark))]
    [InlineData(0xFDD0, nameof(CharacterClass.Noncharacter))]
    [InlineData(0x10FFFF, nameof(CharacterClass.Noncharacter))]
    [InlineData(0xE000, nameof(CharacterClass.PrivateUse))]
    [InlineData(0x0378, nameof(CharacterClass.Unassigned))]
    [InlineData(0xFFFD, nameof(CharacterClass.ReplacementCharacter))]
    [InlineData(0xFFFC, nameof(CharacterClass.ObjectReplacementCharacter))]
    [InlineData(0xD800, nameof(CharacterClass.Surrogate))]
    [InlineData(0x1F600, nameof(CharacterClass.Ordinary))]
    public void Classify_ReturnsSingleClassInFixedOrder(int codePoint, string expectedClass)
    {
        var expected = Enum.Parse<CharacterClass>(expectedClass);

        Assert.Equal(expected, CharacterClassifier.Classify(codePoint, UnicodeReferenceData.Instance));
        Assert.Equal(expected, CharacterClassifier.Table[codePoint]);
    }

    [Fact]
    public void Scan_FindsSpecialCharactersAndSurrogates()
    {
        var scan = CharacterScan.Scan("a\u200Bb \U0001F600\uD800 \uDC00e\u0301", TestContext.Current.CancellationToken);

        Assert.Equal(1, scan.SurrogatePairCount);
        Assert.Equal(2, scan.UnpairedSurrogateCount);
        Assert.Equal(
            [
                new SpecialCharacter(1, 1, 0x200B, CharacterClass.DefaultIgnorable),
                new SpecialCharacter(6, 1, 0xD800, CharacterClass.UnpairedHighSurrogate),
                new SpecialCharacter(8, 1, 0xDC00, CharacterClass.UnpairedLowSurrogate),
            ],
            scan.Characters);
    }

    [Fact]
    public void GetRuns_GroupsAdjacentIdenticalCharacters()
    {
        var scan = CharacterScan.Scan("\u200B\u200B\u200Bx\u200B\u200C", TestContext.Current.CancellationToken);

        var runs = scan.GetRuns(characterClass => characterClass == CharacterClass.DefaultIgnorable).ToArray();

        Assert.Equal(3, runs.Length);
        Assert.Equal((0x200B, 3, 0, 3), (runs[0].CodePoint, runs[0].Count, runs[0].Span.Start, runs[0].Span.Length));
        Assert.Equal((0x200B, 1, 4), (runs[1].CodePoint, runs[1].Count, runs[1].Span.Start));
        Assert.Equal((0x200C, 1, 5), (runs[2].CodePoint, runs[2].Count, runs[2].Span.Start));
    }
}
