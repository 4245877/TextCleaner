using System.IO;

namespace TextCleaner.Integration.Tests.TestSupport;

/// <summary>Временный каталог теста; удаляется вместе с содержимым.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("TextCleaner.Tests.").FullName;

    public string GetPath(string relativePath) => System.IO.Path.Combine(Path, relativePath);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
