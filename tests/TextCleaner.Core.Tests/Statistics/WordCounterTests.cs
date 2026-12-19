using TextCleaner.Core.Analysis.Statistics;

namespace TextCleaner.Core.Tests.Statistics;

/// <summary>
/// Проверяет подсчёт слов по правилам docs/UNICODE-RULES.md (раздел «Статистика»).
/// </summary>
public sealed class WordCounterTests
{
    [Theory]
    [InlineData("Україна", 1)]
    [InlineData("п’ять", 1)]
    [InlineData("об'єкт", 1)]
    [InlineData("північно-східний", 1)]
    [InlineData("COVID-19", 1)]
    [InlineData("Hello world", 2)]
    [InlineData("2026", 0)]
    [InlineData("\U0001F600", 0)]
    public void Count_MatchesSpecificationExamples(string text, int expected)
    {
        Assert.Equal(expected, Count(text));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   \t\r\n ", 0)]
    [InlineData("п\u02BCять", 1)]
    [InlineData("м`ята", 1)]
    [InlineData("rock'n'roll", 1)]
    [InlineData("'quoted'", 1)]
    [InlineData("e-mail", 1)]
    [InlineData("5-й клас", 2)]
    [InlineData("слово—слово", 2)]
    [InlineData("слово – слово", 2)]
    [InlineData("--", 0)]
    [InlineData("a--b", 2)]
    [InlineData("т. е.", 2)]
    [InlineData("snake_case", 1)]
    [InlineData("сло\u00ADво", 1)]
    [InlineData("сло\u200Bво", 2)]
    [InlineData("е\u0301лка", 1)]
    [InlineData("\u0456\u0308жак", 1)]
    [InlineData("\u2160\u2161", 0)]
    [InlineData("x²", 1)]
    [InlineData("C# і .NET", 3)]
    [InlineData("\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645", 1)]
    [InlineData("日本語のテキスト", 1)]
    [InlineData("Ελληνικά κείμενα", 2)]
    public void Count_AppliesDocumentedRules(string text, int expected)
    {
        Assert.Equal(expected, Count(text));
    }

    [Fact]
    public void Count_TreatsLoneSurrogateAsSeparator()
    {
        Assert.Equal(2, Count("word\uD800word"));
        Assert.Equal(2, Count("word\uDC00word"));
    }

    [Fact]
    public void Count_HandlesSentenceWithPunctuation()
    {
        Assert.Equal(9, Count("Це — перше речення. А це, друге: з дефісом північно-західний!"));
    }

    private static int Count(string text) => WordCounter.Count(text, TestContext.Current.CancellationToken);
}
