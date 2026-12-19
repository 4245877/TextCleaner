using System.Globalization;
using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Analysis.Characters;
using TextCleaner.Core.Models;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.InvisibleCharacters;

/// <summary>
/// Сообщает о невидимых символах: игнорируемых по умолчанию (Default_Ignorable_Code_Point), селекторах вариантов,
/// теговых символах и символах форматирования (категория Cf).
/// </summary>
/// <remarks>
/// Невидимый символ не всегда ошибка: ZWJ объединяет эмодзи, ZWNJ нужен персидскому письму, ZWSP разделяет слова
/// в тайском тексте, селектор варианта выбирает вид эмодзи. Поэтому уровень замечания зависит от окружения:
/// уместное использование — «Информация», остальное — «Предупреждение». Правила окружения описаны
/// в docs/UNICODE-RULES.md.
/// </remarks>
internal sealed class InvisibleCharacterDetector : IIssueDetector
{
    /// <summary>Пробел нулевой ширины U+200B.</summary>
    public static readonly AnalysisRule ZeroWidthSpace =
        new("invisible.zero-width-space", IssueCategory.InvisibleCharacters, "Пробел нулевой ширины (ZWSP)");

    /// <summary>Разъединитель нулевой ширины U+200C.</summary>
    public static readonly AnalysisRule ZeroWidthNonJoiner =
        new("invisible.zero-width-non-joiner", IssueCategory.InvisibleCharacters, "Разъединитель нулевой ширины (ZWNJ)");

    /// <summary>Соединитель нулевой ширины U+200D.</summary>
    public static readonly AnalysisRule ZeroWidthJoiner =
        new("invisible.zero-width-joiner", IssueCategory.InvisibleCharacters, "Соединитель нулевой ширины (ZWJ)");

    /// <summary>Соединитель слов U+2060.</summary>
    public static readonly AnalysisRule WordJoiner =
        new("invisible.word-joiner", IssueCategory.InvisibleCharacters, "Соединитель слов (WJ)");

    /// <summary>Метка порядка байтов U+FEFF.</summary>
    public static readonly AnalysisRule ByteOrderMark =
        new("invisible.byte-order-mark", IssueCategory.InvisibleCharacters, "Метка порядка байтов (BOM)");

    /// <summary>Мягкий перенос U+00AD.</summary>
    public static readonly AnalysisRule SoftHyphen =
        new("invisible.soft-hyphen", IssueCategory.InvisibleCharacters, "Мягкий перенос (SHY)");

    /// <summary>Соединитель графем U+034F.</summary>
    public static readonly AnalysisRule CombiningGraphemeJoiner =
        new("invisible.combining-grapheme-joiner", IssueCategory.InvisibleCharacters, "Соединитель графем (CGJ)");

    /// <summary>Монгольский разделитель гласных U+180E.</summary>
    public static readonly AnalysisRule MongolianVowelSeparator =
        new("invisible.mongolian-vowel-separator", IssueCategory.InvisibleCharacters, "Монгольский разделитель гласных (MVS)");

    /// <summary>Селекторы вариантов.</summary>
    public static readonly AnalysisRule VariationSelector =
        new("invisible.variation-selector", IssueCategory.InvisibleCharacters, "Селектор варианта");

    /// <summary>Теговые символы U+E0001, U+E0020–U+E007F.</summary>
    public static readonly AnalysisRule Tag =
        new("invisible.tag", IssueCategory.InvisibleCharacters, "Теговые символы");

    /// <summary>Прочие игнорируемые по умолчанию символы.</summary>
    public static readonly AnalysisRule DefaultIgnorable =
        new("invisible.default-ignorable", IssueCategory.InvisibleCharacters, "Прочий невидимый символ");

    /// <summary>Символы форматирования (Cf), не игнорируемые по умолчанию.</summary>
    public static readonly AnalysisRule FormatCharacter =
        new("invisible.format-character", IssueCategory.InvisibleCharacters, "Символ форматирования");

    /// <summary>Наибольшая длина расшифрованного скрытого текста тегов в сведениях замечания.</summary>
    private const int MaxHiddenTextLength = 200;

    /// <summary>Письменности без пробелов между словами, в которых ZWSP обозначает границу слова.</summary>
    private static readonly string[] SpacelessScriptNames =
        ["Thai", "Lao", "Khmer", "Myanmar", "Tibetan", "Tai_Tham", "New_Tai_Lue", "Tai_Le", "Javanese", "Balinese", "Buginese", "Han", "Hiragana", "Katakana"];

    /// <summary>Письменности, в которых ZWJ и ZWNJ между буквами не управляют начертанием.</summary>
    private static readonly string[] NonJoiningScriptNames =
        ["Latin", "Cyrillic", "Greek", "Armenian", "Georgian", "Han", "Hiragana", "Katakana", "Hangul", "Common", "Inherited", "Unknown"];

    /// <inheritdoc />
    public IReadOnlyList<AnalysisRule> Rules { get; } =
    [
        ZeroWidthSpace, ZeroWidthNonJoiner, ZeroWidthJoiner, WordJoiner, ByteOrderMark, SoftHyphen,
        CombiningGraphemeJoiner, MongolianVowelSeparator, VariationSelector, Tag, DefaultIgnorable, FormatCharacter,
    ];

    /// <inheritdoc />
    public void Detect(AnalysisContext context, IssueCollector issues)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(issues);

        var scripts = new ScriptContext(context.Data);
        foreach (var run in context.Characters.GetRuns(characterClass => characterClass is CharacterClass.DefaultIgnorable
            or CharacterClass.VariationSelector or CharacterClass.Format))
        {
            switch (run.Class)
            {
                case CharacterClass.VariationSelector:
                    DetectVariationSelector(context, issues, run);
                    break;
                case CharacterClass.Format:
                    if (IsInOwnScriptContext(context, scripts, run))
                    {
                        issues.AddRun(FormatCharacter, IssueSeverity.Information, run,
                            "Символ форматирования (категория Cf) в тексте своей письменности: управляет отображением.");
                    }
                    else
                    {
                        issues.AddRun(FormatCharacter, IssueSeverity.Warning, run,
                            "Символ форматирования (категория Cf): управляет отображением и в обычном тексте невидим.");
                    }

                    break;
                default:
                    DetectDefaultIgnorable(context, issues, scripts, run);
                    break;
            }
        }

        DetectTags(context, issues);
    }

    private static void DetectDefaultIgnorable(AnalysisContext context, IssueCollector issues, ScriptContext scripts, CharacterRun run)
    {
        var before = context.GetLetterScriptBefore(run.Span.Start);
        var after = context.GetLetterScriptAfter(run.Span.End);
        var single = run.Count == 1;

        switch (run.CodePoint)
        {
            case 0x200B:
                if (single && before >= 0 && after >= 0 && (scripts.IsSpaceless(before) || scripts.IsSpaceless(after)))
                {
                    issues.AddRun(ZeroWidthSpace, IssueSeverity.Information, run,
                        "Пробел нулевой ширины (ZWSP) в тексте письменности без пробелов между словами "
                        + "(например, тайской или кхмерской): обозначает границу слова или место переноса строки.");
                }
                else
                {
                    issues.AddRun(ZeroWidthSpace, IssueSeverity.Warning, run,
                        "Пробел нулевой ширины (ZWSP): невидимый символ, разделяющий текст; внутри слова мешает поиску, "
                        + "подсчёту слов и проверке орфографии.");
                }

                break;
            case 0x200C:
                if (single && IsJoiningContext(scripts, before, after))
                {
                    issues.AddRun(ZeroWidthNonJoiner, IssueSeverity.Information, run,
                        "Разъединитель нулевой ширины (ZWNJ): управляет соединением букв, например в персидском тексте "
                        + "или в письменностях Индии.");
                }
                else
                {
                    issues.AddRun(ZeroWidthNonJoiner, IssueSeverity.Warning, run,
                        "Разъединитель нулевой ширины (ZWNJ): невидимый символ, запрещающий соединение соседних знаков; "
                        + "в латинском и кириллическом тексте обычно лишний и мешает поиску.");
                }

                break;
            case 0x200D:
                if (single && IsEmojiBefore(context, run.Span.Start) && IsEmoji(context, context.CodePointAt(run.Span.End)))
                {
                    issues.AddRun(ZeroWidthJoiner, IssueSeverity.Information, run,
                        "Соединитель нулевой ширины (ZWJ) в последовательности эмодзи: объединяет несколько эмодзи "
                        + "в одно изображение.");
                }
                else if (single && IsJoiningContext(scripts, before, after))
                {
                    issues.AddRun(ZeroWidthJoiner, IssueSeverity.Information, run,
                        "Соединитель нулевой ширины (ZWJ): управляет соединением букв в письменности со сложным начертанием.");
                }
                else
                {
                    issues.AddRun(ZeroWidthJoiner, IssueSeverity.Warning, run,
                        "Соединитель нулевой ширины (ZWJ): невидимый символ, соединяющий соседние знаки; вне эмодзи "
                        + "и письменностей со сложным начертанием обычно лишний и мешает поиску.");
                }

                break;
            case 0x2060:
                DetectWordJoiner(context, issues, run);
                break;
            case 0xFEFF:
                if (single && run.Span.Start == 0)
                {
                    issues.AddRun(ByteOrderMark, IssueSeverity.Information, run,
                        "Метка порядка байтов (BOM) в начале текста: служебный признак кодировки, обычно остаётся от файла.");
                }
                else
                {
                    issues.AddRun(ByteOrderMark, IssueSeverity.Warning, run,
                        "Символ U+FEFF внутри текста: метка порядка байтов не на своём месте (например, после склеивания "
                        + "файлов) или устаревший неразрывный пробел нулевой ширины. Невидим и мешает поиску.");
                }

                break;
            case 0x00AD:
                if (single && before >= 0 && after >= 0)
                {
                    issues.AddRun(SoftHyphen, IssueSeverity.Information, run,
                        "Мягкий перенос: невидимая точка возможного переноса слова, дефис виден только при переносе строки. "
                        + "Может мешать поиску и проверке орфографии.");
                }
                else
                {
                    issues.AddRun(SoftHyphen, IssueSeverity.Warning, run,
                        "Мягкий перенос не внутри слова: не выполняет своей функции и мешает поиску.");
                }

                break;
            case 0x034F:
                var previous = context.CodePointBefore(run.Span.Start);
                var next = context.CodePointAt(run.Span.End);
                if (single && previous >= 0 && (AnalysisContext.IsLetter(previous)
                        || AnalysisContext.ClassOf(previous) == CharacterClass.CombiningMark)
                    && next >= 0 && AnalysisContext.ClassOf(next) == CharacterClass.CombiningMark)
                {
                    issues.AddRun(CombiningGraphemeJoiner, IssueSeverity.Information, run,
                        "Соединитель графем (CGJ): невидимый символ, сохраняющий порядок комбинируемых знаков при нормализации.");
                }
                else
                {
                    issues.AddRun(CombiningGraphemeJoiner, IssueSeverity.Warning, run,
                        "Соединитель графем (CGJ) не перед комбинируемым знаком: не выполняет своей функции и мешает поиску.");
                }

                break;
            case 0x180E:
                if (IsScript(before, scripts.Mongolian) || IsScript(after, scripts.Mongolian))
                {
                    issues.AddRun(MongolianVowelSeparator, IssueSeverity.Information, run,
                        "Монгольский разделитель гласных (MVS) в монгольском тексте.");
                }
                else
                {
                    issues.AddRun(MongolianVowelSeparator, IssueSeverity.Warning, run,
                        "Монгольский разделитель гласных (MVS) вне монгольского текста: невидимый символ, "
                        + "который некоторые программы считают пробелом.");
                }

                break;
            case 0x115F or 0x1160 or 0x3164 or 0xFFA0:
                if (IsScript(before, scripts.Hangul) || IsScript(after, scripts.Hangul))
                {
                    issues.AddRun(DefaultIgnorable, IssueSeverity.Information, run, "Заполнитель хангыля в корейском тексте.");
                }
                else
                {
                    issues.AddRun(DefaultIgnorable, IssueSeverity.Warning, run,
                        "Заполнитель хангыля вне корейского текста: невидимый символ, которым часто создают «пустые» "
                        + "имена и подписи.");
                }

                break;
            case >= 0x2061 and <= 0x2064:
                issues.AddRun(DefaultIgnorable, IssueSeverity.Warning, run,
                    "Невидимый математический оператор: обычно появляется при копировании формул; в обычном тексте "
                    + "невидим и мешает поиску.");
                break;
            case >= 0x206A and <= 0x206F:
                issues.AddRun(DefaultIgnorable, IssueSeverity.Warning, run,
                    "Устаревший символ форматирования: Unicode не рекомендует его использовать; в обычном тексте невидим.");
                break;
            case 0x17B4 or 0x17B5:
                issues.AddRun(DefaultIgnorable, IssueSeverity.Warning, run,
                    "Кхмерский символ скрытой гласной: невидим, Unicode не рекомендует его использовать.");
                break;
            default:
                if (CharUnicodeInfo.GetUnicodeCategory(run.CodePoint) == UnicodeCategory.OtherNotAssigned)
                {
                    issues.AddRun(DefaultIgnorable, IssueSeverity.Warning, run,
                        $"Зарезервированная игнорируемая кодовая точка: не назначена в Unicode {context.Data.Version} "
                        + "и не отображается.");
                }
                else if (IsInOwnScriptContext(context, scripts, run))
                {
                    issues.AddRun(DefaultIgnorable, IssueSeverity.Information, run,
                        "Невидимый символ форматирования в тексте своей письменности.");
                }
                else
                {
                    issues.AddRun(DefaultIgnorable, IssueSeverity.Warning, run,
                        "Невидимый символ (Default_Ignorable_Code_Point): не отображается и мешает поиску.");
                }

                break;
        }
    }

    private static void DetectWordJoiner(AnalysisContext context, IssueCollector issues, CharacterRun run)
    {
        var previous = context.CodePointBefore(run.Span.Start);
        var next = context.CodePointAt(run.Span.End);
        if (run.Count > 1 || IsLineEdge(previous) || IsLineEdge(next))
        {
            issues.AddRun(WordJoiner, IssueSeverity.Warning, run,
                "Соединитель слов (WJ) в начале или в конце строки или несколько подряд: не выполняет своей функции "
                + "и мешает поиску.");
        }
        else if (AnalysisContext.IsLetter(previous) && AnalysisContext.IsLetter(next))
        {
            issues.AddRun(WordJoiner, IssueSeverity.Warning, run,
                "Соединитель слов (WJ) внутри слова: невидимый символ, который мешает поиску и проверке орфографии.");
        }
        else
        {
            issues.AddRun(WordJoiner, IssueSeverity.Information, run,
                "Соединитель слов (WJ): запрещает перенос строки в этом месте.");
        }
    }

    private static void DetectVariationSelector(AnalysisContext context, IssueCollector issues, CharacterRun run)
    {
        var data = context.Data;
        var baseCodePoint = context.CodePointBefore(run.Span.Start);
        var hasBase = baseCodePoint >= 0
            && AnalysisContext.ClassOf(baseCodePoint) is CharacterClass.Ordinary or CharacterClass.CombiningMark;

        if (!hasBase)
        {
            issues.AddRun(VariationSelector, IssueSeverity.Warning, run,
                "Селектор варианта без основного символа: невидим и ни на что не влияет.");
        }
        else if (run.Count > 1)
        {
            issues.AddRun(VariationSelector, IssueSeverity.Warning, run,
                "Несколько одинаковых селекторов варианта подряд: учитывается не больше одного.");
        }
        else if (data.IsVariationSequence(baseCodePoint, run.CodePoint))
        {
            issues.AddRun(VariationSelector, IssueSeverity.Information, run,
                "Селектор варианта в зарегистрированной последовательности: выбирает вид предыдущего символа "
                + "(например, эмодзи или текстовый).");
        }
        else if (run.CodePoint >= 0xE0100 && data.HasProperty(baseCodePoint, UnicodeProperty.UnifiedIdeograph))
        {
            issues.AddRun(VariationSelector, IssueSeverity.Information, run,
                "Селектор варианта иероглифа (IVS): выбирает начертание иероглифа. Регистрация последовательности "
                + "в базе IVD не проверялась.");
        }
        else if (run.CodePoint is (>= 0x180B and <= 0x180D) or 0x180F
            && string.Equals(data.GetScriptName(baseCodePoint), "Mongolian", StringComparison.Ordinal))
        {
            issues.AddRun(VariationSelector, IssueSeverity.Information, run,
                "Монгольский селектор формы буквы: выбирает начертание предыдущей буквы.");
        }
        else
        {
            issues.AddRun(VariationSelector, IssueSeverity.Warning, run,
                "Селектор варианта после символа, для которого такая последовательность не зарегистрирована в Unicode: "
                + "селектор, вероятно, лишний.");
        }
    }

    /// <summary>
    /// Сообщает о последовательностях теговых символов. Последовательность после эмодзи, оканчивающаяся
    /// символом CANCEL TAG (U+E007F), — флаг региона (например, Шотландии); остальные могут скрывать текст.
    /// </summary>
    private static void DetectTags(AnalysisContext context, IssueCollector issues)
    {
        var characters = context.Characters.Characters;
        for (var index = 0; index < characters.Count; index++)
        {
            if (characters[index].Class != CharacterClass.Tag)
            {
                continue;
            }

            var first = index;
            while (index + 1 < characters.Count && characters[index + 1].Class == CharacterClass.Tag
                && characters[index + 1].Offset == characters[index].End)
            {
                index++;
            }

            var codePoints = new int[index - first + 1];
            for (var position = 0; position < codePoints.Length; position++)
            {
                codePoints[position] = characters[first + position].CodePoint;
            }

            var span = TextSpan.FromBounds(characters[first].Offset, characters[index].End);
            var isEmojiTagSequence = codePoints.Length >= 2 && codePoints[^1] == 0xE007F
                && codePoints[..^1].All(codePoint => codePoint is >= 0xE0020 and <= 0xE007E)
                && IsEmojiBefore(context, span.Start);

            if (isEmojiTagSequence)
            {
                issues.AddFragment(Tag, IssueSeverity.Information, span, codePoints,
                    "Теговые символы в последовательности эмодзи-флага (например, флага Шотландии).");
            }
            else
            {
                var hiddenText = DecodeTags(codePoints);
                issues.AddFragment(Tag, IssueSeverity.Warning, span, codePoints,
                    "Невидимые теговые символы: могут скрывать текст, который не отображается, но сохраняется "
                    + "при копировании.",
                    hiddenText.Length > 0 ? "Скрытый текст тегов: «" + hiddenText + "»" : null);
            }
        }
    }

    /// <summary>Расшифровывает теговые символы U+E0020–U+E007E в соответствующие им символы ASCII.</summary>
    private static string DecodeTags(int[] codePoints)
    {
        var builder = new StringBuilder();
        foreach (var codePoint in codePoints)
        {
            if (codePoint is >= 0xE0020 and <= 0xE007E)
            {
                if (builder.Length == MaxHiddenTextLength)
                {
                    builder.Append(CodePointFormatter.Ellipsis);
                    break;
                }

                builder.Append((char)(codePoint - 0xE0000));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// ZWJ и ZWNJ уместны после буквы письменности со сложным начертанием (арабской, письменностей Индии и т. п.),
    /// если за ними следует буква той же письменности или не буква (конец слова).
    /// </summary>
    private static bool IsJoiningContext(ScriptContext scripts, int before, int after) =>
        before >= 0 && !scripts.IsNonJoining(before) && (after < 0 || after == before);

    private static bool IsInOwnScriptContext(AnalysisContext context, ScriptContext scripts, CharacterRun run)
    {
        var script = context.Data.GetScriptId(run.CodePoint);
        return !scripts.IsNonJoining(script) && script != scripts.Unknown
            && (context.GetLetterScriptBefore(run.Span.Start) == script || context.GetLetterScriptAfter(run.Span.End) == script);
    }

    /// <summary>Проверяет, стоит ли перед смещением эмодзи (с селектором варианта или модификатором цвета кожи).</summary>
    private static bool IsEmojiBefore(AnalysisContext context, int offset)
    {
        var position = offset;
        for (var step = 0; step < 4; step++)
        {
            var start = context.StartOfCodePointBefore(position);
            if (start < 0)
            {
                return false;
            }

            var codePoint = context.CodePointAt(start);
            var properties = context.Data.GetProperties(codePoint);
            if ((properties & UnicodeProperty.ExtendedPictographic) != 0)
            {
                return true;
            }

            if (AnalysisContext.ClassOf(codePoint) != CharacterClass.VariationSelector
                && (properties & UnicodeProperty.EmojiModifier) == 0)
            {
                return false;
            }

            position = start;
        }

        return false;
    }

    private static bool IsEmoji(AnalysisContext context, int codePoint) =>
        codePoint >= 0 && context.Data.HasProperty(codePoint, UnicodeProperty.ExtendedPictographic);

    private static bool IsScript(int script, int expected) => script >= 0 && script == expected;

    private static bool IsLineEdge(int codePoint) =>
        codePoint is < 0 or '\r' or '\n' or 0x0085 or 0x2028 or 0x2029;

    /// <summary>Идентификаторы письменностей, используемых правилами окружения.</summary>
    private sealed class ScriptContext
    {
        private readonly HashSet<int> _spaceless;
        private readonly HashSet<int> _nonJoining;

        public ScriptContext(UnicodeReferenceData data)
        {
            _spaceless = [.. SpacelessScriptNames.Select(data.GetScriptId).Where(id => id >= 0)];
            _nonJoining = [.. NonJoiningScriptNames.Select(data.GetScriptId).Where(id => id >= 0)];
            Mongolian = data.GetScriptId("Mongolian");
            Hangul = data.GetScriptId("Hangul");
            Unknown = data.GetScriptId("Unknown");
        }

        public int Mongolian { get; }

        public int Hangul { get; }

        public int Unknown { get; }

        public bool IsSpaceless(int script) => _spaceless.Contains(script);

        public bool IsNonJoining(int script) => _nonJoining.Contains(script);
    }
}
