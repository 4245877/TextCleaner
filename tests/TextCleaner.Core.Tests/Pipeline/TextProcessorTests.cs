using TextCleaner.Core.Models;
using TextCleaner.Core.Pipeline;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Core.Tests.Pipeline;

/// <summary>
/// Правила очистки: примеры из технического задания, различие профилей, символы, которые не меняются,
/// значимые пробелы, переносы строк и отступы.
/// </summary>
public sealed class TextProcessorTests
{
    private static readonly TextProcessor Processor = new();

    [Theory]
    [InlineData("Укра\u00ADїна", "Україна")]
    [InlineData("Система\u00A0менеджменту", "Система менеджменту")]
    [InlineData("Розвиток  підприємства", "Розвиток підприємства")]
    [InlineData("Розвиток\u2003підприємства", "Розвиток підприємства")]
    [InlineData("\uFEFFУкраїна", "Україна")]
    [InlineData("і\u0308жак", "їжак")]
    [InlineData("Слово\u200B текст", "Слово текст")]
    [InlineData("15\u00A0км", "15\u00A0км")]
    [InlineData("п’ять", "п’ять")]
    [InlineData("2020–2026", "2020–2026")]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", "\U0001F468\u200D\U0001F469\u200D\U0001F467")]
    public void Standard_SpecificationExamples(string source, string expected)
    {
        Assert.Equal(expected, Process(source).Text);
    }

    [Theory]
    [InlineData("\uFEFFУкраїна", "Україна")]
    [InlineData("і\u0308жак", "їжак")]
    [InlineData("Слово\u200B текст", "Слово текст")]
    [InlineData("Слово \u200B\u200Bтекст", "Слово текст")]
    [InlineData("Укра\u00ADїна", "Укра\u00ADїна")]
    [InlineData("Система\u00A0менеджменту", "Система\u00A0менеджменту")]
    [InlineData("Розвиток  підприємства", "Розвиток  підприємства")]
    [InlineData("Приклад\u200Bтексту", "Приклад\u200Bтексту")]
    [InlineData("слово\u200B, далі", "слово\u200B, далі")]
    [InlineData("рядок  \nрядок ", "рядок  \nрядок ")]
    [InlineData("а \u200B б", "а  б")]
    public void Safe_ChangesOnlyNormalizationByteOrderMarkAndZeroWidthSpacesNextToSpaces(string source, string expected)
    {
        Assert.Equal(expected, Process(source, ProcessingProfileKind.Safe).Text);
    }

    [Theory]
    [InlineData("Приклад\u200Bтексту")] // между буквами U+200B может быть единственной границей слов
    [InlineData("2020\u200B2026")]
    [InlineData("a\u200B\u0301")] // перед комбинируемым знаком
    [InlineData("\U0001F1FA\u200B\U0001F1E6")] // удаление соединило бы региональные индикаторы во флаг
    [InlineData("\U0001F44D\u200B\U0001F3FD")] // и эмодзи с модификатором цвета кожи
    [InlineData("a\u200B\u200Db")] // рядом с другим невидимым символом
    [InlineData("\u200B```")] // рядом с разметкой кода Markdown
    [InlineData("``\u200B`")]
    [InlineData("\r\u200B\n")] // CR и LF слились бы в один перенос CRLF
    [InlineData("\u1100\u200B\u1161")] // чамо хангыля соединились бы в слог
    public void Standard_KeepsZeroWidthSpace_WhenRemovalCouldChangeText(string source)
    {
        Assert.Equal(source, Process(source).Text);
    }

    [Theory]
    [InlineData("слово\u200B, далі", "слово, далі")]
    [InlineData("\u200BПочаток рядка", "Початок рядка")]
    [InlineData("кінець\u200B\nрядка", "кінець\nрядка")]
    [InlineData("(\u200Bдужки\u200B)", "(дужки)")]
    [InlineData("а \u200B б", "а б")]
    [InlineData("п\u200B’ять", "п’ять")]
    public void Standard_RemovesZeroWidthSpace_WhenWordsCannotBeJoined(string source, string expected)
    {
        Assert.Equal(expected, Process(source).Text);
    }

    [Theory]
    [InlineData("Укра\u00AD\u00ADїна", "Україна")]
    [InlineData("і\u0308\u00ADжак", "їжак")] // перед мягким переносом буква с комбинируемым знаком
    [InlineData("Hyphen\u00ADation", "Hyphenation")]
    [InlineData("Ελλη\u00ADνικά", "Ελληνικά")]
    [InlineData("слово \u00ADслово", "слово \u00ADслово")] // не внутри слова
    [InlineData("\u00ADслово", "\u00ADслово")]
    [InlineData("пів\u00AD-слова", "пів\u00AD-слова")]
    [InlineData("a\u00AD\u0301", "a\u00AD\u0301")]
    [InlineData("שלום\u00ADעולם", "שלום\u00ADעולם")] // письменность без правил переноса латиницы и кириллицы
    public void Standard_RemovesSoftHyphen_OnlyInsideOrdinaryWords(string source, string expected)
    {
        Assert.Equal(expected, Process(source).Text);
    }

    [Theory]
    [InlineData("1\u00A0000\u00A0000")] // числовые группы
    [InlineData("10\u2009000 і 10\u202F000")]
    [InlineData("5\u00A0%, 20\u00A0°C, 100\u00A0грн")] // число и единица измерения
    [InlineData("№\u00A05, §\u00A02, с.\u00A015")] // знак или сокращение перед числом
    [InlineData("у\u00A0місті, I\u00A0am")] // однобуквенные предлоги и союзы
    [InlineData("Т.\u00A0Г.\u00A0Шевченко")] // инициалы
    [InlineData("Шевченко\u00A0Т.\u00A0Г.")]
    [InlineData("і т.\u00A0д.")]
    [InlineData("слово\u00A0— слово")] // перед тире
    [InlineData("—\u00A0Привіт")]
    [InlineData("mot\u202F;")] // перед знаком препинания по правилам французского набора
    [InlineData("a\u00A0\u0301")] // основа комбинируемого знака
    [InlineData("слово\u00A0\U0001F600")]
    public void Standard_KeepsSignificantSpecialSpaces(string source)
    {
        Assert.Equal(source, Process(source).Text);
    }

    [Theory]
    [InlineData("слово\u202Fслово", "слово слово")]
    [InlineData("слово\u2009слово", "слово слово")]
    [InlineData("кінець.\u00A0Початок", "кінець. Початок")]
    [InlineData("слово\u00A0(примітка)", "слово (примітка)")]
    [InlineData("«цитата»\u00A0слово", "«цитата» слово")]
    [InlineData("слово\u00A0\u00A0слово", "слово слово")]
    [InlineData("слово \u00A0\u2003 слово", "слово слово")]
    [InlineData("15\u00A0\u00A0км", "15\u00A0км")] // лишний пробел удаляется, значимый неразрывный остаётся
    [InlineData("15 \u00A0км", "15\u00A0км")]
    public void Standard_ReplacesAndCollapsesSpacesInPlainText(string source, string expected)
    {
        Assert.Equal(expected, Process(source).Text);
    }

    [Theory]
    [InlineData("рядок \nнаступний", "рядок\nнаступний")]
    [InlineData("рядок\u00A0\u2003\r\nнаступний", "рядок\r\nнаступний")]
    [InlineData("абзац   \n\nабзац", "абзац\n\nабзац")]
    [InlineData("текст   ", "текст")]
    [InlineData("a \r\nb \rc \nd \u2028e \u2029f \u0085g", "a\r\nb\rc\nd\u2028e\u2029f\u0085g")]
    [InlineData("a\n   \n\u00A0\nb", "a\n\n\nb")] // строки из одних пробелов становятся пустыми
    [InlineData("рядок  \nнаступний", "рядок  \nнаступний")] // разрыв строки Markdown
    [InlineData("a\tb\t\n", "a\tb\t\n")] // табуляция в конце строки — пустая колонка
    [InlineData("a\r  \nb", "a\r  \nb")] // без пробелов CR и LF слились бы в CRLF
    public void Standard_RemovesTrailingSpaces_WithoutStructuralPurpose(string source, string expected)
    {
        Assert.Equal(expected, Process(source).Text);
    }

    [Theory]
    [InlineData("    відступ\n\tтабуляція\n\u00A0\u00A0нерозривний відступ")]
    [InlineData("колонка\tколонка\tколонка")]
    [InlineData("a \t b")]
    [InlineData("перший абзац\r\n\r\nдругий абзац\n\nтретій\rчетвертий")]
    public void Standard_KeepsIndentationTabsAndLineBreaks(string source)
    {
        Assert.Equal(source, Process(source).Text);
    }

    [Theory]
    [InlineData("\u200C\u200D\u2060\u200E\u200F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069")]
    [InlineData("мова\u200Cслово, a\u2060b, a\u200Db")]
    [InlineData("текст\uFEFFтекст")] // внутренний U+FEFF
    [InlineData("\uFEFF\uFEFFтекст")] // несколько меток подряд — неоднозначно
    [InlineData("\u2764\uFE0F \u8FBB\U000E0100 \U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F")]
    [InlineData("\U0001F44D\U0001F3FD \U0001F1FA\U0001F1E6 1\uFE0F\u20E3")]
    [InlineData("за\u0301мок, x\u0303\u0303, \u0301")] // комбинируемые знаки без составной формы, в том числе без основы
    [InlineData("\u0001\u0007\u000B\u000C\u007F\u0085\u009C")] // управляющие символы
    [InlineData("\uFB01 \u2460 x\u00B2 \uFF21 \u3000")] // NFKC не применяется
    [InlineData("x² + y² = z², 2 × 3 = 6, −5 ≤ ½, f(x) = 3,14")]
    [InlineData("Україна, їжак, єдність, ґанок, Ґудзик, ПОКИ ЩО")]
    [InlineData("English words, NATO, HTTP/2, e.g. USB-C")]
    [InlineData("mot \u00AB\u00A0guillemets\u00A0\u00BB")]
    [InlineData("\u205F\u1680\u3000")]
    public void Standard_KeepsCharactersOutsideStageRules(string source)
    {
        Assert.Equal(source, Process(source).Text);
    }

    [Fact]
    public void Standard_KeepsUnpairedSurrogates()
    {
        // Непарные суррогаты задаются в коде: xUnit передаёт данные теорий в UTF-8.
        const string Source = "a\uD800b \uDC00  c\u00A0\uD83D";
        var result = Process(Source);

        Assert.Equal("a\uD800b \uDC00 c\u00A0\uD83D", result.Text);
    }

    [Fact]
    public void Standard_ReplacesTypographicSpace_WithoutSeparateNormalization()
    {
        // U+2000 — и типографский пробел, и символ не в NFC: пересекающиеся правки не применяются обе.
        var result = Process("слово\u2000слово");

        Assert.Equal("слово слово", result.Text);
        var edit = Assert.Single(result.Edits);
        Assert.Equal("whitespace.typographic-space", edit.RuleId);
    }

    [Theory]
    [InlineData(ProcessingProfileKind.Safe, "слово\u2000слово", "слово\u2002слово")]
    [InlineData(ProcessingProfileKind.Standard, "15\u2000км", "15\u2002км")]
    public void KeptTypographicSpace_IsNormalizedToNfc(ProcessingProfileKind profile, string source, string expected)
    {
        var result = Process(source, profile);

        Assert.Equal(expected, result.Text);
        Assert.Equal("normalization.not-nfc", Assert.Single(result.Edits).RuleId);
    }

    [Theory]
    [InlineData("\uF900")] // совместимый иероглиф CJK: NFC заменил бы его иероглифом другого начертания
    [InlineData("\u1FEF")] // NFC дал бы обратную кавычку — разметку кода
    public void Normalization_SkipsUnsuitableFragments(string source)
    {
        Assert.Equal(source, Process(source).Text);
    }

    [Theory]
    [InlineData(ProcessingProfileKind.Academic)]
    [InlineData(ProcessingProfileKind.Custom)]
    public void UnsupportedProfiles_Throw(ProcessingProfileKind profile)
    {
        Assert.Throws<NotSupportedException>(() => Processor.Process("текст", profile, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Process_RespectsCancellation()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => Processor.Process("текст", ProcessingProfileKind.Standard, source.Token));
    }

    [Fact]
    public void Process_WithoutChanges_ReturnsSameText()
    {
        const string Source = "Чистий текст без дефектів.";
        var result = Process(Source);

        Assert.Same(Source, result.Text);
        Assert.Same(Source, result.SourceText);
        Assert.False(result.IsChanged);
        Assert.Equal(0, result.RemovedCount);
        Assert.Equal(0, result.ReplacedCount);
    }

    [Fact]
    public void Process_EmptyText()
    {
        var result = Process(string.Empty);

        Assert.Equal(string.Empty, result.Text);
        Assert.Empty(result.Edits);
        Assert.Equal(0, result.GraphemeCount);
        Assert.Equal(0, result.WordCount);
    }

    private static ProcessingResult Process(string text, ProcessingProfileKind profile = ProcessingProfileKind.Standard) =>
        Processor.Process(text, profile, TestContext.Current.CancellationToken);
}
