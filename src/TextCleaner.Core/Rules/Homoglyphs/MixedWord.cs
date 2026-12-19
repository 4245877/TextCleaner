using System.Buffers;
using System.Collections.Frozen;
using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>
/// Слово с латинскими и кириллическими буквами и его признаки, которые не зависят от соседнего текста.
/// </summary>
internal sealed class MixedWord
{
    private static readonly SearchValues<char> CyrillicVowels = SearchValues.Create("аеєиіїоуюяыэё");

    /// <summary>Сокращения, которые пишут индексом у обозначения величины: Pном, Tмакс. Величина — не слово.</summary>
    private static readonly FrozenSet<string> IndexNames = new[]
    {
        "макс", "мін", "мин", "ном", "норм", "сер", "заг", "общ", "вих", "вых", "поч", "нач", "кін", "доп", "роб",
        "розр", "расч", "факт", "теор", "пит", "еф", "эф", "екв", "экв",
    }.ToFrozenSet(StringComparer.Ordinal);

    private readonly string _text;
    private readonly List<WordLetter> _letters;
    private readonly int _latinBlockCount;

    /// <summary>Читает буквы слова и вычисляет его признаки.</summary>
    public MixedWord(AnalysisContext context, Word word)
    {
        ArgumentNullException.ThrowIfNull(context);

        _text = context.Text;
        _letters = new List<WordLetter>(word.LetterCount);
        Word = WordReader.Read(context, word.Span.Start, _letters);

        var previousIsLatin = false;
        foreach (var letter in _letters)
        {
            if (letter.IsLatin)
            {
                LatinCount++;
                _latinBlockCount += previousIsLatin ? 0 : 1;
                LatinLetters |= GetLetterBit(_text, letter.Span);
            }
            else
            {
                CyrillicCount++;
                CyrillicOnlyCount += (letter.Traits & LetterTraits.CyrillicOnly) != 0 ? 1 : 0;
            }

            previousIsLatin = letter.IsLatin;
        }
    }

    /// <summary>Слово.</summary>
    public Word Word { get; }

    /// <summary>Фрагмент текста, занимаемый словом.</summary>
    public TextSpan Span => Word.Span;

    /// <summary>Буквы слова.</summary>
    public IReadOnlyList<WordLetter> Letters => _letters;

    /// <summary>Число латинских букв.</summary>
    public int LatinCount { get; }

    /// <summary>Число остальных букв; если в слове нет других письменностей, все они кириллические.</summary>
    public int CyrillicCount { get; }

    /// <summary>Число кириллических букв, не похожих на латинские: они показывают, что слово кириллическое.</summary>
    public int CyrillicOnlyCount { get; }

    /// <summary>Какие латинские буквы есть в слове: по биту на букву без учёта регистра и знаков.</summary>
    public int LatinLetters { get; }

    /// <summary>Все буквы слова заглавные.</summary>
    public bool IsAllCaps => (Word.Traits & LetterTraits.Lowercase) == 0;

    /// <summary>В слове есть латинская «i» (в любом регистре, со знаками или без).</summary>
    public bool HasLatinI => (LatinLetters & GetLetterBit('i')) != 0;

    /// <summary>
    /// Строчная латинская «i» стоит не в начале слова. В русских словах её там не бывает, поэтому несколько таких
    /// слов — признак украинского текста, в котором нет ни одной кириллической «і».
    /// </summary>
    public bool HasInnerLatinI
    {
        get
        {
            for (var index = 1; index < _letters.Count; index++)
            {
                var letter = _letters[index];
                if (letter.IsLatin && !letter.IsUppercase && GetLetterBit(_text, letter.Span) == GetLetterBit('i'))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Регистр меняется на латинской букве так, как не бывает в обычном слове: «iФон», «вітамінC», «кBт».
    /// </summary>
    public bool HasIrregularCase
    {
        get
        {
            for (var index = 0; index < _letters.Count; index++)
            {
                if (!_letters[index].IsLatin)
                {
                    continue;
                }

                var isIrregular = _letters[index].IsUppercase
                    ? index > 0 && !_letters[index - 1].IsUppercase
                    : index + 1 < _letters.Count && _letters[index + 1].IsUppercase;
                if (isIrregular)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Слово начинается с латинского сокращения из двух и более заглавных букв, за которым идут строчные
    /// кириллические: «IPшник», «XXст».
    /// </summary>
    public bool StartsWithLatinAbbreviation
    {
        get
        {
            var length = 0;
            while (length < _letters.Count && _letters[length] is { IsLatin: true, IsUppercase: true })
            {
                length++;
            }

            return length >= 2 && length < _letters.Count && _letters[length] is { IsLatin: false, IsUppercase: false };
        }
    }

    /// <summary>
    /// Латинские буквы идут подряд (две и более) в начале или в конце слова, как основа иностранного слова
    /// с кириллическим окончанием: «appка». Сочетание «ii» основой не бывает.
    /// </summary>
    public bool HasLatinStem =>
        _latinBlockCount == 1 && LatinCount >= 2 && (_letters[0].IsLatin || _letters[^1].IsLatin)
        && !(LatinLetters == GetLetterBit('i') && (Word.Traits & LetterTraits.Uppercase) == 0);

    /// <summary>Первая буква — заглавная латинская, остальные — строчные кириллические: «Cистема», но и «Pном».</summary>
    public bool HasOnlyLatinInitial =>
        LatinCount == 1 && _letters[0] is { IsLatin: true, IsUppercase: true }
        && _letters.TrueForAll(letter => letter.IsLatin || !letter.IsUppercase);

    /// <summary>
    /// Слово похоже на обозначение величины с индексом: после латинской заглавной буквы идёт обычное сокращение
    /// («Pном») или в слове нет ни одной гласной («Pвх»).
    /// </summary>
    public bool LooksLikeQuantity
    {
        get
        {
            if (!HasOnlyLatinInitial)
            {
                return false;
            }

            var index = string.Concat(_letters.Skip(1).Select(GetText)).Normalize(NormalizationForm.FormC);
            return IndexNames.Contains(index) || !(StartsWithVowel || HasVowel(index));
        }
    }

    /// <summary>Две буквы: латинская гласная и кириллическая согласная («Oн», но и «Iн» — номинальный ток).</summary>
    public bool IsShortWithLatinVowel =>
        _letters.Count == 2 && HasOnlyLatinInitial && StartsWithVowel && !HasVowel(GetText(_letters[1]));

    /// <summary>
    /// Латинская часть целиком стоит перед кириллической или после неё: «YouTubeр», «SMSка». Так пишут окончания
    /// иностранных названий и сокращений.
    /// </summary>
    public bool IsLatinWordWithEnding => _latinBlockCount == 1 && LatinCount >= 2 && _letters[0].IsLatin;

    private bool StartsWithVowel => HomoglyphTable.GetLatinBase(GetText(_letters[0])) is 'a' or 'e' or 'i' or 'o';

    /// <summary>Бит латинской буквы, например «i», для множества <see cref="LatinLetters"/>.</summary>
    public static int GetLetterBit(char latinLetter) =>
        char.IsAsciiLetterLower(latinLetter) ? 1 << (latinLetter - 'a') : 0;

    /// <summary>Биты латинских букв слова.</summary>
    public static int GetLetterBits(AnalysisContext context, Word word)
    {
        ArgumentNullException.ThrowIfNull(context);

        var letters = new List<WordLetter>(word.LetterCount);
        WordReader.Read(context, word.Span.Start, letters);
        var bits = 0;
        foreach (var letter in letters)
        {
            bits |= GetLetterBit(context.Text, letter.Span);
        }

        return bits;
    }

    private static int GetLetterBit(string text, TextSpan letter) =>
        GetLetterBit(HomoglyphTable.GetLatinBase(text.Substring(letter.Start, letter.Length)));

    private string GetText(WordLetter letter) => _text.Substring(letter.Span.Start, letter.Span.Length);

    private static bool HasVowel(string letters) => letters.AsSpan().IndexOfAny(CyrillicVowels) >= 0;
}
