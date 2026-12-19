using TextCleaner.Core.Models;
using TextCleaner.Core.Rules.Homoglyphs;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Rules;

/// <summary>
/// Проверяет диагностику смешанных алфавитов. Латинские буквы внутри кириллических слов и кириллические внутри
/// латинских записаны кодами: «\u0063истема» начинается с латинской «c».
/// </summary>
public sealed class HomoglyphRulesTests
{
    private const string LatinInCyrillic = "homoglyph.latin-in-cyrillic";
    private const string AmbiguousWord = "homoglyph.ambiguous-word";
    private const string CyrillicInLatin = "homoglyph.cyrillic-in-latin";

    [Fact]
    public void LatinLetterInCyrillicWord_IsReportedWithReplacement()
    {
        var issue = TestAnalysis.Analyze("Нова\n \u0063истема").SingleOf(LatinInCyrillic);

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(IssueCategory.MixedScripts, issue.Category);
        Assert.Equal(new TextSpan(6, 1), issue.Span);
        Assert.Equal(new TextPosition(2, 2), issue.Position);
        Assert.Equal("U+0063", issue.CodePointNotation);
        Assert.Equal("LATIN SMALL LETTER C", issue.CharacterName);
        Assert.Equal("Замена: U+0441 (с)", issue.Details);
    }

    [Fact]
    public void EveryLatinLetter_IsReportedSeparately()
    {
        var issues = TestAnalysis.Analyze("\u0043и\u0063т\u0065м\u0061").IssuesOf(LatinInCyrillic);

        Assert.Equal([0, 2, 4, 6], issues.Select(issue => issue.Span.Start));
    }

    [Theory]
    [InlineData("привi\u0074")] // буква t не похожа ни на одну кириллическую
    [InlineData("НАТ\u004F")] // сокращение из похожих букв
    [InlineData("Х\u0049Х")]
    [InlineData("\u0049\u0050шник")] // иностранное сокращение с кириллическим окончанием
    [InlineData("\u0061\u0070\u0070ка")]
    [InlineData("\u0050ном")] // величина с индексом
    [InlineData("\u0050вх")]
    [InlineData("\u0054макс")]
    [InlineData("\u0043ума = 5")]
    [InlineData("к\u0042т")] // необычный регистр
    [InlineData("\u0069Фон")]
    [InlineData("5\u0063м")] // часть идентификатора, формулы или имени файла
    [InlineData("\u0063истема_1")]
    [InlineData("#\u0063истема")]
    [InlineData("\u0063истема.txt")]
    [InlineData("истор\u0069я съезда")] // «i» в русском тексте
    [InlineData("прив\u0069т naïve")] // признаков украинского текста нет
    [InlineData("Н\u0061 столі")] // «Нa» — и предлог, и обозначение натрия
    public void AmbiguousWord_IsReportedAsWarningWithReason(string text)
    {
        var issue = TestAnalysis.Analyze(text).SingleOf(AmbiguousWord);

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.StartsWith("Причина: ", issue.Details, StringComparison.Ordinal);
        Assert.Empty(TestAnalysis.Analyze(text).IssuesOf(LatinInCyrillic));
    }

    [Fact]
    public void ForeignNameWithCyrillicEnding_IsInformation()
    {
        var issue = Assert.Single(TestAnalysis.Analyze("Відправити SMSкою").Issues);

        Assert.Equal(AmbiguousWord, issue.RuleId);
        Assert.Equal(IssueSeverity.Information, issue.Severity);
        Assert.Equal(new TextSpan(11, 6), issue.Span);
    }

    [Theory]
    [InlineData("W\u043Erd", 1)]
    [InlineData("Mi\u0441rosoft", 2)]
    [InlineData("https://ex\u0430mple.com", 10)] // и внутри ссылки: подмена букв в адресе важна
    public void CyrillicLetterInLatinWord_IsOnlyReported(string text, int offset)
    {
        var issue = Assert.Single(TestAnalysis.Analyze(text).Issues);

        Assert.Equal(CyrillicInLatin, issue.RuleId);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(new TextSpan(offset, 1), issue.Span);
    }

    [Theory]
    [InlineData("IT-індустрія, HR-менеджмент, Microsoft Word, COVID-19, C#-розробник, example.com, user@example.com, 15 km")]
    [InlineData("Ukraine's Word'ом, Excel'і, O'Кіф, e-mail, Wi-Fi-роутер, SIM-картка, x-координата, T-подібний, «C++ для всіх»")]
    [InlineData("E = mc², де m — маса; p = F/S; H2O, NaCl, СО2, pH 7, 5 мА·год, α-частинка, μм, XXI століття, A(II) Rh+")]
    [InlineData("Людовік XIV, I категорія, вітамін C, точка A, вісь x, функція y, план a, i) перший пункт, i-й елемент є")]
    [InlineData("усі оси росу соку рух ухо сухо — Старый «съезд»: их, ухо, оса, сок, хор, объём")] // слова только из похожих букв
    public void OrdinaryTextInDifferentAlphabets_HasNoMixedScriptIssues(string text)
    {
        var issues = TestAnalysis.Analyze(text).Issues.Where(issue => issue.Category == IssueCategory.MixedScripts).ToArray();

        Assert.True(issues.Length == 0, issues.Describe());
    }

    [Theory]
    [InlineData("для \u0069 від 1 до n є")] // переменная формулы
    [InlineData("для \u0069 від 1 до 10 є")]
    [InlineData("точки A \u0069 B є")]
    [InlineData("Word \u0069 Excel є")]
    [InlineData("роки: 2020 \u0069 2021 є")]
    [InlineData("його індекс \u0069")] // последняя буква строки
    public void SeparateLatinI_IsReportedAsAmbiguous(string text)
    {
        var issue = Assert.Single(TestAnalysis.Analyze(text).Issues);

        Assert.Equal(AmbiguousWord, issue.RuleId);
        Assert.Equal("U+0069", issue.CodePointNotation);
    }

    [Fact]
    public void LatinWordOfLookalikes_IsReported_OnlyNextToConfirmedSubstitutions()
    {
        Assert.Empty(TestAnalysis.Analyze("copy їжака").Issues);

        var issue = TestAnalysis.Analyze("\u0079\u0063\u0069 к\u0079пили пі\u0063ок в\u0069д їжака").SingleOf(AmbiguousWord);

        Assert.Equal(new TextSpan(0, 3), issue.Span);
    }

    [Theory]
    [InlineData("a", "\u0430")]
    [InlineData("\u00EF", "\u0457")]
    [InlineData("i\u0308", "\u0457")]
    [InlineData("\u00EB", "\u0451")]
    [InlineData("o\u0301", "\u043E\u0301")] // ударение сохраняется
    [InlineData("\u212A", "\u041A")] // знак кельвина канонически равен букве K
    [InlineData("w", null)]
    [InlineData("c\u0301", null)]
    [InlineData("\u00E5", null)]
    [InlineData("Y", null)]
    public void ToCyrillic_ReturnsOnlyUnambiguousLetters(string latin, string? expected)
    {
        Assert.Equal(expected, HomoglyphTable.ToCyrillic(latin));
    }
}
