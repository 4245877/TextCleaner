using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules;

/// <summary>
/// Правило анализа: постоянный идентификатор, категория и название.
/// </summary>
/// <param name="Id">
/// Постоянный уникальный идентификатор, например «invisible.zero-width-space». Не меняется между версиями,
/// поэтому на него можно ссылаться в настройках и отчётах.
/// </param>
/// <param name="Category">Категория замечаний, которые создаёт правило.</param>
/// <param name="Title">Краткое название правила.</param>
public sealed record AnalysisRule(string Id, IssueCategory Category, string Title);
