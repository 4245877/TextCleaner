using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Rules;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Analysis;

/// <summary>
/// Проверяет анализатор в целом: отсутствие ложных срабатываний, сохранность текста, позиции, порядок,
/// детерминизм, отмену и производительность.
/// </summary>
public sealed partial class TextAnalyzerTests
{
    public static TheoryData<string> CleanTexts => new()
    {
        "Україна — держава у Східній Європі. Її столиця — Київ. Ґанок, їжак, єнот, пір’я, сім'я, м’ясо.",
        "Россия — страна. Съешь же ещё этих мягких французских булок, да выпей чаю. Ёлка, объём, подъезд.",
        "The quick brown fox jumps over the lazy dog. It's a well-known pangram; e.g., API, HTTP/2, C#, .NET 10, U.S.A.",
        "Formula: ∑ xᵢ ≤ 10 × y ± 3; √2 ≈ 1.414, ∞ ≠ 0, ∫ f(x) dx, α + β = γ, 5 °C, 90°, ½, ‰, №5, § 3.",
        "Бібліографія: Іваненко І. І. Назва книги / І. І. Іваненко. — Київ : Наук. думка, 2020. — 256 с.",
        "Smith, J. (2020). Title of the article. Journal of Examples, 12(3), 45–67.",
        "שלום עולם! مرحبا بالعالم. नमस्ते दुनिया। 你好，世界。 こんにちは世界。 안녕하세요.",
        "Ελληνικά, Հայերեն, ქართული, ไทย, ລາວ.",
    };

    [Theory]
    [MemberData(nameof(CleanTexts))]
    public void CleanText_HasNoIssues(string text)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.True(result.Issues.Count == 0, result.Issues.Describe());
        Assert.Equal(NormalizationStatus.Normalized, result.Normalization.Status);
    }

    [Theory]
    [InlineData("Emoji: \U0001F600 \U0001F44D\U0001F3FD \U0001F1FA\U0001F1E6 \U0001F468\u200D\U0001F469\u200D\U0001F467 \u2764\uFE0F 1\uFE0F\u20E3")]
    [InlineData("Ціна: 15\u00A0грн, 1\u202F000\u00A0000 — число.")]
    [InlineData("\uFEFFТекст із файлу з BOM.")]
    [InlineData("Список літератури: https://doi.org/10.1000/xyz, ISBN 978-3-16-148410-0, user@example.com.")]
    [InlineData("עברית \u2067English\u2069 עברית")]
    public void TypicalUnicodeText_HasOnlyInformationalIssues(string text)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.True(result.Problems().Length == 0, result.Problems().Describe());
    }

    [Fact]
    public void Descriptions_DoNotAttributeTextToArtificialIntelligence()
    {
        // Необычные символы Unicode сами по себе не доказывают использование искусственного интеллекта,
        // поэтому описания замечаний не должны его упоминать.
        var forbidden = ArtificialIntelligencePattern();
        var text = BuildTextWithAllRules();

        var result = TestAnalysis.Analyze(text);

        Assert.NotEmpty(result.Issues);
        Assert.All(result.Issues, issue => Assert.DoesNotMatch(forbidden, issue.Description + " " + issue.Details));
        Assert.All(AnalysisRuleCatalog.Rules, rule => Assert.DoesNotMatch(forbidden, rule.Title));
    }

    [Fact]
    public void Analysis_DoesNotChangeText()
    {
        var text = BuildTextWithAllRules();
        var copy = new string(text.AsSpan());

        var result = TestAnalysis.Analyze(text);

        Assert.Same(text, result.Text);
        Assert.Equal(copy, text, StringComparer.Ordinal);
        Assert.True(copy.AsSpan().SequenceEqual(text.AsSpan()));
    }

    [Fact]
    public void Issues_AreSortedAndWithinText()
    {
        var result = TestAnalysis.Analyze(BuildTextWithAllRules());

        for (var index = 1; index < result.Issues.Count; index++)
        {
            var previous = result.Issues[index - 1];
            var current = result.Issues[index];
            var order = previous.Span.Start != current.Span.Start
                ? previous.Span.Start.CompareTo(current.Span.Start)
                : previous.Span.Length != current.Span.Length
                    ? current.Span.Length.CompareTo(previous.Span.Length)
                    : string.CompareOrdinal(previous.RuleId, current.RuleId);
            Assert.True(order < 0, $"{previous} / {current}");
        }

        Assert.All(result.Issues, issue => Assert.True(issue.Span.End <= result.Text.Length && issue.Span.Length > 0));
    }

    [Fact]
    public void Positions_MatchOffsets()
    {
        var text = BuildTextWithAllRules();
        var result = TestAnalysis.Analyze(text);

        foreach (var issue in result.Issues)
        {
            var line = 1;
            var lineStart = 0;
            for (var offset = 0; offset < issue.Span.Start; offset++)
            {
                if (text[offset] == '\n' || (text[offset] == '\r' && (offset + 1 >= text.Length || text[offset + 1] != '\n')))
                {
                    line++;
                    lineStart = offset + 1;
                }
            }

            Assert.Equal(new TextPosition(line, issue.Span.Start - lineStart + 1), issue.Position);
        }
    }

    [Fact]
    public void Analysis_IsDeterministic()
    {
        var text = BuildTextWithAllRules();

        var first = TestAnalysis.Analyze(text);
        var second = TestAnalysis.Analyze(new string(text.AsSpan()));

        Assert.Equal(Describe(first), Describe(second));
        Assert.Equal(first.ProtectedSpans, second.ProtectedSpans);
        Assert.Equal(first.Normalization, second.Normalization);
    }

    [Fact]
    public void ParallelAnalyses_GiveIdenticalResults()
    {
        var text = BuildTextWithAllRules();
        var expected = Describe(TestAnalysis.Analyze(text));
        var analyzer = new TextAnalyzer();

        var results = new string[8];
        Parallel.For(0, results.Length, index => results[index] = Describe(analyzer.Analyze(text, TestContext.Current.CancellationToken)));

        Assert.All(results, result => Assert.Equal(expected, result));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData(" ")]
    [InlineData("\n")]
    [InlineData("\u0301")]
    [InlineData("\u200B")]
    [InlineData("\U0001F600")]
    public void EdgeCases_AreAnalyzed(string text)
    {
        var result = TestAnalysis.Analyze(text);

        Assert.Equal(text.Length, result.Statistics.Utf16Length);
        Assert.Equal("16.0.0", result.UnicodeVersion);
    }

    [Fact]
    public void LoneSurrogate_IsAnalyzed()
    {
        // Строки с непарными суррогатами не передаются через InlineData: xUnit сериализует данные теорий
        // в UTF-8, и непарный суррогат при этом заменяется.
        var result = TestAnalysis.Analyze("\uD800");

        Assert.Equal(1, result.Statistics.Utf16Length);
        Assert.Equal(1, result.Statistics.InvalidUtf16CodeUnitCount);
        Assert.Equal(1, result.Statistics.GraphemeCount);
        Assert.Equal(0, result.Statistics.ScalarValueCount);
    }

    [Fact]
    public void EveryIssue_ReferencesCatalogRule()
    {
        var result = TestAnalysis.Analyze(BuildTextWithAllRules());

        foreach (var issue in result.Issues)
        {
            var rule = AnalysisRuleCatalog.Find(issue.RuleId);
            Assert.NotNull(rule);
            Assert.Equal(rule.Category, issue.Category);
            Assert.False(string.IsNullOrWhiteSpace(issue.Description));
            Assert.False(string.IsNullOrEmpty(issue.CodePointNotation));
            Assert.False(string.IsNullOrEmpty(issue.DisplayText));
        }

        var usedRules = result.Issues.Select(issue => issue.RuleId).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(AnalysisRuleCatalog.Rules.Select(rule => rule.Id).Order(StringComparer.Ordinal), usedRules.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CanceledToken_StopsAnalysis()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => new TextAnalyzer().Analyze("text", cancellation.Token));
    }

    [Fact]
    public void Cancellation_StopsLongAnalysis()
    {
        var text = BuildLargeText(5_000_000);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(20));
        var watch = Stopwatch.StartNew();

        Assert.ThrowsAny<OperationCanceledException>(() => new TextAnalyzer().Analyze(text, cancellation.Token));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), watch.Elapsed.ToString());
    }

    [Fact]
    public void LargeMultilingualText_IsAnalyzedQuickly()
    {
        var text = BuildLargeText(1_000_000);
        TestAnalysis.Analyze(BuildLargeText(10_000));

        var watch = Stopwatch.StartNew();
        var result = TestAnalysis.Analyze(text);
        watch.Stop();

        TestContext.Current.SendDiagnosticMessage(
            $"1 000 000 символов: {watch.Elapsed.TotalMilliseconds:F0} мс, замечаний {result.Issues.Count}");
        Assert.Equal(text.Length, result.Statistics.Utf16Length);
        Assert.NotEmpty(result.Issues);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
    }

    /// <summary>Текст, в котором срабатывает каждое правило каталога.</summary>
    internal static string BuildTextWithAllRules() =>
        "Ab\uD83D c\uDE00 \uFFFD \uFFFC \uFDD0 \uE000 \u0378\r\n"
        + "\0 \u000B \u000C \u007F \u0001 \u0080\r\n"
        + "x\u200Fy \u202Bz \u202Dq\u202C \u2066w\u2069\r\n"
        + "сло\u200Bво a\u200Cb a\u200Db a\u2060b \u00ADx a\u034Fb a\u180Eb A\uFE0F x\U000E0068\U000E0069 a\u2062b a\uFFF9b\r\n"
        + "\uFEFF a\u00A0b a\u202Fb a\u2009b a\u3000b a\u1680b a   b a \u00A0b trailing \r\n"
        + "e\u0301 \u0301 a\u0300\u0301\u0302\u0303\u0304\u0305 \u0435\u0301\u0301 https://exa\u200Bmple.com `code  x`\r\n"
        + "\u0063истема прив\u0069т W\u043Erd \uFE58 \u2011\r\n"
        + "lf\nnel\u0085ls\u2028ps\u2029end";

    internal static string BuildLargeText(int length)
    {
        const string Paragraph =
            "Україна — держава у Східній Європі. П’ять об'єктів, північно-східний регіон, COVID-19.\r\n"
            + "Россия, «ёлка», объём — 15\u00A0км. The quick brown fox jumps over the lazy dog; user@example.com.\r\n"
            + "Emoji \U0001F600 \U0001F468\u200D\U0001F469\u200D\U0001F467 \u2764\uFE0F, math ∑ ≤ × ±; Ελληνικά, עברית, العربية, हिन्दी, 中文.\r\n"
            + "See https://example.org/path?x=1 and doi:10.1000/xyz123. Сло\u200Bво с невидимым символом, e\u0301.\r\n\r\n";

        var builder = new StringBuilder(length + Paragraph.Length);
        while (builder.Length < length)
        {
            builder.Append(Paragraph);
        }

        // Обрезка не должна разрывать суррогатную пару.
        var end = length;
        if (char.IsHighSurrogate(builder[end - 1]))
        {
            end--;
        }

        return builder.ToString(0, end);
    }

    [GeneratedRegex(@"\b(ИИ|ШІ|AI|LLM|GPT|ChatGPT)\b|искусственн|штучн|нейросет|нейромереж|сгенериров|згенеров|машинн\w* генерац", RegexOptions.IgnoreCase)]
    private static partial Regex ArtificialIntelligencePattern();

    private static string Describe(TextAnalysisResult result) => string.Join("\n", result.Issues.Select(issue =>
        $"{issue} | {issue.DisplayText} | {issue.CharacterName} | {issue.Description} | {issue.Details} | "
        + $"{string.Join(",", issue.UnicodeProperties)} | {issue.ProtectedSpan}"));
}
