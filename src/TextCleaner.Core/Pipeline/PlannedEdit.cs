using TextCleaner.Core.Models;

namespace TextCleaner.Core.Pipeline;

/// <summary>Правка, которую предлагает правило очистки, до её применения к тексту.</summary>
/// <param name="Span">Заменяемый фрагмент исходного текста.</param>
/// <param name="Replacement">Новый текст; пустая строка — удаление.</param>
/// <param name="RuleId">Идентификатор правила.</param>
internal readonly record struct PlannedEdit(TextSpan Span, string Replacement, string RuleId);
