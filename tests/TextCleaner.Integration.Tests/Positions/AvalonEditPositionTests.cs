using System.Text;
using ICSharpCode.AvalonEdit.Document;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Integration.Tests.Positions;

/// <summary>
/// Позиции замечаний ядра совпадают с позициями модели документа AvalonEdit, с которой работает интерфейс:
/// номер строки и столбца по смещению UTF-16, разбиение на строки (CR, LF и CRLF; NEL, LS и PS строк не разделяют),
/// столбцы в единицах UTF-16 (символ вне базовой плоскости занимает два столбца).
/// </summary>
/// <remarks>
/// Тексты с непарными суррогатами задаются в коде, а не в атрибутах теорий: xUnit заменяет непарные суррогаты
/// в данных теорий на U+FFFD (см. docs/DEVELOPMENT.md).
/// </remarks>
public sealed class AvalonEditPositionTests
{
    private static readonly (string Name, string Text)[] Cases =
    [
        ("LF", "Первая\u200Bстрока\nвторая\u00A0строка\nтретья\u200B"),
        ("CRLF", "Первая\u200Bстрока\r\nвторая\u00A0строка\r\n\u200Bтретья"),
        ("CR", "Первая\u200Bстрока\rвторая\u00A0строка\r\u200B"),
        ("Mixed", "a\u200B\r\nb\u00A0\nc\u2009\rd\u200B\r\n\r\n\n\re\u200B"),
        ("NEL, LS, PS", "a\u0085b\u200Bc\u2028d\u200Be\u2029f\u200B\ng\u0085\u200B"),
        ("Supplementary", "😀\u200B😀\n𝐀𝐁\u200B\r\n👍🏽\u200B"),
        ("Trailing break", "a\u200B\n"),
        ("Only breaks", "\n\r\n\r"),
        ("Controls", "a\u0000b\tc\u000Bd\u000Ce\u007F\n\u0001"),
    ];

    public static TheoryData<string, string> Texts
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var (name, text) in Cases)
            {
                data.Add(name, text);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void IssuePositions_MatchAvalonEditLocations(string name, string text)
    {
        AssertPositionsMatch(name, text);
    }

    [Fact]
    public void IssuePositions_MatchAvalonEditLocations_WithLoneSurrogates()
    {
        AssertPositionsMatch("Lone surrogates", "a\uD800\u200Bb\n\uDC00c\u200B\r\n😀\uD83D\u200B");
    }

    [Fact]
    public void IssuePositions_MatchAvalonEditLocations_InGeneratedText()
    {
        // Псевдослучайный текст с фиксированным начальным значением: результат воспроизводим
        string[] pieces =
        [
            "слово", " ", "\u200B", "\u00A0", "\r\n", "\n", "\r", "\u0085", "\u2028", "\u2029", "😀", "e\u0301",
            "  ", "\t", "\u202E", "\u2066", "\u2069", "\uFEFF", "\u00AD", "\u0000", "\uD800", "\uDC00", "\uFFFD",
            "https://example.com/путь", "`код`",
        ];
        var random = new Random(20261218);
        var builder = new StringBuilder();
        for (var i = 0; i < 5_000; i++)
        {
            builder.Append(pieces[random.Next(pieces.Length)]);
        }

        AssertPositionsMatch("Generated", builder.ToString());
    }

    [Fact]
    public void LineCount_MatchesAvalonEdit()
    {
        foreach (var (name, text) in Cases)
        {
            var document = new TextDocument(text);
            var statistics = Analyze(text).Statistics;
            Assert.True(document.LineCount == statistics.LineCount, $"{name}: AvalonEdit {document.LineCount}, ядро {statistics.LineCount}");
        }

        // Пустой текст: в ядре 0 строк, в AvalonEdit документ всегда содержит одну (пустую) строку
        Assert.Equal(0, Analyze(string.Empty).Statistics.LineCount);
        Assert.Equal(1, new TextDocument(string.Empty).LineCount);
    }

    private static void AssertPositionsMatch(string name, string text)
    {
        var result = Analyze(text);
        var document = new TextDocument(text);

        Assert.NotEmpty(result.Issues);
        foreach (var issue in result.Issues)
        {
            var location = document.GetLocation(issue.Span.Start);
            Assert.True(
                location.Line == issue.Position.Line && location.Column == issue.Position.Column,
                $"{name}: {issue.RuleId} {issue.Span}: ядро {issue.Position}, AvalonEdit {location.Line}:{location.Column}");

            // Обратное преобразование AvalonEdit даёт то же смещение
            Assert.Equal(issue.Span.Start, document.GetOffset(issue.Position.Line, issue.Position.Column));
        }
    }

    private static TextAnalysisResult Analyze(string text) =>
        new TextAnalyzer().Analyze(text, TestContext.Current.CancellationToken);
}
