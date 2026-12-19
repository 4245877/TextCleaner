using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TextCleaner.Infrastructure.Settings;

/// <summary>
/// Хранит настройки пользователя в файле JSON.
/// </summary>
/// <remarks>
/// Настройки не должны мешать работе: если файл отсутствует, повреждён или недоступен, действуют значения
/// по умолчанию, а изменение, которое не удалось записать, действует до конца сеанса.
/// </remarks>
/// <param name="path">Полный путь к файлу настроек.</param>
public sealed class UserSettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>Файл настроек текущего пользователя: <c>%LocalAppData%\TextCleaner\settings.json</c>.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TextCleaner", "settings.json");

    /// <summary>Читает настройки; если это невозможно, возвращает значения по умолчанию.</summary>
    /// <returns>Настройки пользователя.</returns>
    public UserSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(path), Options) ?? new UserSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UserSettings();
        }
    }

    /// <summary>Записывает настройки, создавая каталог при необходимости.</summary>
    /// <param name="settings">Настройки пользователя.</param>
    public void Save(UserSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Настройка продолжает действовать в текущем сеансе
        }
    }
}
