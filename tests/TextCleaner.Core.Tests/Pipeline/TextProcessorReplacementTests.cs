using TextCleaner.Core.Models;
using TextCleaner.Core.Pipeline;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Core.Tests.Pipeline;

/// <summary>
/// Замены символов в стандартном профиле: латинские буквы в кириллических словах и презентационные формы тире.
/// Латинские буквы на месте кириллических записаны кодами: «\u0063истема» начинается с латинской «c».
/// </summary>
public sealed class TextProcessorReplacementTests
{
    private const string LatinLetters = "aceiopxyABCEHIKMOPTX";

    private const string CyrillicLetters =
        "\u0430\u0441\u0435\u0456\u043E\u0440\u0445\u0443\u0410\u0412\u0421\u0415\u041D\u0406\u041A\u041C\u041E\u0420\u0422\u0425";

    private static readonly TextProcessor Processor = new();

    [Theory]
    [InlineData("\u0063истема", "система")]
    [InlineData("перс\u006Fнал", "персонал")]
    [InlineData("\u0070озвиток", "розвиток")]
    [InlineData("\u0041наліз", "Аналіз")]
    [InlineData("\u0069сторія", "історія")]
    [InlineData("п\u0070аця", "праця")]
    [InlineData("\u006Fсвіта", "освіта")]
    [InlineData("\u004Bиїв, \u0054ак, \u0041ле, \u0043ША, З\u004D\u0406, ПД\u0042", "Київ, Так, Але, США, ЗМІ, ПДВ")]
    [InlineData("15 \u0063м, \u004DПа, серб'\u0069, \u006Fб'єкт, \u0049\u0422-\u0063истема", "15 см, МПа, серб'і, об'єкт, \u0049\u0422-система")]
    public void Standard_ReplacesLatinLettersInCyrillicWords(string source, string expected)
    {
        AssertProcessed(expected, source);
    }

    [Fact]
    public void Standard_ReplacesEveryLetterOfTable()
    {
        Assert.All(LatinLetters.Zip(CyrillicLetters), pair =>
        {
            var (start, end) = char.IsUpper(pair.First) ? (string.Empty, "їжак") : ("їж", "к");
            AssertProcessed(start + pair.Second + end, start + pair.First + end);
        });
    }

    [Theory]
    [InlineData("Система обробки тексту працює у найкращому вигляді, а користувачі отримують чистий і зручний документ.")]
    [InlineData("Система обрабатывает текст, а пользователь получает чистый документ о погоде.")]
    public void Standard_RestoresTextWithAllLookalikesReplaced(string text)
    {
        var source = string.Concat(text.Select(character =>
            CyrillicLetters.IndexOf(character, StringComparison.Ordinal) is >= 0 and var index ? LatinLetters[index] : character));

        Assert.NotEqual(text, source);
        AssertProcessed(text, source);
    }

    [Theory]
    [InlineData("Він \u0069 вона", "Він і вона")]
    [InlineData("\u0069 він, \u0069 «я», (\u0069 вони)", "і він, і «я», (і вони)")]
    [InlineData("Ц\u0069на \u0069 як\u0069сть", "Ціна і якість")] // ни одной украинской буквы, но «i» в двух разных словах
    [InlineData("Н\u0061 початку каш\u0061", "На початку каша")] // «Нa» подтверждается словом «кашa»
    [InlineData("\u0079 школі є в\u0079лиця", "у школі є вулиця")]
    [InlineData("Укра\u00EFна \u0069 прив\u0069т", "Україна і привіт")] // «ї» есть только в украинском алфавите
    public void Standard_UsesNearbyContext(string source, string expected)
    {
        AssertProcessed(expected, source);
    }

    [Theory]
    [InlineData("IT-індустрія, HR-менеджмент, Microsoft Word, COVID-19, C#-розробник, example.com, user@example.com, 15 km")]
    [InlineData("Word'ом, SMSка, YouTubeр, e-mail, Wi-Fi-роутер, x-координата, «C++ для всіх», W\u043Erd")]
    [InlineData("НАТ\u004F, Х\u0049Х, \u0049\u0050шник, \u0061\u0070\u0070ка, к\u0042т, \u0069Фон, вітамін\u0043")] // сокращения и термины
    [InlineData("\u0050ном = 5, \u0054макс, \u0050вх; E = mc²; p = F/S; для \u0069 від 1 до n, \u0069) є, \u0069-й")] // формулы
    [InlineData("\u0063истема_1, $\u0063ума, #\u0063истема, \u0063истема.txt, C:\\\u0063истема, 5\u0063м, <\u0063истема>")] // идентификаторы
    [InlineData("y школі, a також, c другом; copy, pace, yci")] // латинские слова без подтверждения подмены
    [InlineData("истор\u0069я съезда, прив\u0069т, naïve")] // «i» без признаков украинского текста
    [InlineData("Українська: усі, їхні, ґанок, єдність. Русский: съезд, ёлка, ух, сухо. English: the box, a copy, I am.")]
    public void Standard_KeepsTermsFormulasIdentifiersAndAmbiguousWords(string source)
    {
        AssertProcessed(source, source);
    }

    [Theory]
    [InlineData("https://example.com/\u0063истема \u0063истема", "https://example.com/\u0063истема система")]
    [InlineData("\u0063истема@example.com, \u0063истема", "\u0063истема@example.com, система")]
    [InlineData("doi:10.1000/\u0063истема \u0063истема", "doi:10.1000/\u0063истема система")]
    [InlineData("`\u0063истема \uFF0D` \u0063истема", "`\u0063истема \uFF0D` система")]
    [InlineData("```\n\u0063истема\n```\n\u0063истема", "```\n\u0063истема\n```\nсистема")]
    [InlineData("`\u0063аша` Н\u0061\u0063", "`\u0063аша` Н\u0061\u0063")] // слово в коде не подтверждает подмену вне кода
    [InlineData("user@example.com\uFE63x", "user@example.com\uFE63x")] // с дефисом домен «com-x» — уже не адрес
    [InlineData("user@example.com.\uFE63x", "user@example.com.\uFE63x")]
    [InlineData("\uFE63www.example.com", "\uFE63www.example.com")] // после дефиса «www.» не распознаётся как адрес
    [InlineData("https://example.com/a\uFF0Db \uFF0D b", "https://example.com/a\uFF0Db - b")]
    public void ProtectedFragments_AreNotChanged(string source, string expected)
    {
        AssertProcessed(expected, source);
    }

    [Theory]
    [InlineData("Технології \uFE58 основа розвитку", "Технології \u2014 основа розвитку")]
    [InlineData("північно\uFE63східний, 2020\uFF0D2026, \uFF0D\uFF0D", "північно-східний, 2020-2026, --")]
    [InlineData("2020\u20132026, \u221215 °C, північно-східний, Технології \u2014 основа", "2020\u20132026, \u221215 °C, північно-східний, Технології \u2014 основа")]
    [InlineData("північно\u2010східний, 5\u2011й, п'ять, п\u2019ять, п\u02BCять", "північно\u2010східний, 5\u2011й, п'ять, п\u2019ять, п\u02BCять")]
    [InlineData("\u4E2D\uFF0D\u6587, \uFF11\uFF0D\uFF12", "\u4E2D\uFF0D\u6587, \uFF11\uFF0D\uFF12")]
    public void Standard_ReplacesOnlyPresentationDashes(string source, string expected)
    {
        AssertProcessed(expected, source);
    }

    [Theory]
    [InlineData("\uFEFF\u0063и\u00AD\u0063тема\u00A0\u0063лів  \uFE58 ї", "система слів \u2014 ї")] // метка, перенос, пробелы, буквы, тире
    [InlineData("сис\u200Bт\u0065ма", "сис\u200Bтема")] // U+200B между буквами остаётся и слово не разделяет
    [InlineData("\uFE63а\u00A0в", "-а в")] // после замены «а» — не отдельное слово, и неразрывный пробел не значим
    [InlineData("ї\u0065\u0301\u2ADC", "ї\u0435\u0301\u2ADD\u0338")] // остаток фрагмента NFC после исправленной буквы
    [InlineData("слово, \uFE63\u0301\u0323", "слово, -\u0323\u0301")]
    public void Replacements_WorkTogetherWithCleaning(string source, string expected)
    {
        AssertProcessed(expected, source);
    }

    [Fact]
    public void Edits_HaveExactPositions()
    {
        const string Source = "Н\u006Fва  \u0063и\u0063тема \uFE58 Укра\u0069\u0308на";
        var result = AssertProcessed("Нова система \u2014 Україна", Source);

        TextEdit[] expected =
        [
            new("homoglyph.latin-in-cyrillic", new TextSpan(1, 1), "о", new TextSpan(1, 1)),
            new("whitespace.repeated-spaces", new TextSpan(5, 1), string.Empty, new TextSpan(5, 0)),
            new("homoglyph.latin-in-cyrillic", new TextSpan(6, 1), "с", new TextSpan(5, 1)),
            new("homoglyph.latin-in-cyrillic", new TextSpan(8, 1), "с", new TextSpan(7, 1)),
            new("typography.presentation-dash", new TextSpan(14, 1), "\u2014", new TextSpan(13, 1)),
            new("homoglyph.latin-in-cyrillic", new TextSpan(20, 2), "ї", new TextSpan(19, 1)), // одна правка вместе с NFC
        ];
        Assert.Equal(expected, result.Edits);
        Assert.Equal(1, result.RemovedCount);
        Assert.Equal(6, result.ReplacedCount);
        Assert.Equal(19, result.MapToResult(21));
        Assert.Equal(22, result.MapToSource(20));
    }

    [Fact]
    public void Safe_OnlyReportsLettersAndDashes()
    {
        const string Source = "\u0063истема \uFE58 прив\u0069т";
        var result = Processor.Process(Source, ProcessingProfileKind.Safe, TestContext.Current.CancellationToken);

        Assert.Same(Source, result.Text);
        string[] expected = ["homoglyph.latin-in-cyrillic", "typography.presentation-dash", "homoglyph.ambiguous-word"];
        Assert.Equal(expected, result.Analysis.Issues.Select(issue => issue.RuleId));
    }

    /// <summary>Проверяет результат стандартного профиля и то, что повторная обработка ничего не меняет.</summary>
    private static ProcessingResult AssertProcessed(string expected, string source)
    {
        var result = Processor.Process(source, ProcessingProfileKind.Standard, TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Text);
        Assert.False(Processor.Process(result.Text, ProcessingProfileKind.Standard, TestContext.Current.CancellationToken).IsChanged);
        return result;
    }
}
