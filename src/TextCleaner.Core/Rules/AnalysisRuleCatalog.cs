using TextCleaner.Core.Rules.BidirectionalText;
using TextCleaner.Core.Rules.CombiningMarks;
using TextCleaner.Core.Rules.ControlCharacters;
using TextCleaner.Core.Rules.Encoding;
using TextCleaner.Core.Rules.Homoglyphs;
using TextCleaner.Core.Rules.InvisibleCharacters;
using TextCleaner.Core.Rules.LineBreaks;
using TextCleaner.Core.Rules.Typography;
using TextCleaner.Core.Rules.UnicodeNormalization;
using TextCleaner.Core.Rules.Whitespace;

namespace TextCleaner.Core.Rules;

/// <summary>
/// Перечень всех правил анализа. Описание правил — в docs/UNICODE-RULES.md.
/// </summary>
public static class AnalysisRuleCatalog
{
    private static readonly IReadOnlyList<IIssueDetector> DefaultDetectors = CreateDetectors();

    /// <summary>Все правила, упорядоченные по идентификатору.</summary>
    public static IReadOnlyList<AnalysisRule> Rules { get; } =
        [.. DefaultDetectors.SelectMany(detector => detector.Rules).OrderBy(rule => rule.Id, StringComparer.Ordinal)];

    /// <summary>Возвращает правило по идентификатору или <see langword="null"/>, если такого правила нет.</summary>
    public static AnalysisRule? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        foreach (var rule in Rules)
        {
            if (string.Equals(rule.Id, id, StringComparison.Ordinal))
            {
                return rule;
            }
        }

        return null;
    }

    /// <summary>Детекторы всех правил в порядке применения.</summary>
    internal static IReadOnlyList<IIssueDetector> Detectors => DefaultDetectors;

    private static IIssueDetector[] CreateDetectors() =>
    [
        new EncodingDetector(),
        new ControlCharacterDetector(),
        new BidiControlDetector(),
        new InvisibleCharacterDetector(),
        new WhitespaceDetector(),
        new LineBreakDetector(),
        new NormalizationDetector(),
        new CombiningMarkDetector(),
        new HomoglyphDetector(),
        new DashDetector(),
    ];
}
