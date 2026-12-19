using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.UnicodeNormalization;

/// <summary>
/// Сообщает о фрагментах, не соответствующих форме нормализации NFC. Текст при этом не нормализуется.
/// </summary>
internal sealed class NormalizationDetector : IIssueDetector
{
    /// <summary>Фрагмент не в форме NFC.</summary>
    public static readonly AnalysisRule NotNfc = new("normalization.not-nfc", IssueCategory.Normalization, "Фрагмент не в форме NFC");

    private const string DecomposedDescription =
        "Символ записан в разложенном виде: основа и комбинируемый знак вместо одного составного символа (форма NFC). "
        + "Выглядит так же, но мешает поиску и сравнению текста.";

    private const string ReorderedDescription =
        "Комбинируемые знаки записаны не в каноническом порядке Unicode. Выглядит так же, но мешает поиску и сравнению текста.";

    private const string ReplacedDescription =
        "Символ, который при нормализации NFC заменяется другим (например, знак ангстрема — буквой Å). "
        + "Выглядит похоже, но мешает поиску и сравнению текста.";

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [NotNfc];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        foreach (var fragment in context.Normalization.Fragments)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            var codePoints = context.GetCodePoints(fragment);
            var normalized = context.Text.Substring(fragment.Start, fragment.Length).Normalize(NormalizationForm.FormC);
            var normalizedCodePoints = GetCodePoints(normalized);

            string description;
            if (normalizedCodePoints.Length < codePoints.Length)
            {
                description = DecomposedDescription;
            }
            else if (normalizedCodePoints.Order().SequenceEqual(codePoints.Order()))
            {
                description = ReorderedDescription;
            }
            else
            {
                description = ReplacedDescription;
            }

            var details = "Форма NFC: " + CodePointFormatter.FormatSequence(normalizedCodePoints)
                + " (" + CodePointFormatter.ToSafeDisplay(normalizedCodePoints, context.Data) + ")";
            issues.AddFragment(NotNfc, IssueSeverity.Warning, fragment, codePoints, description, details);
        }
    }

    private static int[] GetCodePoints(string text)
    {
        var result = new List<int>(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            result.Add(rune.Value);
        }

        return [.. result];
    }
}
