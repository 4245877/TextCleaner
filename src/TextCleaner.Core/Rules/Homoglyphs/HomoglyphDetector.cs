using System.Buffers;
using System.Globalization;
using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Rules.UnicodeNormalization;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>
/// Находит слова, в которых смешаны латинские и кириллические буквы одинакового начертания, и решает, можно ли
/// однозначно исправить их на кириллические. Правила описаны в docs/UNICODE-RULES.md (раздел «Смешение алфавитов»).
/// </summary>
/// <remarks>
/// <para>
/// Замечание <see cref="LatinInCyrillic"/> создаётся, только когда замена однозначна: стандартный профиль исправляет
/// ровно те буквы, о которых оно сообщает. Во всех остальных случаях слово сохраняется, а замечание объясняет причину.
/// </para>
/// <para>
/// Решение опирается на то, что обработка не меняет: состав букв слова, числа и символы рядом, украинские буквы
/// строки и текста. Поэтому после исправления оставшиеся слова оцениваются так же, и повторная обработка ничего
/// не меняет. Подтверждением для спорных слов служат только слова вне защищённых фрагментов: они исправляются
/// вместе со спорными.
/// </para>
/// </remarks>
internal sealed class HomoglyphDetector : IIssueDetector
{
    /// <summary>Латинская буква вместо кириллической; замена однозначна.</summary>
    public static readonly AnalysisRule LatinInCyrillic =
        new("homoglyph.latin-in-cyrillic", IssueCategory.MixedScripts, "Латинская буква в кириллическом слове");

    /// <summary>Слово из букв разных алфавитов, которое нельзя исправить однозначно.</summary>
    public static readonly AnalysisRule AmbiguousWord =
        new("homoglyph.ambiguous-word", IssueCategory.MixedScripts, "Неоднозначное смешение алфавитов");

    /// <summary>Кириллическая буква в латинском слове (только диагностика).</summary>
    public static readonly AnalysisRule CyrillicInLatin =
        new("homoglyph.cyrillic-in-latin", IssueCategory.MixedScripts, "Кириллическая буква в латинском слове");

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } = [LatinInCyrillic, AmbiguousWord, CyrillicInLatin];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        // Буквы сравниваются в канонической форме; без нормализации .NET сравнение невозможно.
        if (NormalizationChecker.IsAvailable)
        {
            new Pass(context, issues).Run();
        }
    }

    /// <summary>Проверка одного текста: строки рассматриваются по очереди, строка — ближайший контекст слова.</summary>
    private sealed class Pass(AnalysisContext context, IssueCollector issues)
    {
        private const int CancellationCheckInterval = 1 << 12;

        /// <summary>
        /// Символы, которые связывают соседние буквы в идентификатор, формулу, путь или адрес. Знак «≠» нужен наравне
        /// с «=»: нормализация NFC соединяет «=» и U+0338, и решение не должно от этого измениться.
        /// </summary>
        private static readonly SearchValues<char> IdentifierSymbols = SearchValues.Create("@#$%&/\\=\u2260+^~");

        /// <summary>Знаки отношений (=, ≈, ≡, ≤, ≥, ∈ и их отрицания), ∑, ∏, √, ∫: рядом с ними буквы обозначают величины.</summary>
        private static readonly SearchValues<char> FormulaSymbols = SearchValues.Create(
            "=\u2260\u2248\u2249\u2261\u2262\u2264\u2270\u2265\u2271\u2208\u2209\u2211\u220F\u221A\u222B");

        /// <summary>Отдельные латинские буквы, похожие на украинские и русские однобуквенные слова: а, с, і, о, у.</summary>
        private static readonly SearchValues<char> SingleLetterWords = SearchValues.Create("acioy");

        /// <summary>Что стоит рядом с отдельной буквой.</summary>
        private enum Neighbor
        {
            /// <summary>Символ, рядом с которым буква не бывает словом: «i)», «i = 1», «i — номер».</summary>
            Symbol,

            /// <summary>Край строки или колонки.</summary>
            Edge,

            /// <summary>Число.</summary>
            Number,

            /// <summary>Отдельная латинская буква, которая не бывает кириллическим словом.</summary>
            LatinLetter,

            /// <summary>Латинское слово.</summary>
            LatinWord,

            /// <summary>Слово с кириллическими буквами.</summary>
            CyrillicWord,
        }

        private readonly List<Word> _words = [];
        private readonly List<(MixedWord Word, string? Obstacle)> _mixedWords = [];
        private LetterTraits _line;
        private bool? _isFormulaLine;
        private LetterTraits? _text;

        public void Run()
        {
            for (var index = 0; index < context.Lines.LineCount; index++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                AnalyzeLine(context.Lines.GetLineContent(index));
            }
        }

        private void AnalyzeLine(TextSpan line)
        {
            _line = ReadWords(line);
            if ((_line & LetterTraits.Latin) == 0 || (_line & LetterTraits.Cyrillic) == 0)
            {
                return;
            }

            // Латинские буквы, подмена которых в этой строке установлена по другим словам.
            var confirmedLetters = 0;
            _isFormulaLine = null;
            _mixedWords.Clear();
            foreach (var candidate in _words)
            {
                if (!candidate.IsMixed)
                {
                    continue;
                }

                var word = new MixedWord(context, candidate);
                var obstacle = FindObstacle(word);
                _mixedWords.Add((word, obstacle));
                if (obstacle is null && !NeedsConfirmation(word) && context.FindProtectedSpan(word.Span) is null)
                {
                    confirmedLetters |= word.LatinLetters;
                }
            }

            foreach (var (word, obstacle) in _mixedWords)
            {
                ReportMixedWord(word, obstacle, confirmedLetters);
            }

            for (var index = 0; index < _words.Count; index++)
            {
                if (_words[index].IsLatinLookalike)
                {
                    AnalyzeLatinWord(line, index, confirmedLetters);
                }
            }
        }

        private LetterTraits ReadWords(TextSpan span)
        {
            _words.Clear();
            var traits = LetterTraits.None;
            for (var offset = span.Start; offset < span.End;)
            {
                var word = WordReader.Read(context, offset);
                if (word.LetterCount == 0)
                {
                    offset++;
                    continue;
                }

                _words.Add(word);
                traits |= word.Traits;
                offset = word.Span.End;
                if (_words.Count % CancellationCheckInterval == 0)
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                }
            }

            return traits;
        }

        /// <summary>Причина, по которой слово нельзя исправить автоматически, или <see langword="null"/>.</summary>
        private string? FindObstacle(MixedWord word)
        {
            if ((word.Word.Traits & (LetterTraits.LatinOnly | LetterTraits.OtherScript)) != 0)
            {
                return "в слове есть буквы, которым не соответствует ни одна кириллическая";
            }

            if (IsPartOfIdentifier(word.Span))
            {
                return "слово похоже на часть идентификатора, формулы или адреса";
            }

            if (word.HasIrregularCase || word.StartsWithLatinAbbreviation
                || (word.CyrillicOnlyCount == 0 && (word.IsAllCaps || word.LatinCount > word.CyrillicCount)))
            {
                return "слово похоже на сокращение или иностранное название";
            }

            if (word.LooksLikeQuantity || (word.HasOnlyLatinInitial && IsNextToFormulaSymbol(word.Span)))
            {
                return "слово похоже на обозначение величины";
            }

            return word.HasLatinI && !IsUkrainian(word.Word.Traits)
                ? "недостаточно признаков украинского текста, чтобы заменить «i»"
                : null;
        }

        /// <summary>
        /// Букв самого слова недостаточно, чтобы отличить подмену от иностранной основы, сокращения или обозначения:
        /// слово исправляется, только если подмена тех же букв установлена по другим словам строки.
        /// </summary>
        private bool NeedsConfirmation(MixedWord word)
        {
            // Слово целиком из похожих букв («усi») само по себе не показывает, что оно кириллическое:
            // нужны перевес кириллицы в слове и несомненно кириллические буквы в строке.
            var isUnclear = word.CyrillicOnlyCount == 0
                && (word.LatinCount == word.CyrillicCount || (_line & LetterTraits.CyrillicOnly) == 0);
            return isUnclear
                || (word.CyrillicOnlyCount == 1 && word.LatinCount > word.CyrillicCount)
                || word.HasLatinStem
                || word.IsShortWithLatinVowel
                || (word.IsAllCaps && word.Letters.Count == 2);
        }

        private void ReportMixedWord(MixedWord word, string? obstacle, int confirmedLetters)
        {
            if (obstacle is null && NeedsConfirmation(word) && (word.LatinLetters & ~confirmedLetters) != 0)
            {
                obstacle = "по одному слову нельзя отличить подмену букв от иностранного слова или сокращения";
            }

            if (obstacle is null)
            {
                var display = GetDisplay(word.Span);
                foreach (var letter in word.Letters)
                {
                    if (letter.IsLatin)
                    {
                        ReportLatinLetter(letter.Span, $"в слове «{display}»");
                    }
                }

                return;
            }

            var isLatinWord = (word.Word.Traits & (LetterTraits.LatinOnly | LetterTraits.OtherScript)) == LetterTraits.LatinOnly
                && word.CyrillicOnlyCount == 0 && word.CyrillicCount <= word.LatinCount;
            if (isLatinWord)
            {
                ReportCyrillicLetters(word);
            }
            else
            {
                ReportAmbiguousWord(word, obstacle);
            }
        }

        private void ReportLatinLetter(TextSpan span, string place)
        {
            var letter = context.Text.Substring(span.Start, span.Length);
            var replacement = HomoglyphTable.ToCyrillic(letter)!;
            issues.AddFragment(LatinInCyrillic, IssueSeverity.Warning, span, context.GetCodePoints(span),
                $"Латинская буква «{letter}» {place}: выглядит как кириллическая «{replacement}», "
                + "но мешает поиску, сравнению и проверке правописания.",
                $"Замена: {FormatCodePoints(replacement)} ({replacement})");
        }

        private void ReportAmbiguousWord(MixedWord word, string obstacle)
        {
            // Иностранное название или сокращение с кириллическим окончанием («YouTubeр», «SMSка») — обычная запись.
            var isOrdinary = (word.Word.Traits & LetterTraits.LatinOnly) != 0 && word.IsLatinWordWithEnding;
            AddWord(AmbiguousWord, isOrdinary ? IssueSeverity.Information : IssueSeverity.Warning, word.Span,
                $"В слове «{GetDisplay(word.Span)}» смешаны латинские и кириллические буквы. "
                + "Автоматически слово не исправляется: замена неоднозначна.",
                "Причина: " + obstacle);
        }

        private void ReportCyrillicLetters(MixedWord word)
        {
            var display = GetDisplay(word.Span);
            foreach (var letter in word.Letters)
            {
                if (!letter.IsLatin)
                {
                    issues.AddFragment(CyrillicInLatin, IssueSeverity.Warning, letter.Span, context.GetCodePoints(letter.Span),
                        $"Кириллическая буква «{GetDisplay(letter.Span)}» в латинском "
                        + $"слове «{display}»: выглядит как латинская, но мешает поиску и сравнению. "
                        + "Автоматически не исправляется.");
                }
            }
        }

        /// <summary>
        /// Проверяет слово из одних латинских букв, похожих на кириллические. Отдельная буква между кириллическими
        /// словами — почти всегда однобуквенное слово: «i» — украинский союз, а для «a», «c», «o», «y» нужно
        /// подтверждение в той же строке. Более длинные слова могут быть иностранными и не исправляются.
        /// </summary>
        private void AnalyzeLatinWord(TextSpan line, int index, int confirmedLetters)
        {
            var word = _words[index];
            if (word.LetterCount == 1)
            {
                AnalyzeLatinLetter(line, index, confirmedLetters);
                return;
            }

            if (confirmedLetters != 0 && (word.Traits & LetterTraits.Lowercase) != 0
                && (MixedWord.GetLetterBits(context, word) & ~confirmedLetters) == 0
                && context.FindProtectedSpan(word.Span) is null)
            {
                AddWord(AmbiguousWord, IssueSeverity.Warning, word.Span,
                    $"Слово «{GetDisplay(word.Span)}» состоит из латинских букв, похожих на кириллические. "
                    + "Возможно, слово кириллическое: в соседних словах такие буквы подменены.",
                    "Причина: слово может быть и иностранным");
            }
        }

        private void AnalyzeLatinLetter(TextSpan line, int index, int confirmedLetters)
        {
            var span = _words[index].Span;
            var letter = context.Text[span.Start];
            if (span.Length != 1 || !SingleLetterWords.Contains(letter)
                || !(letter == 'i' ? IsUkrainian(LetterTraits.None) : (MixedWord.GetLetterBit(letter) & confirmedLetters) != 0))
            {
                return;
            }

            var previous = FindNeighbor(line, index, isPrevious: true);
            var next = FindNeighbor(line, index, isPrevious: false);
            if (previous == Neighbor.Symbol || next == Neighbor.Symbol)
            {
                return;
            }

            var isWord = next is Neighbor.CyrillicWord or Neighbor.LatinWord
                && previous is Neighbor.CyrillicWord or Neighbor.LatinWord or Neighbor.Edge
                && (next == Neighbor.CyrillicWord || previous == Neighbor.CyrillicWord)
                && !IsInFormula(line, index);
            if (isWord)
            {
                ReportLatinLetter(span, "среди кириллических слов");
            }
            else
            {
                AddWord(AmbiguousWord, IssueSeverity.Warning, span,
                    $"Отдельная латинская буква «{letter}» в кириллическом тексте: возможно, это кириллическая "
                    + $"«{HomoglyphTable.ToCyrillic(letter.ToString())}».",
                    "Причина: буква может быть обозначением или переменной");
            }
        }

        /// <summary>
        /// Определяет, что стоит рядом с отдельной буквой. Вплотную к букве допускается только пробел или край строки,
        /// слева — ещё открывающая скобка или кавычка; слева за пробелом могут идти знаки препинания: «так, i».
        /// </summary>
        private Neighbor FindNeighbor(TextSpan line, int index, bool isPrevious)
        {
            var offset = isPrevious ? _words[index].Span.Start : _words[index].Span.End;
            var isAdjacent = true;
            while (offset != (isPrevious ? line.Start : line.End))
            {
                if (isPrevious ? index > 0 && offset == _words[index - 1].Span.End
                    : index + 1 < _words.Count && offset == _words[index + 1].Span.Start)
                {
                    return isAdjacent ? Neighbor.Symbol : GetNeighbor(_words[isPrevious ? index - 1 : index + 1]);
                }

                var position = isPrevious ? context.StartOfCodePointBefore(offset) : offset;
                var codePoint = context.CodePointAt(position);
                offset = isPrevious ? position : position + (codePoint > 0xFFFF ? 2 : 1);
                if (codePoint == '\t')
                {
                    return Neighbor.Edge;
                }

                var characterClass = AnalysisContext.ClassOf(codePoint);
                if (AnalysisContext.IsIgnorable(characterClass))
                {
                    continue;
                }

                var isAllowed = IsSpace(characterClass)
                    || (IsOpening(codePoint) && (isPrevious || !isAdjacent))
                    || (IsSentencePunctuation(codePoint) && isPrevious && !isAdjacent);
                if (!isAllowed)
                {
                    return IsNumber(codePoint) && !isAdjacent ? Neighbor.Number : Neighbor.Symbol;
                }

                isAdjacent = false;
            }

            return Neighbor.Edge;
        }

        /// <summary>
        /// Вид соседнего слова. Отдельные латинские буквы, которые очистка может исправить, считаются кириллическими
        /// словами, чтобы решение не зависело от того, исправлены ли они.
        /// </summary>
        private Neighbor GetNeighbor(Word word)
        {
            if ((word.Traits & LetterTraits.Cyrillic) != 0
                || (word.Span.Length == 1 && SingleLetterWords.Contains(context.Text[word.Span.Start])))
            {
                return Neighbor.CyrillicWord;
            }

            return word.LetterCount == 1 ? Neighbor.LatinLetter : Neighbor.LatinWord;
        }

        /// <summary>
        /// Признаки формулы в строке: знак отношения, отдельная латинская буква, которая не бывает кириллическим словом
        /// (n, j, x), или число сразу после следующего слова («для i від 1»).
        /// </summary>
        private bool IsInFormula(TextSpan line, int index)
        {
            var text = context.Text;
            _isFormulaLine ??= text.AsSpan(line.Start, line.Length).IndexOfAny(FormulaSymbols) >= 0
                || _words.Exists(word => word.Span.Length == 1 && char.IsAsciiLetterLower(text[word.Span.Start])
                    && !SingleLetterWords.Contains(text[word.Span.Start])
                    && !IsAttached(context.FindCodePointBefore(word.Span.Start, AnalysisContext.IsIgnorable))
                    && !IsAttached(context.FindCodePointAfter(word.Span.End, AnalysisContext.IsIgnorable)));

            return _isFormulaLine.Value || IsNumber(context.FindCodePointAfter(_words[index + 1].Span.End, IsSpaceOrIgnorable));
        }

        /// <summary>
        /// Слово вплотную связано с цифрой, знаком подчёркивания, символом или — через точку и двоеточие — с другим
        /// словом: это часть идентификатора, формулы, адреса или имени файла.
        /// </summary>
        private bool IsPartOfIdentifier(TextSpan span)
        {
            var before = FindVisibleBefore(span.Start);
            if (before >= 0)
            {
                var codePoint = context.CodePointAt(before);
                if (codePoint is '<' or '\u226E' || IsIdentifierSymbol(codePoint)
                    || (codePoint is '.' or ':' && IsIdentifierPart(context.CodePointAt(FindVisibleBefore(before)))))
                {
                    return true;
                }
            }

            var after = FindVisibleAfter(span.End);
            var next = context.CodePointAt(after);
            return next is '>' or '\u226F' || IsIdentifierSymbol(next)
                || (next is '.' or ':' && IsIdentifierPart(context.CodePointAt(FindVisibleAfter(after + 1))));
        }

        private bool IsNextToFormulaSymbol(TextSpan span) =>
            IsIn(FormulaSymbols, context.FindCodePointBefore(span.Start, IsSpaceOrIgnorable))
            || IsIn(FormulaSymbols, context.FindCodePointAfter(span.End, IsSpaceOrIgnorable));

        /// <summary>
        /// Украинский контекст: буквы і, ї, є, ґ и отсутствие букв других кириллических алфавитов (ы, э, ъ, ё) —
        /// в самом слове, иначе в строке, иначе во всём тексте.
        /// </summary>
        private bool IsUkrainian(LetterTraits word)
        {
            _text ??= ReadTextTraits();
            foreach (var level in (ReadOnlySpan<LetterTraits>)[word, _line, _text.Value])
            {
                if ((level & LetterTraits.NotUkrainian) != 0)
                {
                    return false;
                }

                if ((level & LetterTraits.Ukrainian) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Признаки букв всего текста. Если в тексте нет ни украинских, ни русских отличительных букв, украинским
        /// его делают хотя бы два разных слова с латинской «i» внутри: «цiна», «якiсть».
        /// </summary>
        private LetterTraits ReadTextTraits()
        {
            const LetterTraits Distinctive = LetterTraits.Ukrainian | LetterTraits.NotUkrainian;

            var text = context.Text;
            var traits = LetterTraits.None;
            string? firstWord = null;
            var hasSecondWord = false;
            var untilCancellationCheck = CancellationCheckInterval;
            for (var offset = 0; offset < text.Length;)
            {
                if (--untilCancellationCheck == 0)
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    untilCancellationCheck = CancellationCheckInterval;
                }

                var word = WordReader.Read(context, offset);
                offset = word.LetterCount == 0 ? offset + 1 : word.Span.End;
                traits |= word.Traits;
                if ((traits & LetterTraits.NotUkrainian) != 0)
                {
                    break;
                }

                if (!hasSecondWord && word.IsMixed && (traits & Distinctive) == 0
                    && (word.Traits & LetterTraits.CyrillicOnly) != 0
                    && (word.Traits & (LetterTraits.LatinOnly | LetterTraits.OtherScript)) == 0
                    && new MixedWord(context, word).HasInnerLatinI)
                {
                    var current = text.Substring(word.Span.Start, word.Span.Length).Normalize(NormalizationForm.FormC);
                    hasSecondWord = firstWord is not null && !string.Equals(firstWord, current, StringComparison.OrdinalIgnoreCase);
                    firstWord ??= current;
                }
            }

            return hasSecondWord && (traits & Distinctive) == 0 ? traits | LetterTraits.Ukrainian : traits;
        }

        private void AddWord(AnalysisRule rule, IssueSeverity severity, TextSpan span, string description, string details) =>
            issues.AddFragment(rule, severity, span, context.GetCodePoints(span), description, details);

        /// <summary>Слово или буква для показа в описании: невидимые символы — подписями, длинное слово — сокращённо.</summary>
        private string GetDisplay(TextSpan span)
        {
            // Каждая кодовая точка занимает не больше двух кодовых единиц; лишняя нужна, чтобы поставить многоточие.
            var length = Math.Min(span.Length, 2 * (CodePointFormatter.MaxDisplayedItems + 1));
            return CodePointFormatter.ToSafeDisplay(context.GetCodePoints(new TextSpan(span.Start, length)), context.Data);
        }

        private static string FormatCodePoints(string text) =>
            CodePointFormatter.FormatSequence([.. text.EnumerateRunes().Select(rune => rune.Value)]);

        /// <summary>Начало видимого символа перед смещением без учёта комбинируемых знаков или -1.</summary>
        private int FindVisibleBefore(int offset)
        {
            do
            {
                offset = context.StartOfCodePointBefore(offset);
            }
            while (offset >= 0 && IsSkipped(context.CodePointAt(offset)));

            return offset;

            static bool IsSkipped(int codePoint) =>
                AnalysisContext.ClassOf(codePoint) is var characterClass
                && (characterClass == CharacterClass.CombiningMark || AnalysisContext.IsIgnorable(characterClass));
        }

        /// <summary>Начало видимого символа со смещения или длина текста.</summary>
        private int FindVisibleAfter(int offset)
        {
            while (offset < context.Text.Length
                && context.CodePointAt(offset) is var codePoint
                && AnalysisContext.IsIgnorable(AnalysisContext.ClassOf(codePoint)))
            {
                offset += codePoint > 0xFFFF ? 2 : 1;
            }

            return offset;
        }

        private static bool IsIdentifierSymbol(int codePoint) =>
            IsIn(IdentifierSymbols, codePoint) || IsNumber(codePoint)
            || (codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint) == UnicodeCategory.ConnectorPunctuation);

        private static bool IsIdentifierPart(int codePoint) => AnalysisContext.IsLetter(codePoint) || IsIdentifierSymbol(codePoint);

        private static bool IsNumber(int codePoint) =>
            codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.DecimalDigitNumber
                or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

        /// <summary>Дефис, тире или апостроф вплотную к отдельной букве: «x-промені», «don't».</summary>
        private static bool IsAttached(int codePoint) =>
            codePoint is '\'' or '\u2019' or HomoglyphTable.ModifierApostrophe
            || (codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint) == UnicodeCategory.DashPunctuation);

        /// <summary>Пробел между словами; табуляция разделяет не слова, а колонки.</summary>
        private static bool IsSpace(CharacterClass characterClass) =>
            characterClass is CharacterClass.Space or CharacterClass.SpecialSpace;

        private static bool IsSpaceOrIgnorable(CharacterClass characterClass) =>
            IsSpace(characterClass) || AnalysisContext.IsIgnorable(characterClass);

        private static bool IsOpening(int codePoint) =>
            codePoint is '"' or '\''
            || (codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint)
                is UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation);

        /// <summary>Знаки препинания после слова; U+037E при нормализации NFC становится точкой с запятой.</summary>
        private static bool IsSentencePunctuation(int codePoint) =>
            codePoint is '.' or ',' or ';' or '\u037E' or ':' or '!' or '?' or '\u2026'
            || (codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint)
                is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.DashPunctuation);

        private static bool IsIn(SearchValues<char> values, int codePoint) =>
            codePoint is >= 0 and <= 0xFFFF && values.Contains((char)codePoint);
    }
}
