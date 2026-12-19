using TextCleaner.Core.Models;
using TextCleaner.Core.Tests.TestSupport;

namespace TextCleaner.Core.Tests.Protection;

/// <summary>
/// Проверяет распознавание защищённых фрагментов и отметку замечаний внутри них.
/// </summary>
public sealed class ProtectedSpanTests
{
    [Theory]
    [InlineData("See https://example.com/path?q=1&x=2 now", "https://example.com/path?q=1&x=2")]
    [InlineData("(see https://en.wikipedia.org/wiki/Bracket_(disambiguation)).", "https://en.wikipedia.org/wiki/Bracket_(disambiguation)")]
    [InlineData("Сайт: https://uk.wikipedia.org/wiki/Україна.", "https://uk.wikipedia.org/wiki/Україна")]
    [InlineData("«http://example.org/a»", "http://example.org/a")]
    [InlineData("<https://example.org/>", "https://example.org/")]
    [InlineData("go to www.example.com, then", "www.example.com")]
    [InlineData("ftp://files.example.net/pub/file.txt;", "ftp://files.example.net/pub/file.txt")]
    [InlineData("file:///C:/Users/test/document.txt", "file:///C:/Users/test/document.txt")]
    public void Url_IsRecognizedWithoutTrailingPunctuation(string text, string expected)
    {
        var span = Assert.Single(TestAnalysis.Analyze(text).ProtectedSpans);

        Assert.Equal(ProtectedSpanKind.Url, span.Kind);
        Assert.Equal(expected, text.Substring(span.Span.Start, span.Span.Length));
    }

    [Theory]
    [InlineData("no url here")]
    [InlineData("javascript://alert")]
    [InlineData("xhttp://example.com")]
    [InlineData("http://")]
    [InlineData("awww.example.com")]
    public void NonUrl_IsNotRecognized(string text)
    {
        Assert.DoesNotContain(TestAnalysis.Analyze(text).ProtectedSpans, span => span.Kind == ProtectedSpanKind.Url);
    }

    [Theory]
    [InlineData("Пишіть: user.name+tag@example.co.uk.", "user.name+tag@example.co.uk")]
    [InlineData("mailto:info@example.org", "mailto:info@example.org")]
    [InlineData("адреса іван@приклад.укр", "іван@приклад.укр")]
    public void Email_IsRecognized(string text, string expected)
    {
        var span = Assert.Single(TestAnalysis.Analyze(text).ProtectedSpans);

        Assert.Equal(ProtectedSpanKind.Email, span.Kind);
        Assert.Equal(expected, text.Substring(span.Span.Start, span.Span.Length));
    }

    [Theory]
    [InlineData("user@localhost")]
    [InlineData("a@b.c")]
    [InlineData("@example.com")]
    [InlineData("user@.com")]
    [InlineData("price 5@3.50")]
    public void NonEmail_IsNotRecognized(string text)
    {
        Assert.Empty(TestAnalysis.Analyze(text).ProtectedSpans);
    }

    [Theory]
    [InlineData("doi:10.1000/xyz123.", "10.1000/xyz123")]
    [InlineData("DOI 10.1038/nature12373, 2013", "10.1038/nature12373")]
    [InlineData("(10.1002/(SICI)1097-4636(199706)35:4<513::AID-JBM12>3.0.CO;2-I)", "10.1002/(SICI)1097-4636(199706)35:4")]
    [InlineData("10.12345.6/abc-def_ghi", "10.12345.6/abc-def_ghi")]
    public void Doi_IsRecognized(string text, string expected)
    {
        var span = Assert.Single(TestAnalysis.Analyze(text).ProtectedSpans);

        Assert.Equal(ProtectedSpanKind.Doi, span.Kind);
        Assert.Equal(expected, text.Substring(span.Span.Start, span.Span.Length));
    }

    [Theory]
    [InlineData("version 10.1/2")]
    [InlineData("10.123/abc")]
    [InlineData("210.1000/abc")]
    public void NonDoi_IsNotRecognized(string text)
    {
        Assert.Empty(TestAnalysis.Analyze(text).ProtectedSpans);
    }

    [Theory]
    [InlineData("ISBN 978-3-16-148410-0.", "978-3-16-148410-0")]
    [InlineData("ISBN-13: 9783161484100", "9783161484100")]
    [InlineData("ISBN 0-306-40615-2 (1999)", "0-306-40615-2")]
    [InlineData("isbn: 0-8044-2957-X", "0-8044-2957-X")]
    [InlineData("ISBN 978 966 03 4521 5", "978 966 03 4521 5")]
    [InlineData("ISBN-10 0306406152, 2001", "0306406152")]
    public void Isbn_IsRecognizedOnlyWithLabel(string text, string expected)
    {
        var span = Assert.Single(TestAnalysis.Analyze(text).ProtectedSpans);

        Assert.Equal(ProtectedSpanKind.Isbn, span.Kind);
        Assert.Equal(expected, text.Substring(span.Span.Start, span.Span.Length));
    }

    [Theory]
    [InlineData("978-3-16-148410-0")]
    [InlineData("ISBN 12345")]
    [InlineData("ISBN 03064061521")]
    [InlineData("phone 0-306-40615-2")]
    [InlineData("e\u0301ISBN 0-306-40615-2")] // подпись — продолжение слова: «e» с U+0301 — это «é»
    [InlineData("a\u00ADISBN 0-306-40615-2")]
    public void UnlabeledOrMalformedIsbn_IsNotRecognized(string text)
    {
        Assert.Empty(TestAnalysis.Analyze(text).ProtectedSpans);
    }

    [Theory]
    [InlineData("Run `dotnet build` now", "`dotnet build`")]
    [InlineData("Use ``code with ` inside`` here", "``code with ` inside``")]
    [InlineData("`a` and `b`", "`a`")]
    public void InlineCode_IsRecognized(string text, string expected)
    {
        var span = TestAnalysis.Analyze(text).ProtectedSpans[0];

        Assert.Equal(ProtectedSpanKind.InlineCode, span.Kind);
        Assert.Equal(expected, text.Substring(span.Span.Start, span.Span.Length));
    }

    [Theory]
    [InlineData("unmatched ` backtick")]
    [InlineData("``` not closed ``")]
    [InlineData("first `part\n\nsecond` part")]
    public void UnmatchedBackticks_AreNotCode(string text)
    {
        Assert.DoesNotContain(TestAnalysis.Analyze(text).ProtectedSpans, span => span.Kind == ProtectedSpanKind.InlineCode);
    }

    [Fact]
    public void FencedCodeBlocks_AreRecognized()
    {
        const string Text = "Text\n```csharp\nvar x = 1;\n```\nMore\n~~~~\ncode\n~~~~\nEnd";

        var spans = TestAnalysis.Analyze(Text).ProtectedSpans;

        Assert.Equal(2, spans.Count);
        Assert.All(spans, span => Assert.Equal(ProtectedSpanKind.CodeBlock, span.Kind));
        Assert.Equal("```csharp\nvar x = 1;\n```", Text.Substring(spans[0].Span.Start, spans[0].Span.Length));
        Assert.Equal("~~~~\ncode\n~~~~", Text.Substring(spans[1].Span.Start, spans[1].Span.Length));
    }

    [Fact]
    public void CodeBlock_CanStartAfterByteOrderMark()
    {
        const string Text = "\uFEFF```\ncode\n```";

        var span = Assert.Single(TestAnalysis.Analyze(Text).ProtectedSpans);

        Assert.Equal(ProtectedSpanKind.CodeBlock, span.Kind);
        Assert.Equal(TextSpan.FromBounds(1, Text.Length), span.Span);
    }

    [Fact]
    public void UnclosedCodeBlock_ExtendsToEnd()
    {
        const string Text = "Intro\n```\ncode\nstill code";

        var span = Assert.Single(TestAnalysis.Analyze(Text).ProtectedSpans);

        Assert.Equal(ProtectedSpanKind.CodeBlock, span.Kind);
        Assert.Equal(TextSpan.FromBounds(6, Text.Length), span.Span);
    }

    [Fact]
    public void HigherPrioritySpanWins()
    {
        const string Text = "`https://example.com` and https://user@example.com/x and\n```\nmail a@example.com\n```";

        var spans = TestAnalysis.Analyze(Text).ProtectedSpans;

        Assert.Equal([ProtectedSpanKind.InlineCode, ProtectedSpanKind.Url, ProtectedSpanKind.CodeBlock], spans.Select(span => span.Kind));
        Assert.True(spans.Zip(spans.Skip(1)).All(pair => pair.First.Span.End <= pair.Second.Span.Start));
    }

    [Fact]
    public void IssuesInsideProtectedSpans_AreReportedAndMarked()
    {
        const string Text = "Link https://exa\u200Bmple.com and plain\u200Btext";

        var result = TestAnalysis.Analyze(Text);

        var issues = result.IssuesOf("invisible.zero-width-space");
        Assert.Equal(2, issues.Length);
        Assert.True(issues[0].IsInProtectedSpan);
        Assert.Equal(ProtectedSpanKind.Url, issues[0].ProtectedSpan!.Kind);
        Assert.False(issues[1].IsInProtectedSpan);
        Assert.Null(issues[1].ProtectedSpan);
    }

    [Fact]
    public void ProtectedSpans_AreOrderedAndDoNotOverlap()
    {
        const string Text = "A https://a.example/x, b@example.org, doi:10.1000/1, ISBN 0-306-40615-2, `c`.\n```\nd\n```";

        var spans = TestAnalysis.Analyze(Text).ProtectedSpans;

        Assert.Equal(6, spans.Count);
        Assert.True(spans.Zip(spans.Skip(1)).All(pair => pair.First.Span.End <= pair.Second.Span.Start));
    }
}
