using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Statistics;

/// <summary>
/// Проверяет статистику текста.
/// </summary>
public sealed class TextStatisticsTests
{
    [Fact]
    public void EmptyText_HasZeroStatistics()
    {
        var statistics = TestAnalysis.Analyze(string.Empty).Statistics;

        Assert.Equal(0, statistics.Utf16Length);
        Assert.Equal(0, statistics.ScalarValueCount);
        Assert.Equal(0, statistics.InvalidUtf16CodeUnitCount);
        Assert.Equal(0, statistics.GraphemeCount);
        Assert.Equal(0, statistics.WordCount);
        Assert.Equal(0, statistics.LineCount);
        Assert.Equal(0, statistics.LineBreaks.Total);
        Assert.Equal(0, statistics.Issues.Total);
    }

    [Theory]
    [InlineData("a", 1, 1, 1)]
    [InlineData("\U0001F600", 2, 1, 1)]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", 8, 5, 1)]
    [InlineData("\U0001F44D\U0001F3FD", 4, 2, 1)]
    [InlineData("\U0001F1FA\U0001F1E6", 4, 2, 1)]
    [InlineData("е\u0301", 2, 2, 1)]
    [InlineData("\r\n", 2, 2, 1)]
    // .NET 10 не применяет правило GB9c (UAX #29, Unicode 15.1) для индийских лигатур: «स्ते» — две графемы.
    [InlineData("\u0928\u092E\u0938\u094D\u0924\u0947", 6, 6, 4)]
    public void Lengths_CountUtf16ScalarsAndGraphemes(string text, int utf16, int scalars, int graphemes)
    {
        var statistics = TestAnalysis.Analyze(text).Statistics;

        Assert.Equal(utf16, statistics.Utf16Length);
        Assert.Equal(scalars, statistics.ScalarValueCount);
        Assert.Equal(graphemes, statistics.GraphemeCount);
    }

    [Fact]
    public void LoneSurrogate_IsSeparateGrapheme()
    {
        var statistics = TestAnalysis.Analyze("a\uD800").Statistics;

        Assert.Equal(2, statistics.Utf16Length);
        Assert.Equal(1, statistics.ScalarValueCount);
        Assert.Equal(2, statistics.GraphemeCount);
        Assert.Equal(1, statistics.InvalidUtf16CodeUnitCount);
    }

    [Fact]
    public void IssueCounts_MatchIssues()
    {
        var result = TestAnalysis.Analyze("a\0b\u200Bc\u00A0d  e\uD800 \r\nf\n");

        var counts = result.Statistics.Issues;
        Assert.Equal(result.Issues.Count, counts.Total);
        foreach (var severity in Enum.GetValues<IssueSeverity>())
        {
            Assert.Equal(result.Issues.Count(issue => issue.Severity == severity), counts.BySeverity[severity]);
        }

        foreach (var category in Enum.GetValues<IssueCategory>())
        {
            Assert.Equal(result.Issues.Count(issue => issue.Category == category), counts.ByCategory[category]);
        }

        Assert.Equal(2, counts.BySeverity[IssueSeverity.Critical]);
        Assert.Equal(Enum.GetValues<IssueSeverity>(), counts.BySeverity.Keys);
        Assert.Equal(Enum.GetValues<IssueCategory>(), counts.ByCategory.Keys);
    }

    [Fact]
    public void Statistics_ForMultilingualText()
    {
        const string Text = "Україна — п’ять об'єктів.\r\nРоссия: ёлка.\r\nEnglish text, COVID-19.\r\n";

        var statistics = TestAnalysis.Analyze(Text).Statistics;

        Assert.Equal(Text.Length, statistics.Utf16Length);
        Assert.Equal(Text.Length, statistics.ScalarValueCount);
        Assert.Equal(Text.Length - 3, statistics.GraphemeCount);
        Assert.Equal(8, statistics.WordCount);
        Assert.Equal(4, statistics.LineCount);
        Assert.Equal(3, statistics.LineBreaks.CarriageReturnLineFeed);
    }
}
