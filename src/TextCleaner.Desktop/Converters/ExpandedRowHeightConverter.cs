using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TextCleaner.Desktop.Converters;

/// <summary>
/// Высота строки сетки для раскрывающейся панели. Если все значения привязки истинны (например, панель раскрыта
/// и в ней есть список), строка получает пропорциональную долю высоты (<c>*</c>) и минимальную высоту
/// <see cref="ExpandedMinHeight"/>; иначе — высоту по содержимому (<c>Auto</c>) без минимума.
/// </summary>
/// <remarks>
/// Так панель со списком делит высоту окна с текстовыми полями и не сжимается до нечитаемой, а свёрнутая
/// или пустая панель занимает ровно столько места, сколько нужно её заголовку и сводке.
/// Для свойства <c>Height</c> возвращается <see cref="GridLength"/>, для <c>MinHeight</c> — число.
/// </remarks>
public sealed class ExpandedRowHeightConverter : IMultiValueConverter
{
    /// <summary>Доля высоты строки в раскрытом состоянии; по умолчанию 1 (<c>*</c>).</summary>
    public double StarWeight { get; set; } = 1;

    /// <summary>Минимальная высота строки в раскрытом состоянии, в независимых от устройства пикселях.</summary>
    public double ExpandedMinHeight { get; set; }

    /// <inheritdoc />
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(values);

        var expanded = values.Length > 0 && values.All(value => value is true);
        if (targetType == typeof(double))
        {
            return expanded ? ExpandedMinHeight : 0d;
        }

        return expanded ? new GridLength(StarWeight, GridUnitType.Star) : GridLength.Auto;
    }

    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
