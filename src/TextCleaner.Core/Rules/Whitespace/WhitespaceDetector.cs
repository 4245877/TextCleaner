using System.Buffers;
using System.Globalization;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.Whitespace;

/// <summary>
/// Сообщает о нестандартных пробелах (категория Zs, кроме U+0020), повторяющихся пробелах, пробелах в конце строки
/// и смешанных последовательностях пробельных символов.
/// </summary>
/// <remarks>
/// Последовательностью пробелов считается непрерывный ряд символов U+0020, табуляций и пробелов категории Zs.
/// О каждой последовательности создаётся не больше одного замечания. Отступы в начале строки из пробелов
/// и табуляций — структурное форматирование и замечаниями не считаются; одиночный неразрывный пробел —
/// обычная типографика (уровень «Информация»).
/// </remarks>
internal sealed class WhitespaceDetector : IIssueDetector
{
    /// <summary>Неразрывный пробел U+00A0.</summary>
    public static readonly AnalysisRule NoBreakSpace =
        new("whitespace.no-break-space", IssueCategory.Whitespace, "Неразрывный пробел (NBSP)");

    /// <summary>Узкий неразрывный пробел U+202F.</summary>
    public static readonly AnalysisRule NarrowNoBreakSpace =
        new("whitespace.narrow-no-break-space", IssueCategory.Whitespace, "Узкий неразрывный пробел (NNBSP)");

    /// <summary>Типографские пробелы U+2000–U+200A, U+205F.</summary>
    public static readonly AnalysisRule TypographicSpace =
        new("whitespace.typographic-space", IssueCategory.Whitespace, "Типографский пробел");

    /// <summary>Идеографический пробел U+3000.</summary>
    public static readonly AnalysisRule IdeographicSpace =
        new("whitespace.ideographic-space", IssueCategory.Whitespace, "Идеографический пробел");

    /// <summary>Пробел огамического письма U+1680.</summary>
    public static readonly AnalysisRule OtherSpace =
        new("whitespace.other-space", IssueCategory.Whitespace, "Пробел огамического письма");

    /// <summary>Несколько обычных пробелов подряд.</summary>
    public static readonly AnalysisRule RepeatedSpaces =
        new("whitespace.repeated-spaces", IssueCategory.Whitespace, "Повторяющиеся пробелы");

    /// <summary>Разные пробельные символы подряд.</summary>
    public static readonly AnalysisRule MixedSequence =
        new("whitespace.mixed-sequence", IssueCategory.Whitespace, "Смешанные пробельные символы");

    /// <summary>Пробельные символы в конце строки.</summary>
    public static readonly AnalysisRule Trailing =
        new("whitespace.trailing", IssueCategory.Whitespace, "Пробелы в конце строки");

    private const int CancellationCheckInterval = 1 << 12;

    /// <summary>Пробельные символы последовательностей: U+0020, табуляция и все символы категории Zs (все они в BMP).</summary>
    private static readonly SearchValues<char> SpaceCharacters = SearchValues.Create(
        " \t\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u202F\u205F\u3000");

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } =
        [NoBreakSpace, NarrowNoBreakSpace, TypographicSpace, IdeographicSpace, OtherSpace, RepeatedSpaces, MixedSequence, Trailing];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        var text = context.Text;
        var untilCancellationCheck = CancellationCheckInterval;
        for (var position = 0; position < text.Length;)
        {
            var found = text.AsSpan(position).IndexOfAny(SpaceCharacters);
            if (found < 0)
            {
                break;
            }

            var start = position + found;
            var end = start + 1;
            while (end < text.Length && SpaceCharacters.Contains(text[end]))
            {
                end++;
            }

            position = end;

            // Одиночный пробел между словами — самый частый случай, он не требует проверки.
            if (end - start == 1 && text[start] == ' ' && !IsLineStart(text, start) && !IsLineEnd(text, end))
            {
                continue;
            }

            if (--untilCancellationCheck == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            AnalyzeSequence(context, issues, TextSpan.FromBounds(start, end));
        }
    }

    private static void AnalyzeSequence(AnalysisContext context, IssueCollector issues, TextSpan span)
    {
        var text = context.Text;
        var first = text[span.Start];
        var isUniform = text.AsSpan(span.Start, span.Length).IndexOfAnyExcept(first) < 0;
        var atLineStart = IsLineStart(text, span.Start);

        if (IsLineEnd(text, span.End))
        {
            AddSequence(context, issues, Trailing, IssueSeverity.Information, span, isUniform,
                "Пробельные символы в конце строки.");
            return;
        }

        if (!isUniform)
        {
            if (atLineStart && text.AsSpan(span.Start, span.Length).IndexOfAnyExcept(' ', '\t') < 0)
            {
                return;
            }

            var inCode = context.IsInCode(span);
            AddSequence(context, issues, MixedSequence, inCode ? IssueSeverity.Information : IssueSeverity.Warning, span, isUniform,
                inCode
                    ? "Разные пробельные символы подряд в коде."
                    : "Разные пробельные символы подряд (например, обычный и неразрывный пробел или пробел и табуляция): "
                        + "обычно остаются после копирования и правки текста.");
            return;
        }

        switch (first)
        {
            case ' ':
                if (!atLineStart && span.Length > 1)
                {
                    var inCode = context.IsInCode(span);
                    issues.AddCodePoint(RepeatedSpaces, inCode ? IssueSeverity.Information : IssueSeverity.Warning, span, ' ',
                        span.Length,
                        inCode
                            ? string.Create(CultureInfo.InvariantCulture, $"Несколько пробелов подряд ({span.Length}) в коде.")
                            : string.Create(CultureInfo.InvariantCulture, $"Несколько обычных пробелов подряд ({span.Length})."));
                }

                break;
            case '\t':
                // Табуляции между словами — структурное форматирование (например, колонки таблицы).
                break;
            default:
                AnalyzeSpecialSpace(context, issues, span, first);
                break;
        }
    }

    private static void AnalyzeSpecialSpace(AnalysisContext context, IssueCollector issues, TextSpan span, char space)
    {
        var single = span.Length == 1;
        switch (space)
        {
            case '\u00A0':
                if (single)
                {
                    issues.AddCodePoint(NoBreakSpace, IssueSeverity.Information, span, space, 1,
                        "Неразрывный пробел (NBSP): запрещает перенос строки в этом месте; обычен в типографике, "
                        + "например между числом и единицей измерения или перед тире.");
                }
                else
                {
                    issues.AddCodePoint(NoBreakSpace, IssueSeverity.Warning, span, space, span.Length,
                        "Несколько неразрывных пробелов подряд: обычно используются для выравнивания текста.");
                }

                break;
            case '\u202F':
                if (single)
                {
                    issues.AddCodePoint(NarrowNoBreakSpace, IssueSeverity.Information, span, space, 1,
                        "Узкий неразрывный пробел (NNBSP): используется в типографике, например между разрядами чисел "
                        + "или перед знаками препинания во французском тексте.");
                }
                else
                {
                    issues.AddCodePoint(NarrowNoBreakSpace, IssueSeverity.Warning, span, space, span.Length,
                        "Несколько узких неразрывных пробелов подряд: обычно используются для выравнивания текста.");
                }

                break;
            case '\u3000':
                if (single && IsCjkContext(context, span))
                {
                    issues.AddCodePoint(IdeographicSpace, IssueSeverity.Information, span, space, 1,
                        "Идеографический пробел: пробел шириной в иероглиф, обычный в китайском, японском и корейском тексте.");
                }
                else
                {
                    issues.AddCodePoint(IdeographicSpace, IssueSeverity.Warning, span, space, span.Length,
                        "Идеографический пробел вне китайского, японского или корейского текста или несколько подряд: "
                        + "шире обычного пробела и не считается им при поиске.");
                }

                break;
            case '\u1680':
                if (single && IsScriptContext(context, span, "Ogham"))
                {
                    issues.AddCodePoint(OtherSpace, IssueSeverity.Information, span, space, 1,
                        "Пробел огамического письма в огамическом тексте.");
                }
                else
                {
                    issues.AddCodePoint(OtherSpace, IssueSeverity.Warning, span, space, span.Length,
                        "Пробел огамического письма вне огамического текста: во многих шрифтах отображается чертой.");
                }

                break;
            default:
                if (single)
                {
                    issues.AddCodePoint(TypographicSpace, IssueSeverity.Information, span, space, 1,
                        "Пробел особой ширины: используется в типографике, но поиск и сравнение текста "
                        + "не считают его обычным пробелом.");
                }
                else
                {
                    issues.AddCodePoint(TypographicSpace, IssueSeverity.Warning, span, space, span.Length,
                        "Несколько пробелов особой ширины подряд: обычно используются для выравнивания текста.");
                }

                break;
        }
    }

    private static void AddSequence(
        AnalysisContext context,
        IssueCollector issues,
        AnalysisRule rule,
        IssueSeverity severity,
        TextSpan span,
        bool isUniform,
        string description)
    {
        if (isUniform)
        {
            issues.AddCodePoint(rule, severity, span, context.Text[span.Start], span.Length, description);
        }
        else
        {
            issues.AddFragment(rule, severity, span, context.GetCodePoints(span), description);
        }
    }

    private static bool IsCjkContext(AnalysisContext context, TextSpan span)
    {
        var data = context.Data;
        foreach (var codePoint in (ReadOnlySpan<int>)[context.CodePointBefore(span.Start), context.CodePointAt(span.End)])
        {
            if (codePoint is (>= 0x3000 and <= 0x303F) or (>= 0xFF00 and <= 0xFFEF))
            {
                return true;
            }

            if (codePoint >= 0 && data.GetScriptName(codePoint) is "Han" or "Hiragana" or "Katakana" or "Hangul" or "Bopomofo")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsScriptContext(AnalysisContext context, TextSpan span, string script)
    {
        var data = context.Data;
        var before = context.CodePointBefore(span.Start);
        var after = context.CodePointAt(span.End);
        return (before >= 0 && string.Equals(data.GetScriptName(before), script, StringComparison.Ordinal))
            || (after >= 0 && string.Equals(data.GetScriptName(after), script, StringComparison.Ordinal));
    }

    private static bool IsLineStart(string text, int offset) => offset == 0 || IsLineBreak(text[offset - 1]);

    private static bool IsLineEnd(string text, int offset) => offset == text.Length || IsLineBreak(text[offset]);

    private static bool IsLineBreak(char character) => character is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029';
}
