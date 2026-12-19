using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TextCleaner.Desktop.Converters;

/// <summary>
/// Преобразует значение перечисления в строку из ресурсов приложения по ключу «Префикс.Значение»,
/// например <c>IssueSeverity.Warning</c> → «Предупреждение». Префикс по умолчанию — имя типа перечисления.
/// </summary>
/// <remarks>
/// Так подписи значений перечислений ядра локализуются вместе с остальными строками интерфейса
/// (Resources/Strings), а ядро не содержит строк интерфейса.
/// </remarks>
[ValueConversion(typeof(Enum), typeof(string))]
public sealed class EnumToResourceConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not Enum enumValue)
        {
            return string.Empty;
        }

        var prefix = parameter as string ?? enumValue.GetType().Name;
        var key = prefix + "." + enumValue;
        return Application.Current?.TryFindResource(key) as string ?? enumValue.ToString();
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
