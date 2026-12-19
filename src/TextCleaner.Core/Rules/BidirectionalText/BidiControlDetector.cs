using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.BidirectionalText;

/// <summary>
/// Сообщает о символах управления направлением текста (Bidi_Control, UAX #9): метках LRM, RLM, ALM,
/// встраиваниях LRE, RLE, PDF, переопределениях LRO, RLO и изоляциях LRI, RLI, FSI, PDI.
/// </summary>
/// <remarks>
/// Парность открывающих и закрывающих символов проверяется в пределах строки (CR, LF, CRLF), как алгоритм UAX #9
/// проверяет её в пределах абзаца. Символ в строке с буквами письма справа налево (Bidi_Class R или AL) считается
/// уместным (уровень «Информация»), без них — подозрительным. Переопределения направления всегда подозрительны:
/// они меняют видимый порядок символов.
/// </remarks>
internal sealed class BidiControlDetector : IIssueDetector
{
    /// <summary>Метки направления LRM, RLM, ALM.</summary>
    public static readonly AnalysisRule Mark = new("bidi.mark", IssueCategory.BidirectionalText, "Метка направления текста");

    /// <summary>Встраивания LRE, RLE и закрывающий PDF.</summary>
    public static readonly AnalysisRule Embedding = new("bidi.embedding", IssueCategory.BidirectionalText, "Встраивание направления текста");

    /// <summary>Переопределения LRO, RLO.</summary>
    public static readonly AnalysisRule Override = new("bidi.override", IssueCategory.BidirectionalText, "Переопределение направления текста");

    /// <summary>Изоляции LRI, RLI, FSI и закрывающий PDI.</summary>
    public static readonly AnalysisRule Isolate = new("bidi.isolate", IssueCategory.BidirectionalText, "Изоляция направления текста");

    private const int PopDirectionalFormatting = 0x202C;
    private const int PopDirectionalIsolate = 0x2069;

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [Mark, Embedding, Override, Isolate];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        var controls = context.Characters.Characters.Where(character => character.Class == CharacterClass.BidiControl).ToList();
        if (controls.Count == 0)
        {
            return;
        }

        var balance = FindUnbalanced(context, controls);
        var rtlByLine = new Dictionary<int, bool>();

        for (var index = 0; index < controls.Count; index++)
        {
            var control = controls[index];
            var line = context.Lines.GetLineIndex(control.Offset);
            if (!rtlByLine.TryGetValue(line, out var lineHasRtl))
            {
                lineHasRtl = HasRightToLeftText(context, context.Lines.GetLineContent(line));
                rtlByLine.Add(line, lineHasRtl);
            }

            var label = CodePointFormatter.GetLabel(control.CodePoint, context.Data);
            var span = new TextSpan(control.Offset, control.Length);
            switch (GetKind(control.CodePoint))
            {
                case ControlKind.Mark:
                    // Одинаковые метки подряд объединяются в одно замечание.
                    var count = 1;
                    while (index + count < controls.Count
                        && controls[index + count].Offset == controls[index + count - 1].Offset + 1
                        && controls[index + count].CodePoint == control.CodePoint)
                    {
                        count++;
                    }

                    var runSpan = new TextSpan(control.Offset, count);
                    index += count - 1;
                    if (lineHasRtl)
                    {
                        issues.AddCodePoint(Mark, IssueSeverity.Information, runSpan, control.CodePoint, count,
                            $"Невидимая метка направления текста ({label}): уточняет порядок отображения рядом с текстом, "
                            + "написанным справа налево.");
                    }
                    else
                    {
                        issues.AddCodePoint(Mark, IssueSeverity.Warning, runSpan, control.CodePoint, count,
                            $"Невидимая метка направления текста ({label}) в строке без текста, написанного справа налево: "
                            + "метка, вероятно, лишняя и мешает поиску и сравнению текста.");
                    }

                    break;
                case ControlKind.Override:
                    issues.AddCodePoint(Override, IssueSeverity.Warning, span, control.CodePoint, 1,
                        $"Переопределение направления текста ({label}): символы отображаются не в том порядке, в котором "
                        + "записаны. Так можно замаскировать текст, например расширение имени файла или фрагмент кода."
                        + (balance.Contains(control.Offset) ? " Символ не закрыт до конца строки." : string.Empty));
                    break;
                case ControlKind.Embedding:
                    AddPaired(issues, Embedding, span, control.CodePoint, label, lineHasRtl, balance.Contains(control.Offset),
                        control.CodePoint == PopDirectionalFormatting
                            ? "Конец встраивания или переопределения направления текста"
                            : "Встраивание направления текста",
                        control.CodePoint == PopDirectionalFormatting
                            ? "Символ PDF без открывающего символа встраивания или переопределения направления в той же строке."
                            : $"Встраивание направления текста ({label}) не закрыто символом PDF до конца строки: "
                                + "направление остального текста строки может отображаться неверно.");
                    break;
                case ControlKind.Isolate:
                    AddPaired(issues, Isolate, span, control.CodePoint, label, lineHasRtl, balance.Contains(control.Offset),
                        control.CodePoint == PopDirectionalIsolate ? "Конец изоляции направления текста" : "Изоляция направления текста",
                        control.CodePoint == PopDirectionalIsolate
                            ? "Символ PDI без открывающего символа изоляции направления в той же строке."
                            : $"Изоляция направления текста ({label}) не закрыта символом PDI до конца строки: "
                                + "направление остального текста строки может отображаться неверно.");
                    break;
            }
        }
    }

    private static void AddPaired(
        IssueCollector issues,
        AnalysisRule rule,
        TextSpan span,
        int codePoint,
        string label,
        bool lineHasRtl,
        bool isUnbalanced,
        string title,
        string unbalancedDescription)
    {
        if (isUnbalanced)
        {
            issues.AddCodePoint(rule, IssueSeverity.Warning, span, codePoint, 1, unbalancedDescription);
        }
        else if (lineHasRtl)
        {
            issues.AddCodePoint(rule, IssueSeverity.Information, span, codePoint, 1,
                $"{title} ({label}): задаёт направление фрагмента рядом с текстом, написанным справа налево.");
        }
        else
        {
            issues.AddCodePoint(rule, IssueSeverity.Warning, span, codePoint, 1,
                $"{title} ({label}) в строке без текста, написанного справа налево: символ, вероятно, лишний "
                + "и мешает поиску и сравнению текста.");
        }
    }

    /// <summary>
    /// Находит открывающие символы без закрывающих и закрывающие без открывающих (по правилам парности UAX #9):
    /// PDF закрывает последнее встраивание или переопределение, если после него нет незакрытой изоляции;
    /// PDI закрывает последнюю изоляцию и все незакрытые встраивания внутри неё.
    /// </summary>
    private static HashSet<int> FindUnbalanced(AnalysisContext context, List<SpecialCharacter> controls)
    {
        var unbalanced = new HashSet<int>();
        var open = new List<SpecialCharacter>();
        var currentLine = -1;

        foreach (var control in controls)
        {
            var line = context.Lines.GetLineIndex(control.Offset);
            if (line != currentLine)
            {
                unbalanced.UnionWith(open.Select(item => item.Offset));
                open.Clear();
                currentLine = line;
            }

            switch (GetKind(control.CodePoint))
            {
                case ControlKind.Embedding or ControlKind.Override when control.CodePoint != PopDirectionalFormatting:
                case ControlKind.Isolate when control.CodePoint != PopDirectionalIsolate:
                    open.Add(control);
                    break;
                case ControlKind.Embedding:
                    if (open.Count > 0 && GetKind(open[^1].CodePoint) is ControlKind.Embedding or ControlKind.Override)
                    {
                        open.RemoveAt(open.Count - 1);
                    }
                    else
                    {
                        unbalanced.Add(control.Offset);
                    }

                    break;
                case ControlKind.Isolate:
                    var isolate = open.FindLastIndex(item => GetKind(item.CodePoint) == ControlKind.Isolate);
                    if (isolate < 0)
                    {
                        unbalanced.Add(control.Offset);
                    }
                    else
                    {
                        // Встраивания внутри изоляции, не закрытые символом PDF, закрываются PDI неявно.
                        unbalanced.UnionWith(open.Skip(isolate + 1).Select(item => item.Offset));
                        open.RemoveRange(isolate, open.Count - isolate);
                    }

                    break;
            }
        }

        unbalanced.UnionWith(open.Select(item => item.Offset));
        return unbalanced;
    }

    private static bool HasRightToLeftText(AnalysisContext context, TextSpan line)
    {
        for (var offset = line.Start; offset < line.End;)
        {
            // Сами символы RLM и ALM тоже имеют класс R и AL, но текстом, написанным справа налево, не являются.
            var codePoint = context.CodePointAt(offset);
            var properties = context.Data.GetProperties(codePoint);
            if ((properties & (UnicodeProperty.BidiRightToLeft | UnicodeProperty.BidiArabicLetter)) != 0
                && (properties & UnicodeProperty.BidiControl) == 0)
            {
                return true;
            }

            offset += codePoint > 0xFFFF ? 2 : 1;
        }

        return false;
    }

    private static ControlKind GetKind(int codePoint) => codePoint switch
    {
        0x061C or 0x200E or 0x200F => ControlKind.Mark,
        0x202A or 0x202B or PopDirectionalFormatting => ControlKind.Embedding,
        0x202D or 0x202E => ControlKind.Override,
        _ => ControlKind.Isolate,
    };

    private enum ControlKind
    {
        Mark,
        Embedding,
        Override,
        Isolate,
    }
}
