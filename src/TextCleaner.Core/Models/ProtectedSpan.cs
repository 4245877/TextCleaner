namespace TextCleaner.Core.Models;

/// <summary>
/// Защищённый фрагмент исходного текста: тип и положение.
/// </summary>
/// <param name="Kind">Тип фрагмента.</param>
/// <param name="Span">Положение фрагмента в исходном тексте.</param>
public sealed record ProtectedSpan(ProtectedSpanKind Kind, TextSpan Span);
