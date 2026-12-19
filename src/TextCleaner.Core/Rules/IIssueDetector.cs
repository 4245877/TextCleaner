using TextCleaner.Core.Analysis;

namespace TextCleaner.Core.Rules;

/// <summary>
/// Детектор замечаний одной категории: применяет свои правила к тексту и сообщает о найденных особенностях.
/// </summary>
/// <remarks>
/// Детектор не изменяет текст и не хранит состояние между вызовами, поэтому один экземпляр
/// можно использовать для нескольких анализов, в том числе одновременно.
/// </remarks>
internal interface IIssueDetector
{
    /// <summary>Правила, о нарушении которых может сообщить детектор.</summary>
    IReadOnlyList<AnalysisRule> Rules { get; }

    /// <summary>Находит особенности текста и добавляет замечания в <paramref name="issues"/>.</summary>
    void Detect(AnalysisContext context, IssueCollector issues);
}
