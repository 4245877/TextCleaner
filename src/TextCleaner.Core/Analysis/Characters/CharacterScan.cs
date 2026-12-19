using TextCleaner.Core.Models;

namespace TextCleaner.Core.Analysis.Characters;

/// <summary>
/// Результат одного прохода по тексту: все особые символы в порядке следования и сведения о суррогатах.
/// </summary>
/// <remarks>
/// Обычные символы, пробелы U+0020, табуляции, CR, LF и комбинируемые знаки в список не попадают:
/// на типичном тексте список короткий, и правила, которые проверяют отдельные символы, не перебирают
/// весь текст заново.
/// </remarks>
internal sealed class CharacterScan
{
    private const int CancellationCheckInterval = 1 << 16;

    private readonly List<SpecialCharacter> _characters;

    private CharacterScan(List<SpecialCharacter> characters, int surrogatePairCount, int unpairedSurrogateCount)
    {
        _characters = characters;
        SurrogatePairCount = surrogatePairCount;
        UnpairedSurrogateCount = unpairedSurrogateCount;
    }

    /// <summary>Особые символы в порядке следования в тексте.</summary>
    public IReadOnlyList<SpecialCharacter> Characters => _characters;

    /// <summary>Число корректных суррогатных пар.</summary>
    public int SurrogatePairCount { get; }

    /// <summary>Число непарных суррогатов.</summary>
    public int UnpairedSurrogateCount { get; }

    /// <summary>Просматривает текст и находит особые символы.</summary>
    public static CharacterScan Scan(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        var table = CharacterClassifier.Table;
        var characters = new List<SpecialCharacter>();
        var pairs = 0;
        var unpaired = 0;
        var untilCancellationCheck = CancellationCheckInterval;

        for (var index = 0; index < text.Length;)
        {
            if (--untilCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            var unit = text[index];
            var characterClass = table[unit];
            if (IsSkipped(characterClass))
            {
                index++;
                continue;
            }

            if (characterClass != CharacterClass.Surrogate)
            {
                characters.Add(new SpecialCharacter(index, 1, unit, characterClass));
                index++;
                continue;
            }

            if (char.IsHighSurrogate(unit) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                pairs++;
                var codePoint = char.ConvertToUtf32(unit, text[index + 1]);
                var supplementaryClass = table[codePoint];
                if (!IsSkipped(supplementaryClass))
                {
                    characters.Add(new SpecialCharacter(index, 2, codePoint, supplementaryClass));
                }

                index += 2;
                continue;
            }

            // Непарный суррогат сохраняется как есть и никогда не заменяется на U+FFFD.
            unpaired++;
            characters.Add(new SpecialCharacter(
                index,
                1,
                unit,
                char.IsHighSurrogate(unit) ? CharacterClass.UnpairedHighSurrogate : CharacterClass.UnpairedLowSurrogate));
            index++;
        }

        return new CharacterScan(characters, pairs, unpaired);
    }

    /// <summary>
    /// Классы, которые не попадают в список особых символов: обычные символы, U+0020, табуляция, CR, LF
    /// и комбинируемые знаки (их последовательности проверяет отдельный проход правил комбинируемых знаков).
    /// </summary>
    public static bool IsSkipped(CharacterClass characterClass) =>
        characterClass <= CharacterClass.CarriageReturn || characterClass == CharacterClass.CombiningMark;

    /// <summary>Возвращает число особых символов указанного класса.</summary>
    public int Count(CharacterClass characterClass)
    {
        var count = 0;
        foreach (var character in _characters)
        {
            if (character.Class == characterClass)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Возвращает последовательности одинаковых подряд идущих символов, класс которых удовлетворяет условию.
    /// </summary>
    public IEnumerable<CharacterRun> GetRuns(Func<CharacterClass, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        for (var index = 0; index < _characters.Count;)
        {
            var first = _characters[index];
            if (!predicate(first.Class))
            {
                index++;
                continue;
            }

            var count = 1;
            var end = first.End;
            while (index + count < _characters.Count
                && _characters[index + count].Offset == end
                && _characters[index + count].CodePoint == first.CodePoint
                && _characters[index + count].Class == first.Class)
            {
                end = _characters[index + count].End;
                count++;
            }

            yield return new CharacterRun(first, count, TextSpan.FromBounds(first.Offset, end));
            index += count;
        }
    }
}
