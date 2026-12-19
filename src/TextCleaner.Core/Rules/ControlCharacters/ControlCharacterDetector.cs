using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.ControlCharacters;

/// <summary>
/// Сообщает об управляющих символах C0 и C1 (категория Cc). Табуляция, LF и CR не считаются замечаниями,
/// NEL (U+0085) проверяется правилами переносов строк.
/// </summary>
internal sealed class ControlCharacterDetector : IIssueDetector
{
    /// <summary>Нулевой символ U+0000.</summary>
    public static readonly AnalysisRule Null = new("control.null", IssueCategory.ControlCharacters, "Нулевой символ NUL");

    /// <summary>Вертикальная табуляция U+000B.</summary>
    public static readonly AnalysisRule VerticalTab = new("control.vertical-tab", IssueCategory.ControlCharacters, "Вертикальная табуляция");

    /// <summary>Перевод страницы U+000C.</summary>
    public static readonly AnalysisRule FormFeed = new("control.form-feed", IssueCategory.ControlCharacters, "Перевод страницы");

    /// <summary>Символ удаления U+007F.</summary>
    public static readonly AnalysisRule Delete = new("control.delete", IssueCategory.ControlCharacters, "Управляющий символ DEL");

    /// <summary>Прочие управляющие символы C0.</summary>
    public static readonly AnalysisRule C0 = new("control.c0", IssueCategory.ControlCharacters, "Управляющий символ C0");

    /// <summary>Управляющие символы C1.</summary>
    public static readonly AnalysisRule C1 = new("control.c1", IssueCategory.ControlCharacters, "Управляющий символ C1");

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [Null, VerticalTab, FormFeed, Delete, C0, C1];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        foreach (var run in context.Characters.GetRuns(characterClass => characterClass == CharacterClass.Control))
        {
            switch (run.CodePoint)
            {
                case 0x0000:
                    issues.AddRun(Null, IssueSeverity.Critical, run,
                        "Нулевой символ NUL: во многих программах обрывает текст или нарушает его обработку.");
                    break;
                case 0x000B:
                    issues.AddRun(VerticalTab, IssueSeverity.Warning, run,
                        "Вертикальная табуляция: так Microsoft Word и PowerPoint обозначают разрыв строки внутри абзаца. "
                        + "В обычном тексте не отображается и строку не переносит.");
                    break;
                case 0x000C:
                    issues.AddRun(FormFeed, IssueSeverity.Warning, run,
                        "Перевод страницы: обозначает разрыв страницы в текстовых файлах; в обычном тексте не отображается.");
                    break;
                case 0x007F:
                    issues.AddRun(Delete, IssueSeverity.Warning, run,
                        "Управляющий символ DEL: не отображается и не имеет смысла в обычном тексте.");
                    break;
                case < 0x0080:
                    issues.AddRun(C0, IssueSeverity.Warning, run,
                        "Управляющий символ C0: не отображается и не имеет смысла в обычном тексте; "
                        + "обычно остаётся от двоичных данных или служебной разметки.");
                    break;
                default:
                    issues.AddRun(C1, IssueSeverity.Warning, run,
                        "Управляющий символ C1: не отображается; обычно появляется при неверном перекодировании текста "
                        + "(например, если текст в Windows-1252 прочитан как ISO-8859-1).");
                    break;
            }
        }
    }
}
