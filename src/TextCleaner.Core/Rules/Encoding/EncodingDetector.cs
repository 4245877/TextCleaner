using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.Encoding;

/// <summary>
/// Сообщает о нарушениях UTF-16 (непарных суррогатах) и о символах, которые обычно означают потерю или
/// повреждение данных: U+FFFD, U+FFFC, несимволы, символы частного использования, неназначенные кодовые точки.
/// </summary>
internal sealed class EncodingDetector : IIssueDetector
{
    /// <summary>Старший суррогат без младшего.</summary>
    public static readonly AnalysisRule UnpairedHighSurrogate =
        new("encoding.unpaired-high-surrogate", IssueCategory.Encoding, "Непарный старший суррогат");

    /// <summary>Младший суррогат без старшего.</summary>
    public static readonly AnalysisRule UnpairedLowSurrogate =
        new("encoding.unpaired-low-surrogate", IssueCategory.Encoding, "Непарный младший суррогат");

    /// <summary>Символ замены U+FFFD.</summary>
    public static readonly AnalysisRule ReplacementCharacter =
        new("encoding.replacement-character", IssueCategory.Encoding, "Символ замены U+FFFD");

    /// <summary>Символ замещения объекта U+FFFC.</summary>
    public static readonly AnalysisRule ObjectReplacementCharacter =
        new("encoding.object-replacement-character", IssueCategory.Encoding, "Символ замещения объекта U+FFFC");

    /// <summary>Несимвол (Noncharacter_Code_Point).</summary>
    public static readonly AnalysisRule Noncharacter =
        new("encoding.noncharacter", IssueCategory.Encoding, "Несимвол");

    /// <summary>Символ области частного использования.</summary>
    public static readonly AnalysisRule PrivateUse =
        new("encoding.private-use", IssueCategory.Encoding, "Символ области частного использования");

    /// <summary>Неназначенная кодовая точка.</summary>
    public static readonly AnalysisRule Unassigned =
        new("encoding.unassigned", IssueCategory.Encoding, "Неназначенная кодовая точка");

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } =
        [UnpairedHighSurrogate, UnpairedLowSurrogate, ReplacementCharacter, ObjectReplacementCharacter, Noncharacter, PrivateUse, Unassigned];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        foreach (var run in context.Characters.GetRuns(IsEncodingClass))
        {
            switch (run.Class)
            {
                case CharacterClass.UnpairedHighSurrogate:
                    issues.AddRun(UnpairedHighSurrogate, IssueSeverity.Critical, run,
                        "Старший суррогат без парного младшего: текст содержит некорректную последовательность UTF-16. "
                        + "Такой символ не отображается, а при сохранении в UTF-8 обычно заменяется на U+FFFD.");
                    break;
                case CharacterClass.UnpairedLowSurrogate:
                    issues.AddRun(UnpairedLowSurrogate, IssueSeverity.Critical, run,
                        "Младший суррогат без парного старшего: текст содержит некорректную последовательность UTF-16. "
                        + "Такой символ не отображается, а при сохранении в UTF-8 обычно заменяется на U+FFFD.");
                    break;
                case CharacterClass.ReplacementCharacter:
                    issues.AddRun(ReplacementCharacter, IssueSeverity.Warning, run,
                        "Символ замены U+FFFD: обычно стоит на месте символа, потерянного при неверном преобразовании "
                        + "кодировки. Это настоящий символ текста, а не ошибка UTF-16.");
                    break;
                case CharacterClass.ObjectReplacementCharacter:
                    issues.AddRun(ObjectReplacementCharacter, IssueSeverity.Warning, run,
                        "Символ замещения объекта U+FFFC: заполнитель на месте изображения или другого объекта, "
                        + "обычно остаётся после копирования из текстовых редакторов.");
                    break;
                case CharacterClass.Noncharacter:
                    issues.AddRun(Noncharacter, IssueSeverity.Warning, run,
                        "Несимвол: кодовая точка зарезервирована Unicode для внутреннего использования программами "
                        + "и не должна встречаться в обмениваемом тексте.");
                    break;
                case CharacterClass.PrivateUse:
                    issues.AddRun(PrivateUse, IssueSeverity.Warning, run,
                        "Символ области частного использования: его вид зависит от шрифта или программы. "
                        + "Часто появляется при копировании из PDF или на месте значков.");
                    break;
                case CharacterClass.Unassigned:
                    issues.AddRun(Unassigned, IssueSeverity.Warning, run,
                        $"Кодовая точка не назначена в Unicode {context.Data.Version}: символ может не отображаться. "
                        + "Возможно, он добавлен в более новой версии Unicode или данные повреждены.");
                    break;
            }
        }
    }

    private static bool IsEncodingClass(CharacterClass characterClass) => characterClass is CharacterClass.UnpairedHighSurrogate
        or CharacterClass.UnpairedLowSurrogate or CharacterClass.ReplacementCharacter
        or CharacterClass.ObjectReplacementCharacter or CharacterClass.Noncharacter
        or CharacterClass.PrivateUse or CharacterClass.Unassigned;
}
