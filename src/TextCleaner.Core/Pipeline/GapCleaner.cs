using System.Buffers;
using System.Globalization;
using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Rules.InvisibleCharacters;
using TextCleaner.Core.Rules.Whitespace;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Pipeline;

/// <summary>
/// Правки промежутков между видимыми символами: пробелов, пробелов нулевой ширины (U+200B)
/// и мягких переносов (U+00AD). Правила описаны в docs/UNICODE-RULES.md (раздел «Очистка текста»).
/// </summary>
/// <remarks>
/// <para>
/// Промежуток — непрерывная серия символов: пробел, табуляция, U+00A0, U+202F, U+2000–U+200A, U+200B, U+00AD.
/// Решение принимается для промежутка целиком: по его составу и по соседним символам до и после него.
/// Так учитываются взаимные влияния правил: например, после удаления U+200B между двумя пробелами
/// остаётся один пробел, а не два.
/// </para>
/// <para>
/// Соседи промежутка — символы не из этого набора, и правила очистки их не удаляют (нормализация NFC
/// заменяет их, сохраняя общую категорию и письменность). Поэтому при повторной обработке те же промежутки
/// оказываются в том же окружении и не меняются: обработка идемпотентна.
/// </para>
/// </remarks>
internal sealed class GapCleaner
{
    private const int CancellationCheckInterval = 1 << 12;

    /// <summary>Наибольшее число кодовых точек, просматриваемых при поиске основы перед комбинируемыми знаками.</summary>
    private const int LookupLimit = 32;

    private static readonly SearchValues<char> GapCharacters = SearchValues.Create(
        " \t\u00A0\u202F\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u200B\u00AD");

    /// <summary>
    /// Знаки, после которых пробел отделяет обычное слово: конец предложения, запятая, закрывающие скобки и кавычки.
    /// Греческий вопросительный знак U+037E при нормализации NFC становится точкой с запятой и считается ею:
    /// иначе решение изменилось бы при повторной обработке.
    /// </summary>
    private static readonly SearchValues<char> WordEndPunctuation = SearchValues.Create(".,;:!?\u2026)]}\u00BB\u201D\u2019\"'\u037E");

    /// <summary>Знаки, перед которыми пробел отделяет обычное слово: открывающие скобки и кавычки.</summary>
    private static readonly SearchValues<char> WordStartPunctuation = SearchValues.Create("([{\u00AB\u201E\u201C\u2018\"'");

    private readonly string _text;
    private readonly IReadOnlyList<ProtectedSpan> _protectedSpans;
    private readonly UnicodeReferenceData _data;
    private readonly bool _isStandard;
    private readonly int[] _ordinaryScripts;
    private readonly List<PlannedEdit> _edits = [];

    private GapCleaner(string text, IReadOnlyList<ProtectedSpan> protectedSpans, UnicodeReferenceData data, bool isStandard)
    {
        _text = text;
        _protectedSpans = protectedSpans;
        _data = data;
        _isStandard = isStandard;
        _ordinaryScripts = [data.GetScriptId("Latin"), data.GetScriptId("Cyrillic"), data.GetScriptId("Greek")];
    }

    /// <summary>
    /// Находит правки промежутков. Безопасный профиль удаляет только U+200B рядом с обычным пробелом;
    /// стандартный — также остальные U+200B и U+00AD, которые можно удалить без склеивания слов,
    /// и нормализует пробелы.
    /// </summary>
    /// <returns>Правки, упорядоченные по положению; правки не пересекаются.</returns>
    public static List<PlannedEdit> FindEdits(
        string text,
        IReadOnlyList<ProtectedSpan> protectedSpans,
        UnicodeReferenceData data,
        bool isStandard,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(protectedSpans);
        ArgumentNullException.ThrowIfNull(data);

        var cleaner = new GapCleaner(text, protectedSpans, data, isStandard);
        var untilCancellationCheck = CancellationCheckInterval;
        for (var position = 0; position < text.Length;)
        {
            var found = text.AsSpan(position).IndexOfAny(GapCharacters);
            if (found < 0)
            {
                break;
            }

            var start = position + found;
            var end = start + 1;
            while (end < text.Length && GapCharacters.Contains(text[end]))
            {
                end++;
            }

            position = end;

            // Одиночный пробел не в конце строки — самый частый случай: он никогда не меняется.
            if (end - start == 1 && text[start] == ' ' && !cleaner.IsLineEnd(end))
            {
                continue;
            }

            if (--untilCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            cleaner.CleanGap(start, end);
        }

        return cleaner._edits;
    }

    /// <summary>Символ промежутка: пробел, табуляция, U+00A0, U+202F, U+2000–U+200A, U+200B или U+00AD.</summary>
    public static bool IsGapCharacter(char character) => GapCharacters.Contains(character);

    private void CleanGap(int start, int end)
    {
        var gap = TextSpan.FromBounds(start, end);
        if (ProtectedSpanLookup.Overlaps(_protectedSpans, gap))
        {
            return;
        }

        var spaceCount = 0;
        var asciiSpaceCount = 0;
        var hasTab = false;
        var hasZeroWidthSpace = false;
        var softHyphenCount = 0;
        for (var index = start; index < end; index++)
        {
            switch (_text[index])
            {
                case '\u200B':
                    hasZeroWidthSpace = true;
                    break;
                case '\u00AD':
                    softHyphenCount++;
                    break;
                case ' ':
                    asciiSpaceCount++;
                    spaceCount++;
                    break;
                case '\t':
                    hasTab = true;
                    spaceCount++;
                    break;
                default:
                    spaceCount++;
                    break;
            }
        }

        if (!_isStandard && !hasZeroWidthSpace)
        {
            return;
        }

        // Промежуток из одних невидимых символов рядом с защищённым фрагментом не меняется: после удаления
        // соседний символ оказался бы вплотную к фрагменту и мог бы изменить его распознавание
        // (например, «www.» сразу после точки не считается началом адреса).
        if (spaceCount == 0 && (ProtectedSpanLookup.OverlapsOrTouches(_protectedSpans, gap) || FollowsEmailAddress(start)))
        {
            return;
        }

        var previous = CodePointBefore(start);
        var next = CodePointAt(end);
        var canRemoveInvisible = !IsRemovalBlocked(previous, next);

        // Стандартный профиль удаляет все U+200B промежутка, если рядом остаётся разделитель: пробел внутри
        // промежутка, знак препинания, перенос строки или край текста. Между двумя буквами или цифрами U+200B
        // может быть единственной границей слов, и такой символ остаётся. Символ слева берётся без комбинируемых
        // знаков: нормализация может соединить знак с основой («<» и U+0338 дают «≮»), сохраняя категорию основы.
        var removeZeroWidthSpaces = _isStandard && canRemoveInvisible
            && (spaceCount > 0 || !(IsWordCharacter(CodePointAt(StartOfBaseBefore(start, skipInvisible: false))) && IsWordCharacter(next)));
        var removeSoftHyphens = _isStandard && canRemoveInvisible && softHyphenCount == end - start
            && IsInsideOrdinaryWord(start, end);

        var keepsInvisible = false;
        for (var index = start; index < end;)
        {
            if (_text[index] == '\u200B')
            {
                var runEnd = SkipZeroWidthSpaces(index, end);
                keepsInvisible |= !IsZeroWidthSpaceRunRemoved(index, runEnd, start, end, removeZeroWidthSpaces, canRemoveInvisible);
                index = runEnd;
            }
            else
            {
                keepsInvisible |= _text[index] == '\u00AD' && !removeSoftHyphens;
                index++;
            }
        }

        // Пробелы нормализуются только в стандартном профиле и только если в промежутке не осталось невидимых
        // символов: рядом с ними назначение пробелов неясно. Табуляция — структурное форматирование (колонки).
        var spacePlan = _isStandard && !keepsInvisible && spaceCount > 0 && !hasTab
            ? PlanSpaces(start, end, spaceCount, asciiSpaceCount, previous, next)
            : SpacePlan.Untouched;

        for (var index = start; index < end;)
        {
            var character = _text[index];
            if (character == '\u200B')
            {
                var runEnd = SkipZeroWidthSpaces(index, end);
                if (IsZeroWidthSpaceRunRemoved(index, runEnd, start, end, removeZeroWidthSpaces, canRemoveInvisible))
                {
                    Remove(index, runEnd, InvisibleCharacterDetector.ZeroWidthSpace.Id);
                }

                index = runEnd;
                continue;
            }

            if (character == '\u00AD')
            {
                if (removeSoftHyphens)
                {
                    Remove(index, index + 1, InvisibleCharacterDetector.SoftHyphen.Id);
                }
            }
            else if (spacePlan.OthersRuleId is not null)
            {
                if (index != spacePlan.KeepIndex)
                {
                    Remove(index, index + 1, spacePlan.OthersRuleId);
                }
                else if (spacePlan.ReplaceKept)
                {
                    _edits.Add(new PlannedEdit(new TextSpan(index, 1), " ", GetReplacementRuleId(character)));
                }
            }

            index++;
        }
    }

    /// <summary>
    /// Решает, что делать с пробелами промежутка: в конце строки — удалить, внутри строки — сократить до одного
    /// и заменить особый пробел обычным, если пробел разделяет обычные слова. Отступ в начале строки не меняется.
    /// </summary>
    private SpacePlan PlanSpaces(int start, int end, int spaceCount, int asciiSpaceCount, int previous, int next)
    {
        var atLineStart = start == 0 || IsLineBreak(_text[start - 1]);
        if (IsLineEnd(end))
        {
            // Строка из одних пробелов между CR и LF: без пробелов два переноса CR и LF слились бы в один CRLF.
            if (previous == '\r' && next == '\n')
            {
                return SpacePlan.Untouched;
            }

            // Два и более пробела в конце непустой строки перед непустой строкой — разрыв строки Markdown.
            if (!atLineStart && asciiSpaceCount == spaceCount && spaceCount >= 2 && IsFollowedByNonBlankLine(end))
            {
                return SpacePlan.Untouched;
            }

            return new SpacePlan(-1, false, WhitespaceDetector.Trailing.Id);
        }

        if (atLineStart)
        {
            return SpacePlan.Untouched;
        }

        var plain = IsPlainContext(start, end);
        int keep;
        var replaceKept = false;
        if (plain)
        {
            keep = IndexOfSpace(start, end, special: false);
            if (keep < 0)
            {
                keep = IndexOfSpace(start, end, special: true);
                replaceKept = true;
            }
        }
        else
        {
            // Значимый особый пробел (например, неразрывный между числом и единицей измерения) сохраняется.
            keep = IndexOfSpace(start, end, special: true);
            if (keep < 0)
            {
                keep = IndexOfSpace(start, end, special: false);
            }
        }

        return spaceCount == 1 && !replaceKept
            ? SpacePlan.Untouched
            : new SpacePlan(keep, replaceKept, WhitespaceDetector.RepeatedSpaces.Id);
    }

    /// <summary>
    /// Пробел разделяет обычные слова: слева буква латиницы, кириллицы или греческого письма либо знак конца
    /// слова, справа — такая буква либо открывающая скобка или кавычка. Не относятся к простому тексту числа
    /// («15 км», «1 000»), тире, символы, однобуквенные предлоги и союзы («у місті»), инициалы и сокращения
    /// («Т. Г. Шевченко», «і т. д.»).
    /// </summary>
    private bool IsPlainContext(int start, int end)
    {
        var previousOffset = StartOfBaseBefore(start, skipInvisible: false);
        if (previousOffset < 0)
        {
            return false;
        }

        var previous = CodePointAt(previousOffset);
        var next = CodePointAt(end);
        var previousIsLetter = IsOrdinaryLetter(previous);
        var nextIsLetter = IsOrdinaryLetter(next);
        if (!(previousIsLetter || IsIn(WordEndPunctuation, previous)) || !(nextIsLetter || IsIn(WordStartPunctuation, next)))
        {
            return false;
        }

        if (previousIsLetter && IsSingleLetterWord(previousOffset))
        {
            return false;
        }

        if (previous == '.')
        {
            var letter = StartOfBaseBefore(previousOffset, skipInvisible: true);
            if (letter >= 0 && IsOrdinaryLetter(CodePointAt(letter)) && IsSingleLetterWord(letter))
            {
                return false;
            }
        }

        return !(nextIsLetter && Rune.IsUpper(new Rune(next)) && IsFollowedByPeriod(end));
    }

    /// <summary>
    /// Перед смещением — адрес электронной почты и, возможно, точки или дефисы после него (в адрес они не входят).
    /// После удаления невидимого символа домен продолжился бы за них: «a@b.com-» и следующая буква дают
    /// «a@b.com-x», и адрес перестал бы распознаваться.
    /// </summary>
    private bool FollowsEmailAddress(int offset)
    {
        var end = offset;
        while (end > 0 && _text[end - 1] is '.' or '-')
        {
            end--;
        }

        return ProtectedSpanLookup.EndsAt(_protectedSpans, end, ProtectedSpanKind.Email);
    }

    /// <summary>Мягкий перенос стоит внутри слова: слева и справа буквы латиницы, кириллицы или греческого письма.</summary>
    private bool IsInsideOrdinaryWord(int start, int end)
    {
        var before = StartOfBaseBefore(start, skipInvisible: false);
        return before >= 0 && IsOrdinaryLetter(CodePointAt(before)) && IsOrdinaryLetter(CodePointAt(end));
    }

    /// <summary>
    /// Удаление невидимых символов промежутка запрещено, если оно может изменить видимый текст или его строение:
    /// соседи соединились бы в одну графему (комбинируемый знак, флаг из региональных индикаторов, модификатор
    /// эмодзи, слог хангыля, CR и LF), сосед — другой невидимый или управляющий символ, обратная кавычка
    /// или тильда (разметка кода Markdown).
    /// </summary>
    private bool IsRemovalBlocked(int previous, int next) =>
        IsInvisible(previous) || IsInvisible(next)
        || previous is '`' or '~' || next is '`' or '~'
        || (previous == '\r' && next == '\n')
        || IsAttachedToPrevious(next)
        || (previous >= 0 && _data.HasProperty(previous, UnicodeProperty.PrependedConcatenationMark));

    private bool IsAttachedToPrevious(int codePoint) =>
        codePoint >= 0
        && (AnalysisContext.ClassOf(codePoint) == CharacterClass.CombiningMark
            || codePoint is (>= 0x1161 and <= 0x11FF) or (>= 0xD7B0 and <= 0xD7FF) or (>= 0x1F1E6 and <= 0x1F1FF)
            || _data.HasProperty(codePoint, UnicodeProperty.EmojiModifier));

    private static bool IsInvisible(int codePoint) =>
        codePoint >= 0 && AnalysisContext.ClassOf(codePoint) is CharacterClass.Control or CharacterClass.BidiControl
            or CharacterClass.VariationSelector or CharacterClass.Tag or CharacterClass.DefaultIgnorable
            or CharacterClass.Format or CharacterClass.Surrogate;

    /// <summary>Буква, цифра, комбинируемый знак или соединительный знак (например, «_») — часть слова.</summary>
    private static bool IsWordCharacter(int codePoint) =>
        codePoint >= 0 && CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.UppercaseLetter
            or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber
            or UnicodeCategory.OtherNumber or UnicodeCategory.ConnectorPunctuation;

    private bool IsOrdinaryLetter(int codePoint) =>
        AnalysisContext.IsLetter(codePoint) && Array.IndexOf(_ordinaryScripts, _data.GetScriptId(codePoint)) >= 0;

    /// <summary>
    /// Буква — отдельное слово: перед ней (без учёта комбинируемых знаков и символов U+00AD и U+200B, которые
    /// очистка может удалить) нет буквы, цифры, апострофа или дефиса.
    /// </summary>
    private bool IsSingleLetterWord(int letterOffset)
    {
        var before = StartOfBaseBefore(letterOffset, skipInvisible: true);
        if (before < 0)
        {
            return true;
        }

        var codePoint = CodePointAt(before);
        return !IsWordCharacter(codePoint) && codePoint is not ('\'' or '\u2019' or '-' or '\u2010' or '\u2011');
    }

    /// <summary>За буквой, начинающейся со смещения, идёт точка (комбинируемые знаки, U+00AD и U+200B пропускаются).</summary>
    private bool IsFollowedByPeriod(int letterOffset)
    {
        var offset = letterOffset + (char.IsHighSurrogate(_text[letterOffset]) ? 2 : 1);
        for (var step = 0; step < LookupLimit && offset < _text.Length; step++)
        {
            var codePoint = CodePointAt(offset);
            if (codePoint is not ('\u00AD' or '\u200B') && AnalysisContext.ClassOf(codePoint) != CharacterClass.CombiningMark)
            {
                return codePoint == '.';
            }

            offset += codePoint > 0xFFFF ? 2 : 1;
        }

        return false;
    }

    /// <summary>
    /// После переноса строки, который начинается со смещения, идёт строка хотя бы с одним символом не из промежутка.
    /// Признак не меняется при обработке: такие символы не удаляются.
    /// </summary>
    private bool IsFollowedByNonBlankLine(int lineBreak)
    {
        if (lineBreak >= _text.Length)
        {
            return false;
        }

        var offset = lineBreak + (_text[lineBreak] == '\r' && lineBreak + 1 < _text.Length && _text[lineBreak + 1] == '\n' ? 2 : 1);
        for (; offset < _text.Length && !IsLineBreak(_text[offset]); offset++)
        {
            if (!GapCharacters.Contains(_text[offset]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Смещение кодовой точки перед <paramref name="offset"/> без учёта комбинируемых знаков (и символов U+00AD
    /// и U+200B, если <paramref name="skipInvisible"/>), или -1 в начале текста. Удаляемые очисткой символы
    /// пропускаются, чтобы решение не зависело от того, удалены ли они: иначе повторная обработка дала бы
    /// другой результат.
    /// </summary>
    private int StartOfBaseBefore(int offset, bool skipInvisible)
    {
        for (var step = 0; step < LookupLimit && offset > 0; step++)
        {
            offset -= offset >= 2 && char.IsLowSurrogate(_text[offset - 1]) && char.IsHighSurrogate(_text[offset - 2]) ? 2 : 1;
            var codePoint = CodePointAt(offset);
            if (AnalysisContext.ClassOf(codePoint) != CharacterClass.CombiningMark
                && !(skipInvisible && codePoint is '\u00AD' or '\u200B'))
            {
                return offset;
            }
        }

        return -1;
    }

    private bool IsZeroWidthSpaceRunRemoved(int runStart, int runEnd, int start, int end, bool removeAll, bool canRemove) =>
        removeAll
        || (canRemove && ((runStart > start && _text[runStart - 1] == ' ') || (runEnd < end && _text[runEnd] == ' ')));

    private int SkipZeroWidthSpaces(int index, int end)
    {
        while (index < end && _text[index] == '\u200B')
        {
            index++;
        }

        return index;
    }

    /// <summary>Первый пробел промежутка: обычный (U+0020) или особый (U+00A0, U+202F, U+2000–U+200A); -1, если нет.</summary>
    private int IndexOfSpace(int start, int end, bool special)
    {
        for (var index = start; index < end; index++)
        {
            var character = _text[index];
            if (character is not ('\u200B' or '\u00AD') && (character != ' ') == special)
            {
                return index;
            }
        }

        return -1;
    }

    private void Remove(int start, int end, string ruleId)
    {
        if (_edits.Count > 0 && _edits[^1] is { Replacement.Length: 0 } last && last.Span.End == start
            && string.Equals(last.RuleId, ruleId, StringComparison.Ordinal))
        {
            _edits[^1] = last with { Span = TextSpan.FromBounds(last.Span.Start, end) };
            return;
        }

        _edits.Add(new PlannedEdit(TextSpan.FromBounds(start, end), string.Empty, ruleId));
    }

    private static string GetReplacementRuleId(char space) => space switch
    {
        '\u00A0' => WhitespaceDetector.NoBreakSpace.Id,
        '\u202F' => WhitespaceDetector.NarrowNoBreakSpace.Id,
        _ => WhitespaceDetector.TypographicSpace.Id,
    };

    private bool IsLineEnd(int offset) => offset >= _text.Length || IsLineBreak(_text[offset]);

    private static bool IsLineBreak(char character) => character is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029';

    private static bool IsIn(SearchValues<char> values, int codePoint) => codePoint is >= 0 and <= 0xFFFF && values.Contains((char)codePoint);

    /// <summary>Кодовая точка со смещения; для непарного суррогата — значение кодовой единицы; -1 за концом текста.</summary>
    private int CodePointAt(int offset)
    {
        if ((uint)offset >= (uint)_text.Length)
        {
            return -1;
        }

        var unit = _text[offset];
        return char.IsHighSurrogate(unit) && offset + 1 < _text.Length && char.IsLowSurrogate(_text[offset + 1])
            ? char.ConvertToUtf32(unit, _text[offset + 1])
            : unit;
    }

    private int CodePointBefore(int offset)
    {
        if (offset <= 0)
        {
            return -1;
        }

        return offset >= 2 && char.IsLowSurrogate(_text[offset - 1]) && char.IsHighSurrogate(_text[offset - 2])
            ? CodePointAt(offset - 2)
            : _text[offset - 1];
    }

    /// <summary>
    /// План для пробелов промежутка: пробел <see cref="KeepIndex"/> остаётся (и заменяется обычным, если
    /// <see cref="ReplaceKept"/>), остальные удаляются по правилу <see cref="OthersRuleId"/>;
    /// <see langword="null"/> — пробелы не меняются.
    /// </summary>
    private readonly record struct SpacePlan(int KeepIndex, bool ReplaceKept, string? OthersRuleId)
    {
        public static SpacePlan Untouched => new(-1, false, null);
    }
}
