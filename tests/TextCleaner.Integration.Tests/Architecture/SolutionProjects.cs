using System.IO;
using System.Xml.Linq;

namespace TextCleaner.Integration.Tests.Architecture;

/// <summary>
/// Чтение файлов проектов каталога src для проверки архитектурных правил.
/// </summary>
internal static class SolutionProjects
{
    private const string SolutionFileName = "TextCleaner.slnx";

    private static readonly Lazy<DirectoryInfo> SolutionDirectory = new(FindSolutionDirectory);

    /// <summary>
    /// Возвращает имена проектов, на которые ссылается указанный проект.
    /// </summary>
    public static IReadOnlyList<string> GetProjectReferences(string projectName) =>
        GetItemIncludes(projectName, "ProjectReference")
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .ToList();

    /// <summary>
    /// Возвращает идентификаторы NuGet-пакетов, на которые ссылается указанный проект.
    /// </summary>
    public static IReadOnlyList<string> GetPackageReferences(string projectName) =>
        GetItemIncludes(projectName, "PackageReference").ToList();

    private static IEnumerable<string> GetItemIncludes(string projectName, string itemType)
    {
        var projectPath = Path.Combine(SolutionDirectory.Value.FullName, "src", projectName, $"{projectName}.csproj");

        return XDocument.Load(projectPath)
            .Descendants(itemType)
            .Select(item => (string?)item.Attribute("Include") ?? string.Empty);
    }

    private static DirectoryInfo FindSolutionDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                return directory;
            }
        }

        throw new InvalidOperationException(
            $"Файл {SolutionFileName} не найден в каталоге {AppContext.BaseDirectory} и его родительских каталогах.");
    }
}
