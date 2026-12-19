using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.UnicodeNormalization;

/// <summary>Итог проверки NFC и фрагменты текста, не соответствующие NFC.</summary>
/// <param name="Result">Итог проверки.</param>
/// <param name="Fragments">Фрагменты не в NFC, упорядоченные по положению.</param>
internal sealed record NormalizationCheck(NormalizationCheckResult Result, IReadOnlyList<TextSpan> Fragments);
