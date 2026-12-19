using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Data;
using TextCleaner.Core.Models;

namespace TextCleaner.Desktop.Converters;

/// <summary>
/// Составляет текст подсказки к замечанию анализа: имя символа, коды, полное описание, подробности,
/// точную позицию, свойства Unicode, защищённый фрагмент и идентификатор правила.
/// </summary>
/// <remarks>
/// Подсказка строится строкой, а не шаблоном с привязками: всплывающее окно подсказки не входит в дерево элементов
/// строки списка, и строка не зависит от того, как в нём наследуется контекст данных.
/// Подписи берутся из ресурсов приложения (Resources/Strings).
/// </remarks>
[ValueConversion(typeof(AnalysisIssue), typeof(string))]
public sealed class IssueToolTipConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not AnalysisIssue issue)
        {
            return null;
        }

        var builder = new StringBuilder();
        if (issue.CharacterName is { } name)
        {
            builder.AppendLine(name);
        }

        builder.AppendLine(issue.CodePointNotation);
        builder.AppendLine(issue.Description);
        if (issue.Details is { } details)
        {
            builder.AppendLine(details);
        }

        builder.AppendLine(Format(culture, "Issues.ToolTip.Position",
            issue.Position.Line, issue.Position.Column, issue.Span.Start, issue.Span.Length));

        if (issue.UnicodeProperties.Count > 0)
        {
            builder.AppendLine(Format(culture, "Issues.ToolTip.Properties", string.Join(", ", issue.UnicodeProperties)));
        }

        if (issue.ProtectedSpan is { } protectedSpan)
        {
            var kind = FindString("ProtectedSpanKind." + protectedSpan.Kind) ?? protectedSpan.Kind.ToString();
            builder.AppendLine(Format(culture, "Issues.ToolTip.Protected", kind));
        }

        builder.Append(Format(culture, "Issues.ToolTip.Rule", issue.RuleId));
        return builder.ToString();
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static string Format(CultureInfo culture, string key, params object[] arguments)
    {
        // Без ресурса (например, в дизайнере XAML) значения выводятся через пробел.
        var format = FindString(key);
        return format is null
            ? string.Join(" ", arguments)
            : string.Format(culture, format, arguments);
    }

    private static string? FindString(string key) => Application.Current?.TryFindResource(key) as string;
}
