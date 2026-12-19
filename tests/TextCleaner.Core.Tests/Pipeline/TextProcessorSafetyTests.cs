using System.Globalization;
using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Pipeline;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Core.Tests.Pipeline;

/// <summary>
/// Сохранность текста при очистке: защищённые фрагменты, неизменность исходного текста, пересечение правил,
/// положение правок после нескольких замен и идемпотентность.
/// </summary>
public sealed class TextProcessorSafetyTests
{
    private static readonly TextProcessor Processor = new();

    /// <summary>Фрагменты случайных текстов: символы, на стыках которых правила очистки легко ошибиться.</summary>
    private static readonly string[] Fragments =
    [
        " ", " ", " ", "\t", "\u00A0", "\u202F", "\u2000", "\u2003", "\u2009", "\u200B", "\u200B", "\u00AD", "\u00AD", "\uFEFF",
        "a", "Z", "б", "Т", "ї", "і\u0308", "e\u0301", "\u0301", "\u0308", "\u0338", "<", "1", "0", ".", ",", ";", "(", "»", "’", "-",
        "—", "`", "```", "~", "\r", "\n", "\r\n", "\u2028", "\u0085", "\u200D", "\u200C", "\u2060", "\u2066", "\uFE0F", "\u037E",
        "\u1FEF", "\uF900", "\U0001F1FA", "\U0001F3FD", "\U0001F44D", "\u1100", "\u1161", "\u0600", "\uD800", "\uDC00",
        "https://", "www.", "@", "example.com", "10.1000/", "ISBN ", "978", "ISBN 9780000000000", "user@example.com", "   ```",
        "\u0958", "\u2ADC", "\u0387", "\uFE58", "\uFE63", "\uFF0D",
    ];

    /// <summary>Буквы и слова двух алфавитов и символы рядом с ними, от которых зависит исправление похожих букв.</summary>
    private static readonly string[] LetterFragments =
    [
        " ", " ", " ", " ", "\n", "\t", "c", "i", "i", "o", "p", "a", "y", "C", "I", "T", "A", "w", "n", "\u00EF", "\u00EB", "\u212A",
        "и", "н", "в", "с", "а", "у", "і", "ї", "А", "Ш", "ы", "ё", "е\u0308", "\u0301", "\u0308", "\u0338", "\u00AD", "\u200B",
        "\u00A0", "\u2060", "'", "’", "\u02BC", "-", "—", ".", ",", "\u037E", "(", "»", "=", "_", "#", "/", "<", ">", "1", "\uFE63", "\uFF0D",
        "\u4E2D", "\u2ADC", "`", "@", "a@b.com", "www.", "\u0063истема", "пр\u006Fцес", "в\u0069д", "ц\u0069на", "ус\u0069",
        "\u0050ном", "\u0061\u0070\u0070ка", "yci", "Н\u0061",
    ];

    [Theory]
    [InlineData("https://example.com/Укра\u00ADїна Укра\u00ADїна", "https://example.com/Укра\u00ADїна Україна")]
    [InlineData("https://example.com/a\u200B  b", "https://example.com/a\u200B  b")] // промежуток пересекает конец ссылки
    [InlineData("www.example.com/e\u0301 e\u0301", "www.example.com/e\u0301 \u00E9")]
    [InlineData("a.\u200Buser@example.com, a.\u200Bслово", "a.\u200Buser@example.com, a.слово")] // без U+200B адрес стал бы другим
    [InlineData("user@example.com-\u200Bx", "user@example.com-\u200Bx")] // без U+200B домен «com-x» — уже не адрес
    [InlineData("doi:10.1000/Укра\u00ADїна Укра\u00ADїна", "doi:10.1000/Укра\u00ADїна Україна")]
    [InlineData("ISBN 978\u00A05\u00A012\u00A0345678\u00A09", "ISBN 978\u00A05\u00A012\u00A0345678\u00A09")]
    [InlineData("`a  b\u00A0c` a  b", "`a  b\u00A0c` a b")]
    [InlineData("```\nx = 1 \ny\u00A0=\u00A0\u200B2\n```\nтекст \n", "```\nx = 1 \ny\u00A0=\u00A0\u200B2\n```\nтекст\n")]
    [InlineData("\uFEFF```\nx = 1 \n```\nтекст ", "```\nx = 1 \n```\nтекст")] // блок кода сразу после метки порядка байтов
    public void ProtectedFragments_AreNotChanged(string source, string expected)
    {
        Assert.Equal(expected, Process(source).Text);
    }

    [Fact]
    public void Process_DoesNotChangeSourceTextAndAnalysis()
    {
        var source = string.Concat("\uFEFFУкра\u00ADїна  ", "і\u0308жак\u00A0\r\n");
        var copy = new string(source.AsSpan());
        var analysis = new TextAnalyzer().Analyze(source, TestContext.Current.CancellationToken);
        var issueCount = analysis.Issues.Count;

        var result = Processor.Process(analysis, ProcessingProfileKind.Standard, TestContext.Current.CancellationToken);

        Assert.Equal("Україна їжак\r\n", result.Text);
        Assert.Same(analysis, result.Analysis);
        Assert.Same(source, result.SourceText);
        Assert.Equal(copy, source);
        Assert.Equal(issueCount, analysis.Issues.Count);
    }

    [Theory]
    [InlineData("cafe\u0301\u2000bar", "caf\u00E9 bar")] // замена U+2000 и нормализация соседней буквы
    [InlineData("слово \u200B\u00A0 слово", "слово слово")] // U+200B между пробелами: одно удаление, не два
    [InlineData("-\u200Bа\u00A0в", "-а в")] // удаляемый U+200B не делает «а» отдельным словом
    [InlineData("x\u037E\u00A0Слово", "x; Слово")] // U+037E после нормализации — точка с запятой
    [InlineData("<\u0338\u200B1", "\u226E1")] // «<» и U+0338 после нормализации — один знак «≮», не часть слова
    public void OverlappingRules_GiveStableResult(string source, string expected)
    {
        var result = Process(source);

        Assert.Equal(expected, result.Text);
        Assert.False(Process(result.Text).IsChanged);
    }

    [Fact]
    public void Edits_HaveSourceAndResultPositions_AfterSeveralReplacements()
    {
        const string Source = "\uFEFFСлово  текст\u00A0далі Укра\u00ADїна і\u0308жак";
        var result = Process(Source);

        TextEdit[] expected =
        [
            new("invisible.byte-order-mark", new TextSpan(0, 1), string.Empty, new TextSpan(0, 0)),
            new("whitespace.repeated-spaces", new TextSpan(7, 1), string.Empty, new TextSpan(6, 0)),
            new("whitespace.no-break-space", new TextSpan(13, 1), " ", new TextSpan(11, 1)),
            new("invisible.soft-hyphen", new TextSpan(23, 1), string.Empty, new TextSpan(21, 0)),
            new("normalization.not-nfc", new TextSpan(28, 2), "ї", new TextSpan(25, 1)),
        ];
        Assert.Equal("Слово текст далі Україна їжак", result.Text);
        Assert.Equal(expected, result.Edits);
        Assert.Equal(3, result.RemovedCount);
        Assert.Equal(3, result.ReplacedCount);
        Assert.Equal(29, result.GraphemeCount);
        Assert.Equal(5, result.WordCount);

        // Смещения между правками сдвигаются на разницу длин; смещение внутри замены переходит к её началу (29 → 25).
        int[] sourceOffsets = [0, 1, 8, 13, 14, 24, 28, 29, 30, 33];
        int[] resultOffsets = [0, 0, 6, 11, 12, 21, 25, 25, 26, 29];
        Assert.Equal(resultOffsets, sourceOffsets.Select(result.MapToResult));
        int[] sourceStarts = [1, 8, 13, 14, 24, 28, 30, 33];
        Assert.Equal(sourceStarts, resultOffsets.Distinct().Select(result.MapToSource));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.MapToResult(Source.Length + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.MapToSource(-1));
    }

    /// <summary>
    /// Случайные тексты из «трудных» фрагментов (с фиксированным начальным значением, поэтому проверка воспроизводима):
    /// правки упорядочены и не пересекают защищённые фрагменты, результат совпадает с применением правок,
    /// карта смещений монотонна, а повторная обработка ничего не меняет.
    /// </summary>
    [Theory]
    [InlineData(ProcessingProfileKind.Safe, false)]
    [InlineData(ProcessingProfileKind.Standard, false)]
    [InlineData(ProcessingProfileKind.Standard, true)]
    public void RandomTexts_AreProcessedConsistentlyAndIdempotently(ProcessingProfileKind profile, bool fromLetters)
    {
        var fragments = fromLetters ? LetterFragments : Fragments;
        var random = new Random(20261219);
        var failures = new List<string>();
        for (var iteration = 0; iteration < 3000 && failures.Count < 10; iteration++)
        {
            var builder = new StringBuilder();
            for (var count = random.Next(1, 25); count > 0; count--)
            {
                builder.Append(fragments[random.Next(fragments.Length)]);
            }

            var source = builder.ToString();
            var result = Process(source, profile);
            var error = FindInconsistency(result);
            if (error is null && Process(result.Text, profile) is { IsChanged: true } repeated)
            {
                error = "повторная обработка дала " + Escape(repeated.Text);
            }

            if (error is not null)
            {
                failures.Add($"{Escape(source)} → {Escape(result.Text)}: {error}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static string? FindInconsistency(ProcessingResult result)
    {
        var source = result.SourceText;
        var builder = new StringBuilder();
        var copied = 0;
        foreach (var edit in result.Edits)
        {
            if (edit.SourceSpan.Start < copied || edit.SourceSpan.Length == 0)
            {
                return "правки не упорядочены или пересекаются";
            }

            if (result.Analysis.ProtectedSpans.Any(span => span.Span.OverlapsWith(edit.SourceSpan)))
            {
                return "правка пересекает защищённый фрагмент";
            }

            builder.Append(source, copied, edit.SourceSpan.Start - copied);
            if (builder.Length != edit.ResultSpan.Start || edit.ResultSpan.Length != edit.Replacement.Length)
            {
                return "неверное положение правки в результате";
            }

            builder.Append(edit.Replacement);
            copied = edit.SourceSpan.End;
        }

        builder.Append(source, copied, source.Length - copied);
        if (!string.Equals(builder.ToString(), result.Text, StringComparison.Ordinal))
        {
            return "результат не совпадает с применением правок";
        }

        var previous = 0;
        for (var offset = 0; offset <= source.Length; offset++)
        {
            var mapped = result.MapToResult(offset);
            if (mapped < previous || mapped > result.Text.Length)
            {
                return "карта смещений не монотонна";
            }

            previous = mapped;
        }

        return previous == result.Text.Length ? null : "конец исходного текста не переходит в конец результата";
    }

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length * 2);
        foreach (var character in text)
        {
            if (character is >= ' ' and <= '~' and not '\\')
            {
                builder.Append(character);
            }
            else
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
            }
        }

        return builder.ToString();
    }

    private static ProcessingResult Process(string text, ProcessingProfileKind profile = ProcessingProfileKind.Standard) =>
        Processor.Process(text, profile, TestContext.Current.CancellationToken);
}
