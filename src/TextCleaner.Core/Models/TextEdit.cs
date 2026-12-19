namespace TextCleaner.Core.Models;

/// <summary>
/// Применённая правка: фрагмент исходного текста заменён новым текстом.
/// </summary>
/// <remarks>
/// Удаление — правка с пустой заменой. Правки одного результата не пересекаются и упорядочены по положению
/// в исходном тексте, поэтому по ним однозначно сопоставляются позиции исходного и обработанного текста.
/// </remarks>
/// <param name="RuleId">
/// Идентификатор правила, по которому сделана правка, например «invisible.soft-hyphen»; совпадает
/// с идентификатором правила анализа, которое сообщает о том же дефекте.
/// </param>
/// <param name="SourceSpan">Заменённый фрагмент исходного текста.</param>
/// <param name="Replacement">Новый текст; пустая строка означает удаление.</param>
/// <param name="ResultSpan">Положение замены в обработанном тексте; его длина равна длине <paramref name="Replacement"/>.</param>
public sealed record TextEdit(string RuleId, TextSpan SourceSpan, string Replacement, TextSpan ResultSpan)
{
    /// <summary>Правка удаляет фрагмент, ничего не вставляя.</summary>
    public bool IsRemoval => Replacement.Length == 0;
}
