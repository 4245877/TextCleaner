using System.Globalization;
using System.Reflection;
using System.Text;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Tests.Unicode;

/// <summary>
/// Проверяет встроенные справочные данные Unicode и их согласованность с реализацией Unicode в .NET.
/// </summary>
public sealed class UnicodeReferenceDataTests
{
    private static readonly UnicodeReferenceData Data = UnicodeReferenceData.Instance;

    [Fact]
    public void Version_Is16()
    {
        Assert.Equal("16.0.0", Data.Version);
    }

    [Fact]
    public void Resource_ContainsSourceAndLicenseHeader()
    {
        using var stream = typeof(UnicodeReferenceData).Assembly.GetManifestResourceStream(UnicodeReferenceData.ResourceName);
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var header = string.Join('\n', Enumerable.Range(0, 40).Select(_ => reader.ReadLine()).TakeWhile(line => line is not null));

        Assert.Contains("https://www.unicode.org/Public/16.0.0/ucd/", header, StringComparison.Ordinal);
        Assert.Contains("Unicode License V3", header, StringComparison.Ordinal);
    }

    [Fact]
    public void GeneralCategoryCounts_MatchDotNet_ForWholeCodeSpace()
    {
        // Совпадение числа кодовых точек каждой категории подтверждает, что .NET использует ту же версию Unicode,
        // что и встроенные данные: любая новая версия Unicode меняет число неназначенных кодовых точек.
        var dotNetCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            var name = UnicodeCategoryNames.GetShortName(CharUnicodeInfo.GetUnicodeCategory(codePoint));
            dotNetCounts[name] = dotNetCounts.GetValueOrDefault(name) + 1;
        }

        Assert.Equal(
            Data.GeneralCategoryCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            dotNetCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void WhiteSpace_MatchesRuneIsWhiteSpace_ForWholeCodeSpace()
    {
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }

            Assert.True(
                Rune.IsWhiteSpace(new Rune(codePoint)) == Data.HasProperty(codePoint, UnicodeProperty.WhiteSpace),
                $"U+{codePoint:X4}");
        }
    }

    [Theory]
    [InlineData(0x200B, (int)UnicodeProperty.DefaultIgnorableCodePoint)]
    [InlineData(0x200C, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.JoinControl))]
    [InlineData(0x200D, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.JoinControl))]
    [InlineData(0x2060, (int)UnicodeProperty.DefaultIgnorableCodePoint)]
    [InlineData(0xFEFF, (int)UnicodeProperty.DefaultIgnorableCodePoint)]
    [InlineData(0x00AD, (int)UnicodeProperty.DefaultIgnorableCodePoint)]
    [InlineData(0x034F, (int)UnicodeProperty.DefaultIgnorableCodePoint)]
    [InlineData(0x180E, (int)UnicodeProperty.DefaultIgnorableCodePoint)]
    [InlineData(0x200E, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.BidiControl))]
    [InlineData(0x202E, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.BidiControl))]
    [InlineData(0x061C, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.BidiControl | UnicodeProperty.BidiArabicLetter))]
    [InlineData(0xFE0F, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.VariationSelector))]
    [InlineData(0xE0100, (int)(UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.VariationSelector))]
    [InlineData(0x00A0, (int)UnicodeProperty.WhiteSpace)]
    [InlineData(0x3000, (int)UnicodeProperty.WhiteSpace)]
    [InlineData(0xFDD0, (int)UnicodeProperty.NoncharacterCodePoint)]
    [InlineData(0x1F600, (int)UnicodeProperty.ExtendedPictographic)]
    [InlineData(0x1F3FB, (int)UnicodeProperty.EmojiModifier)]
    [InlineData(0x05D0, (int)UnicodeProperty.BidiRightToLeft)]
    [InlineData(0x0627, (int)UnicodeProperty.BidiArabicLetter)]
    [InlineData(0x4E00, (int)UnicodeProperty.UnifiedIdeograph)]
    [InlineData(0x0301, (int)UnicodeProperty.NfcQuickCheckMaybe)]
    [InlineData(0x212B, (int)UnicodeProperty.NfcQuickCheckNo)]
    public void Properties_ContainExpectedFlags(int codePoint, int expectedFlags)
    {
        var expected = (UnicodeProperty)expectedFlags;

        Assert.Equal(expected, Data.GetProperties(codePoint) & expected);
    }

    [Theory]
    [InlineData(0x0041)]
    [InlineData(0x0430)]
    [InlineData(0x0020)]
    public void Properties_OrdinaryCharactersHaveNoFormatProperties(int codePoint)
    {
        var properties = Data.GetProperties(codePoint);
        Assert.Equal(UnicodeProperty.None, properties & (UnicodeProperty.DefaultIgnorableCodePoint | UnicodeProperty.BidiControl
            | UnicodeProperty.VariationSelector | UnicodeProperty.NfcQuickCheckNo | UnicodeProperty.NfcQuickCheckMaybe));
    }

    [Theory]
    [InlineData(0x200B, "ZERO WIDTH SPACE")]
    [InlineData(0x00A0, "NO-BREAK SPACE")]
    [InlineData(0x202E, "RIGHT-TO-LEFT OVERRIDE")]
    [InlineData(0x0000, "NULL")]
    [InlineData(0x0085, "NEXT LINE")]
    [InlineData(0x0301, "COMBINING ACUTE ACCENT")]
    [InlineData(0x212B, "ANGSTROM SIGN")]
    [InlineData(0xFFFD, "REPLACEMENT CHARACTER")]
    [InlineData(0xE0067, "TAG LATIN SMALL LETTER G")]
    [InlineData(0x4E00, "CJK UNIFIED IDEOGRAPH-4E00")]
    [InlineData(0x2F800, "CJK COMPATIBILITY IDEOGRAPH-2F800")]
    [InlineData(0x17000, "TANGUT IDEOGRAPH-17000")]
    public void GetName_ReturnsUnicodeName(int codePoint, string expected)
    {
        Assert.Equal(expected, Data.GetName(codePoint));
    }

    [Fact]
    public void GetName_ReturnsNullForCharactersOutsideStoredSubset()
    {
        Assert.Null(Data.GetName('!'));
        Assert.Null(Data.GetName('Q'));
        Assert.Null(Data.GetName(0x1F600));
        Assert.Null(Data.GetName(0xD800));
    }

    [Theory]
    [InlineData(0x200B, "ZWSP")]
    [InlineData(0x00A0, "NBSP")]
    [InlineData(0x202E, "RLO")]
    [InlineData(0xFEFF, "BOM")]
    [InlineData(0x0009, "HT")]
    [InlineData(0x2066, "LRI")]
    public void GetAbbreviation_ReturnsFirstAbbreviation(int codePoint, string expected)
    {
        Assert.Equal(expected, Data.GetAbbreviation(codePoint));
    }

    [Theory]
    [InlineData(0x2764, 0xFE0F, true)]
    [InlineData(0x2764, 0xFE0E, true)]
    [InlineData(0x0031, 0xFE0F, true)]
    [InlineData(0x0041, 0xFE0F, false)]
    [InlineData(0x1F600, 0xFE0F, false)]
    public void IsVariationSequence_UsesStandardizedAndEmojiSequences(int baseCodePoint, int selector, bool expected)
    {
        Assert.Equal(expected, Data.IsVariationSequence(baseCodePoint, selector));
    }

    [Theory]
    [InlineData(0x0041, "Latin")]
    [InlineData(0x0456, "Cyrillic")]
    [InlineData(0x0E01, "Thai")]
    [InlineData(0x0301, "Inherited")]
    [InlineData(0x0020, "Common")]
    [InlineData(0x0378, "Unknown")]
    public void GetScriptName_ReturnsScript(int codePoint, string expected)
    {
        Assert.Equal(expected, Data.GetScriptName(codePoint));
        Assert.Equal(Data.GetScriptId(expected), Data.GetScriptId(codePoint));
    }

    [Fact]
    public void GetCombiningClass_ReturnsCanonicalCombiningClass()
    {
        Assert.Equal(230, Data.GetCombiningClass(0x0301));
        Assert.Equal(220, Data.GetCombiningClass(0x0323));
        Assert.Equal(0, Data.GetCombiningClass('a'));
    }

    [Fact]
    public void GetPropertyNames_ListsOfficialNames()
    {
        Assert.Equal(["Default_Ignorable_Code_Point", "Join_Control"], Data.GetPropertyNames(0x200D));
        Assert.Empty(Data.GetPropertyNames('a'));
    }

    [Theory]
    [InlineData("[Version]\n16.0.0\n[Unknown section]\n")]
    [InlineData("[Version]\n16.0.0\n[Canonical_Combining_Class]\nnot-a-range;230\n")]
    [InlineData("[Canonical_Combining_Class]\n0300;230\n")]
    [InlineData("[Version]\n16.0.0\n[Name]\n0041\n")]
    public void Parse_RejectsMalformedData(string content)
    {
        Assert.Throws<InvalidDataException>(() => UnicodeReferenceData.Parse(new StringReader(content)));
    }

    [Fact]
    public void Resource_IsEmbeddedInCoreAssembly()
    {
        var assembly = typeof(UnicodeReferenceData).Assembly;
        Assert.Contains(UnicodeReferenceData.ResourceName, assembly.GetManifestResourceNames());
        Assert.NotNull(assembly.GetCustomAttribute<AssemblyProductAttribute>());
    }
}
