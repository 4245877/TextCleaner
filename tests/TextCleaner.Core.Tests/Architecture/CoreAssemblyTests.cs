using System.Reflection;
using System.Runtime.Versioning;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Core.Tests.Architecture;

/// <summary>
/// Проверяет, что сборка ядра остаётся независимой от операционной системы,
/// пользовательского интерфейса и сторонних библиотек.
/// </summary>
public sealed class CoreAssemblyTests
{
    private static readonly Assembly CoreAssembly = typeof(ProcessingProfileKind).Assembly;

    [Fact]
    public void CoreAssembly_IsNotBoundToOperatingSystem()
    {
        Assert.Null(CoreAssembly.GetCustomAttribute<TargetPlatformAttribute>());
        Assert.Empty(CoreAssembly.GetCustomAttributes<SupportedOSPlatformAttribute>());
    }

    [Fact]
    public void CoreAssembly_ReferencesOnlyBaseClassLibrary()
    {
        var foreignReferences = CoreAssembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => !IsBaseClassLibraryAssembly(name))
            .ToArray();

        Assert.Empty(foreignReferences);
    }

    /// <summary>
    /// Сборки базовой библиотеки .NET, за исключением технологий интерфейса Windows (WPF, WinForms, XAML).
    /// </summary>
    private static bool IsBaseClassLibraryAssembly(string name) =>
        name is "System" or "netstandard" or "mscorlib"
        || (name.StartsWith("System.", StringComparison.Ordinal)
            && !name.StartsWith("System.Windows", StringComparison.Ordinal)
            && !name.StartsWith("System.Xaml", StringComparison.Ordinal));
}
