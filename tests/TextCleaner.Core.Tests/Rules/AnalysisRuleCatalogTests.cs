using System.Text.RegularExpressions;
using TextCleaner.Core.Rules;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет каталог правил: уникальность и формат идентификаторов.
/// </summary>
public sealed partial class AnalysisRuleCatalogTests
{
    [Fact]
    public void RuleIds_AreUniqueAndWellFormed()
    {
        var ids = AnalysisRuleCatalog.Rules.Select(rule => rule.Id).ToArray();

        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ids, id => Assert.Matches(RuleIdPattern(), id));
        Assert.Equal(ids.Order(StringComparer.Ordinal), ids);
    }

    [Fact]
    public void Rules_HaveTitles()
    {
        Assert.All(AnalysisRuleCatalog.Rules, rule => Assert.False(string.IsNullOrWhiteSpace(rule.Title)));
    }

    [Fact]
    public void Catalog_ContainsExpectedRules()
    {
        string[] expected =
        [
            "bidi.embedding", "bidi.isolate", "bidi.mark", "bidi.override",
            "combining.excessive-marks", "combining.orphan-mark", "combining.repeated-mark",
            "control.c0", "control.c1", "control.delete", "control.form-feed", "control.null", "control.vertical-tab",
            "encoding.noncharacter", "encoding.object-replacement-character", "encoding.private-use",
            "encoding.replacement-character", "encoding.unassigned", "encoding.unpaired-high-surrogate",
            "encoding.unpaired-low-surrogate",
            "homoglyph.ambiguous-word", "homoglyph.cyrillic-in-latin", "homoglyph.latin-in-cyrillic",
            "invisible.byte-order-mark", "invisible.combining-grapheme-joiner", "invisible.default-ignorable",
            "invisible.format-character", "invisible.mongolian-vowel-separator", "invisible.soft-hyphen", "invisible.tag",
            "invisible.variation-selector", "invisible.word-joiner", "invisible.zero-width-joiner",
            "invisible.zero-width-non-joiner", "invisible.zero-width-space",
            "line-break.line-separator", "line-break.mixed", "line-break.next-line", "line-break.paragraph-separator",
            "normalization.not-nfc",
            "typography.presentation-dash", "typography.special-hyphen",
            "whitespace.ideographic-space", "whitespace.mixed-sequence", "whitespace.narrow-no-break-space",
            "whitespace.no-break-space", "whitespace.other-space", "whitespace.repeated-spaces", "whitespace.trailing",
            "whitespace.typographic-space",
        ];

        Assert.Equal(expected, AnalysisRuleCatalog.Rules.Select(rule => rule.Id));
    }

    [Fact]
    public void Find_ReturnsRuleOrNull()
    {
        Assert.Equal("invisible.zero-width-space", AnalysisRuleCatalog.Find("invisible.zero-width-space")?.Id);
        Assert.Null(AnalysisRuleCatalog.Find("unknown.rule"));
    }

    [GeneratedRegex("^[a-z]+(-[a-z]+)*\\.[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex RuleIdPattern();
}
