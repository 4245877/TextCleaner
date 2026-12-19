namespace TextCleaner.Integration.Tests.Architecture;

/// <summary>
/// Проверяет, что фактические зависимости между проектами соответствуют правилам
/// из docs/ARCHITECTURE.md (раздел «Зависимости между проектами»).
/// </summary>
public sealed class ProjectDependencyTests
{
    [Theory]
    [InlineData("TextCleaner.Core")]
    [InlineData("TextCleaner.Infrastructure", "TextCleaner.Core")]
    [InlineData("TextCleaner.Desktop", "TextCleaner.Core", "TextCleaner.Infrastructure")]
    public void Project_ReferencesExactlyDocumentedProjects(string projectName, params string[] documentedReferences)
    {
        var actualReferences = SolutionProjects.GetProjectReferences(projectName);

        Assert.Equal(
            documentedReferences.Order(StringComparer.Ordinal),
            actualReferences.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CoreProject_HasNoPackageReferences()
    {
        Assert.Empty(SolutionProjects.GetPackageReferences("TextCleaner.Core"));
    }
}
