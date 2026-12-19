using System.Globalization;

namespace TextCleaner.Core.Models;

/// <summary>
/// Диагностическое замечание: особенность исходного текста, найденная правилом анализа.
/// </summary>
/// <remarks>
/// Замечание только описывает особенность и не означает, что текст будет или должен быть изменён.
/// Все позиции отсчитываются от неизменённого исходного текста. Формат замечания описан в docs/UNICODE-RULES.md (раздел «Отчёт анализа»).
/// </remarks>
public sealed class AnalysisIssue
{
    internal AnalysisIssue(
        string ruleId,
        IssueCategory category,
        IssueSeverity severity,
        TextSpan span,
        TextPosition position,
        IReadOnlyList<int> codePoints,
        int repeatCount,
        string codePointNotation,
        string displayText,
        string? characterName,
        string description,
        string? details,
        IReadOnlyList<string> unicodeProperties,
        ProtectedSpan? protectedSpan)
    {
        RuleId = ruleId;
        Category = category;
        Severity = severity;
        Span = span;
        Position = position;
        CodePoints = codePoints;
        RepeatCount = repeatCount;
        CodePointNotation = codePointNotation;
        DisplayText = displayText;
        CharacterName = characterName;
        Description = description;
        Details = details;
        UnicodeProperties = unicodeProperties;
        ProtectedSpan = protectedSpan;
    }

    /// <summary>Постоянный идентификатор правила, например «invisible.zero-width-space».</summary>
    public string RuleId { get; }

    /// <summary>Категория замечания.</summary>
    public IssueCategory Category { get; }

    /// <summary>Уровень важности.</summary>
    public IssueSeverity Severity { get; }

    /// <summary>Положение фрагмента в исходном тексте (смещение и длина в UTF-16).</summary>
    public TextSpan Span { get; }

    /// <summary>Строка и столбец начала фрагмента (с 1; система подсчёта — в <see cref="TextPosition"/>).</summary>
    public TextPosition Position { get; }

    /// <summary>
    /// Кодовые точки одного вхождения. Непарный суррогат представлен своим значением (D800–DFFF).
    /// Если вхождение повторяется подряд, фрагмент содержит <see cref="RepeatCount"/> таких вхождений.
    /// </summary>
    public IReadOnlyList<int> CodePoints { get; }

    /// <summary>Сколько раз вхождение повторяется подряд (не меньше 1).</summary>
    public int RepeatCount { get; }

    /// <summary>Запись кодовых точек, например «U+200B», «U+0456 U+0308» или «U+0020×3» (три пробела подряд).</summary>
    public string CodePointNotation { get; }

    /// <summary>
    /// Безопасное представление одного вхождения: невидимые и управляющие символы заменены подписями
    /// вида [ZWSP] или [U+2003], поэтому его можно показывать в интерфейсе.
    /// </summary>
    public string DisplayText { get; }

    /// <summary>
    /// Имя символа по Unicode Character Database, например «ZERO WIDTH SPACE», если замечание относится
    /// к одной кодовой точке и её имя есть во встроенных данных; иначе <see langword="null"/>.
    /// </summary>
    public string? CharacterName { get; }

    /// <summary>Краткое описание особенности.</summary>
    public string Description { get; }

    /// <summary>Дополнительные сведения, например форма NFC фрагмента; может отсутствовать.</summary>
    public string? Details { get; }

    /// <summary>
    /// Все свойства Unicode символа, найденные во встроенных данных, и его общая категория,
    /// например «Default_Ignorable_Code_Point», «Join_Control», «General_Category=Cf».
    /// Для замечаний о фрагментах из нескольких разных символов список пуст.
    /// </summary>
    public IReadOnlyList<string> UnicodeProperties { get; }

    /// <summary>Защищённый фрагмент, с которым пересекается замечание, или <see langword="null"/>.</summary>
    public ProtectedSpan? ProtectedSpan { get; }

    /// <summary>Замечание относится к защищённому фрагменту (ссылке, коду и т. п.).</summary>
    public bool IsInProtectedSpan => ProtectedSpan is not null;

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{RuleId} {Severity} {Span} {Position} {CodePointNotation}");
}
