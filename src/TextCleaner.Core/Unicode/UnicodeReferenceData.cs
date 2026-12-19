using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace TextCleaner.Core.Unicode;

/// <summary>
/// Справочные данные Unicode, встроенные в сборку ядра: подмножество Unicode Character Database (UCD),
/// которое нужно правилам анализа.
/// </summary>
/// <remarks>
/// <para>
/// Данные создаются программой <c>tools/UnicodeDataGenerator.cs</c> из файлов UCD фиксированной версии
/// и хранятся в ресурсе <c>Unicode/Data/UnicodeReferenceData.txt</c>; источник, версия и лицензия
/// указаны в заголовке файла и в docs/UNICODE-RULES.md. Во время работы данные не загружаются из сети.
/// </para>
/// <para>
/// Ресурс разбирается один раз при первом обращении к <see cref="Instance"/>. Экземпляр неизменяем
/// и может использоваться из нескольких потоков одновременно.
/// </para>
/// </remarks>
internal sealed class UnicodeReferenceData
{
    /// <summary>Имя ресурса сборки с данными (задаётся в TextCleaner.Core.csproj).</summary>
    public const string ResourceName = "TextCleaner.Core.Unicode.Data.UnicodeReferenceData.txt";

    /// <summary>
    /// Соответствие имён свойств в файле данных и флагов <see cref="UnicodeProperty"/>.
    /// Порядок задаёт порядок свойств в описании замечаний.
    /// </summary>
    private static readonly (string Name, UnicodeProperty Flag)[] PropertyNames =
    [
        ("Default_Ignorable_Code_Point", UnicodeProperty.DefaultIgnorableCodePoint),
        ("White_Space", UnicodeProperty.WhiteSpace),
        ("Bidi_Control", UnicodeProperty.BidiControl),
        ("Join_Control", UnicodeProperty.JoinControl),
        ("Variation_Selector", UnicodeProperty.VariationSelector),
        ("Noncharacter_Code_Point", UnicodeProperty.NoncharacterCodePoint),
        ("Prepended_Concatenation_Mark", UnicodeProperty.PrependedConcatenationMark),
        ("Regional_Indicator", UnicodeProperty.RegionalIndicator),
        ("Unified_Ideograph", UnicodeProperty.UnifiedIdeograph),
        ("Extended_Pictographic", UnicodeProperty.ExtendedPictographic),
        ("Emoji_Modifier", UnicodeProperty.EmojiModifier),
        ("Emoji_Modifier_Base", UnicodeProperty.EmojiModifierBase),
        ("Bidi_Class=R", UnicodeProperty.BidiRightToLeft),
        ("Bidi_Class=AL", UnicodeProperty.BidiArabicLetter),
    ];

    private static readonly Lazy<UnicodeReferenceData> LazyInstance = new(LoadFromResource);

    private readonly CodePointTable<UnicodeProperty> _properties;
    private readonly CodePointTable<byte> _combiningClasses;
    private readonly CodePointTable<byte> _scripts;
    private readonly string[] _scriptNames;
    private readonly FrozenDictionary<string, int> _scriptIds;
    private readonly FrozenDictionary<int, string> _names;
    private readonly (int Start, int End, string Prefix)[] _namePrefixes;
    private readonly FrozenDictionary<int, string> _controlAliases;
    private readonly FrozenDictionary<int, string> _abbreviations;
    private readonly FrozenSet<long> _variationSequences;

    private UnicodeReferenceData(Parser parser)
    {
        Version = parser.Version ?? throw new InvalidDataException("В данных Unicode не указана версия.");
        _properties = parser.Properties.Build();
        _combiningClasses = parser.CombiningClasses.Build();
        _scripts = parser.Scripts.Build();
        _scriptNames = [.. parser.ScriptNames];
        _scriptIds = parser.ScriptNames.Select((name, index) => (name, index))
            .ToFrozenDictionary(entry => entry.name, entry => entry.index, StringComparer.Ordinal);
        _names = parser.Names.ToFrozenDictionary();
        _namePrefixes = [.. parser.NamePrefixes];
        _controlAliases = parser.ControlAliases.ToFrozenDictionary();
        _abbreviations = parser.Abbreviations.ToFrozenDictionary();
        _variationSequences = parser.VariationSequences.ToFrozenSet();
        GeneralCategoryCounts = parser.GeneralCategoryCounts.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Данные из ресурса сборки ядра.</summary>
    public static UnicodeReferenceData Instance => LazyInstance.Value;

    /// <summary>Версия Unicode Character Database, из которой получены данные, например «16.0.0».</summary>
    public string Version { get; }

    /// <summary>
    /// Число кодовых точек каждой общей категории (короткое имя категории, например «Lu») во всём кодовом
    /// пространстве по данным UCD. Используется тестами для проверки совпадения версий Unicode в данных и в .NET.
    /// </summary>
    public IReadOnlyDictionary<string, int> GeneralCategoryCounts { get; }

    /// <summary>Возвращает свойства кодовой точки.</summary>
    public UnicodeProperty GetProperties(int codePoint) => _properties[codePoint];

    /// <summary>Проверяет, есть ли у кодовой точки все указанные свойства.</summary>
    public bool HasProperty(int codePoint, UnicodeProperty property) => (_properties[codePoint] & property) == property;

    /// <summary>Возвращает класс комбинирования (Canonical_Combining_Class); 0 — символ не комбинируемый.</summary>
    public int GetCombiningClass(int codePoint) => _combiningClasses[codePoint];

    /// <summary>
    /// Возвращает числовой идентификатор письменности (свойство Script). Идентификаторы действительны только
    /// для этого экземпляра данных; их получают по имени методом <see cref="GetScriptId(string)"/>.
    /// </summary>
    public int GetScriptId(int codePoint) => _scripts[codePoint];

    /// <summary>
    /// Возвращает идентификатор письменности по её имени из Scripts.txt (например, «Cyrillic»)
    /// или -1, если такой письменности в данных нет.
    /// </summary>
    public int GetScriptId(string scriptName) => _scriptIds.GetValueOrDefault(scriptName, -1);

    /// <summary>Возвращает имя письменности кодовой точки, например «Latin»; для неназначенных — «Unknown».</summary>
    public string GetScriptName(int codePoint) => _scriptNames[_scripts[codePoint]];

    /// <summary>
    /// Возвращает имя символа: формальное имя Unicode (Name), а для управляющих символов, у которых его нет, —
    /// псевдоним типа control из NameAliases.txt. Возвращает <see langword="null"/>, если имени нет в данных:
    /// имена хранятся только для символов, о которых сообщают правила анализа.
    /// </summary>
    public string? GetName(int codePoint)
    {
        if (_names.TryGetValue(codePoint, out var name) || _controlAliases.TryGetValue(codePoint, out name))
        {
            return name;
        }

        foreach (var (start, end, prefix) in _namePrefixes)
        {
            if (codePoint >= start && codePoint <= end)
            {
                return prefix + codePoint.ToString("X4", CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    /// <summary>
    /// Возвращает первое сокращение символа из NameAliases.txt (например, «ZWSP», «NBSP», «RLO»)
    /// или <see langword="null"/>, если сокращения нет.
    /// </summary>
    public string? GetAbbreviation(int codePoint) => _abbreviations.GetValueOrDefault(codePoint);

    /// <summary>
    /// Проверяет, зарегистрирована ли последовательность «базовый символ + селектор варианта»
    /// в StandardizedVariants.txt или emoji-variation-sequences.txt.
    /// </summary>
    public bool IsVariationSequence(int baseCodePoint, int selector) =>
        _variationSequences.Contains(VariationSequenceKey(baseCodePoint, selector));

    /// <summary>
    /// Возвращает имена свойств кодовой точки в порядке, принятом в описании замечаний
    /// (например, «Default_Ignorable_Code_Point», «Join_Control»).
    /// </summary>
    public IReadOnlyList<string> GetPropertyNames(int codePoint)
    {
        var properties = _properties[codePoint];
        if (properties == UnicodeProperty.None)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var (name, flag) in PropertyNames)
        {
            if ((properties & flag) != 0)
            {
                result.Add(name);
            }
        }

        return result;
    }

    /// <summary>
    /// Разбирает данные в формате файла UnicodeReferenceData.txt (используется тестами и при загрузке ресурса).
    /// </summary>
    internal static UnicodeReferenceData Parse(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var parser = new Parser();
        parser.Read(reader);
        return new UnicodeReferenceData(parser);
    }

    private static UnicodeReferenceData LoadFromResource()
    {
        using var stream = typeof(UnicodeReferenceData).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"В сборке ядра нет ресурса {ResourceName} со справочными данными Unicode.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader);
    }

    private static long VariationSequenceKey(int baseCodePoint, int selector) => ((long)baseCodePoint << 21) | (uint)selector;

    /// <summary>Разбор текстового файла данных по секциям.</summary>
    private sealed class Parser
    {
        private const string PropertySectionPrefix = "Property ";

        public string? Version { get; private set; }

        public CodePointTable<UnicodeProperty>.Builder Properties { get; } = new();

        public CodePointTable<byte>.Builder CombiningClasses { get; } = new();

        public CodePointTable<byte>.Builder Scripts { get; } = new();

        public List<string> ScriptNames { get; } = ["Unknown"];

        public Dictionary<int, string> Names { get; } = [];

        public List<(int Start, int End, string Prefix)> NamePrefixes { get; } = [];

        public Dictionary<int, string> ControlAliases { get; } = [];

        public Dictionary<int, string> Abbreviations { get; } = [];

        public HashSet<long> VariationSequences { get; } = [];

        public Dictionary<string, int> GeneralCategoryCounts { get; } = new(StringComparer.Ordinal);

        public void Read(TextReader reader)
        {
            string? section = null;
            var lineNumber = 0;
            while (reader.ReadLine() is { } line)
            {
                lineNumber++;
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                if (line[0] == '[')
                {
                    section = line[1..^1];
                    if (!IsKnownSection(section))
                    {
                        throw new InvalidDataException($"Ошибка в данных Unicode, строка {lineNumber}: неизвестная секция «{section}».");
                    }

                    continue;
                }

                try
                {
                    ReadLine(section, line);
                }
                catch (Exception exception) when (exception is FormatException or IndexOutOfRangeException
                    or OverflowException or ArgumentException or InvalidOperationException)
                {
                    throw new InvalidDataException($"Ошибка в данных Unicode, строка {lineNumber}: «{line}».", exception);
                }
            }
        }

        private void ReadLine(string? section, string line)
        {
            var fields = line.Split(';');
            switch (section)
            {
                case "Version":
                    Version = line;
                    break;

                case "Canonical_Combining_Class":
                    {
                        var (start, end) = ParseRange(fields[0]);
                        CombiningClasses.Set(start, end, byte.Parse(fields[1], CultureInfo.InvariantCulture));
                        break;
                    }

                case "NFC_Quick_Check":
                    {
                        var (start, end) = ParseRange(fields[0]);
                        var flag = fields[1] switch
                        {
                            "N" => UnicodeProperty.NfcQuickCheckNo,
                            "M" => UnicodeProperty.NfcQuickCheckMaybe,
                            _ => throw new FormatException($"Неизвестное значение NFC_Quick_Check «{fields[1]}»."),
                        };
                        Properties.Update(start, end, value => value | flag);
                        break;
                    }

                case "Script":
                    {
                        var (start, end) = ParseRange(fields[0]);
                        var id = ScriptNames.IndexOf(fields[1]);
                        if (id < 0)
                        {
                            id = ScriptNames.Count;
                            ScriptNames.Add(fields[1]);
                        }

                        Scripts.Set(start, end, checked((byte)id));
                        break;
                    }

                case "Name_Prefix":
                    {
                        var (start, end) = ParseRange(fields[0]);
                        NamePrefixes.Add((start, end, fields[1]));
                        break;
                    }

                case "Name":
                    Names.Add(ParseCodePoint(fields[0]), fields[1]);
                    break;

                case "Name_Alias":
                    {
                        var aliases = fields[2] switch
                        {
                            "control" => ControlAliases,
                            "abbreviation" => Abbreviations,
                            _ => throw new FormatException($"Неизвестный тип псевдонима «{fields[2]}»."),
                        };
                        aliases.TryAdd(ParseCodePoint(fields[0]), fields[1]);
                        break;
                    }

                case "Variation_Sequence":
                    {
                        var parts = line.Split(' ');
                        VariationSequences.Add(VariationSequenceKey(ParseCodePoint(parts[0]), ParseCodePoint(parts[1])));
                        break;
                    }

                case "General_Category_Count":
                    GeneralCategoryCounts.Add(fields[0], int.Parse(fields[1], CultureInfo.InvariantCulture));
                    break;

                case not null when section.StartsWith(PropertySectionPrefix, StringComparison.Ordinal):
                    {
                        var name = section[PropertySectionPrefix.Length..];
                        var flag = Array.Find(PropertyNames, entry => string.Equals(entry.Name, name, StringComparison.Ordinal)).Flag;
                        if (flag == UnicodeProperty.None)
                        {
                            throw new FormatException($"Неизвестное свойство «{name}».");
                        }

                        var (start, end) = ParseRange(fields[0]);
                        Properties.Update(start, end, value => value | flag);
                        break;
                    }

                default:
                    throw new FormatException($"Неизвестная секция «{section}».");
            }
        }

        private static bool IsKnownSection(string section) => section switch
        {
            "Version" or "Canonical_Combining_Class" or "NFC_Quick_Check" or "Script" or "Name_Prefix" or "Name"
                or "Name_Alias" or "Variation_Sequence" or "General_Category_Count" => true,
            _ => section.StartsWith(PropertySectionPrefix, StringComparison.Ordinal)
                && Array.Exists(PropertyNames, entry => string.Equals(entry.Name, section[PropertySectionPrefix.Length..], StringComparison.Ordinal)),
        };

        private static int ParseCodePoint(string text) =>
            int.Parse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

        private static (int Start, int End) ParseRange(string text)
        {
            var separator = text.IndexOf("..", StringComparison.Ordinal);
            return separator < 0
                ? (ParseCodePoint(text), ParseCodePoint(text))
                : (ParseCodePoint(text[..separator]), ParseCodePoint(text[(separator + 2)..]));
        }
    }
}
