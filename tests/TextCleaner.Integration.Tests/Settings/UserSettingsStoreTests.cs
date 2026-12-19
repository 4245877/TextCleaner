using System.IO;
using TextCleaner.Core.Profiles;
using TextCleaner.Infrastructure.Settings;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.Settings;

/// <summary>
/// Файл настроек: сохранение и восстановление, значения по умолчанию при отсутствующем, повреждённом
/// и недоступном файле. Настоящий файл настроек пользователя тесты не затрагивают.
/// </summary>
public sealed class UserSettingsStoreTests
{
    [Fact]
    public void Load_WithoutFile_ReturnsDefaults()
    {
        using var directory = new TemporaryDirectory();

        var settings = new UserSettingsStore(directory.GetPath("settings.json")).Load();

        Assert.Equal(ProcessingProfileKind.Standard, settings.Profile);
        Assert.False(settings.AutoProcessOnPaste);
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory.Path));
    }

    [Fact]
    public void Save_CreatesDirectory_AndLoadRestoresSettings()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.GetPath(@"TextCleaner\settings.json");
        var settings = new UserSettings { Profile = ProcessingProfileKind.Safe, AutoProcessOnPaste = true };

        new UserSettingsStore(path).Save(settings);

        Assert.Equal(settings, new UserSettingsStore(path).Load());
        Assert.Equal(
            """{"profile":"Safe","autoProcessOnPaste":true}""",
            string.Concat(File.ReadAllText(path).Where(character => !char.IsWhiteSpace(character))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("не JSON")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{ "profile": "Safe", """)]
    [InlineData("""{ "profile": "Unknown", "autoProcessOnPaste": true }""")]
    [InlineData("""{ "profile": 0 }""")]
    [InlineData("""{ "autoProcessOnPaste": "да" }""")]
    public void Load_DamagedFile_ReturnsDefaults_AndSaveRepairsIt(string content)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.GetPath("settings.json");
        File.WriteAllText(path, content);
        var store = new UserSettingsStore(path);

        Assert.Equal(new UserSettings(), store.Load());
        Assert.Equal(content, File.ReadAllText(path));

        var settings = new UserSettings { AutoProcessOnPaste = true };
        store.Save(settings);
        Assert.Equal(settings, store.Load());
    }

    [Fact]
    public void InaccessibleFile_IsNotAnError()
    {
        using var directory = new TemporaryDirectory();

        // Файл открыт другим процессом без совместного доступа
        var path = directory.GetPath("settings.json");
        using (new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var store = new UserSettingsStore(path);
            Assert.Equal(new UserSettings(), store.Load());
            store.Save(new UserSettings { AutoProcessOnPaste = true });
        }

        // На месте файла каталог: система отказывает в доступе
        var occupied = new UserSettingsStore(directory.Path);
        Assert.Equal(new UserSettings(), occupied.Load());
        occupied.Save(new UserSettings { AutoProcessOnPaste = true });
    }
}
