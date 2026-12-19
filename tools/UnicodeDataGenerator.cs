#:property PublishAot=false

// Генератор справочных данных Unicode для TextCleaner.Core.
//
// Читает файлы Unicode Character Database (UCD) фиксированной версии, проверяет их контрольные суммы
// и записывает компактное подмножество, которое нужно правилам анализа, в файл
// src/TextCleaner.Core/Unicode/Data/UnicodeReferenceData.txt. Этот файл встраивается в сборку ядра
// как ресурс, поэтому во время работы приложения данные Unicode из Интернета не загружаются.
//
// Запуск из корня репозитория (порядок загрузки исходных файлов — в docs/DEVELOPMENT.md):
//   dotnet run tools/UnicodeDataGenerator.cs -- <каталог с файлами UCD> [<выходной файл>]
//
// Результат детерминирован: при одинаковых исходных файлах получается байт в байт одинаковый файл.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

const string UcdVersion = "16.0.0";
const string UcdBaseUrl = "https://www.unicode.org/Public/16.0.0/ucd/";
const int CodeSpaceSize = 0x110000;
const string DefaultOutput = "src/TextCleaner.Core/Unicode/Data/UnicodeReferenceData.txt";

// Исходные файлы и их SHA-256 (файлы версии 16.0.0 в том виде, в каком их отдаёт unicode.org).
// Путь относительно каталога UCD указан для документации; генератор ищет файл по имени.
var sourceFiles = new (string Name, string UcdPath, string Sha256)[]
{
    ("UnicodeData.txt", "UnicodeData.txt", "ff58e5823bd095166564a006e47d111130813dcf8bf234ef79fa51a870edb48f"),
    ("PropList.txt", "PropList.txt", "53d614508e2a0b2305a8aa21cd60d993de9326cdf65993660dfcce4503548583"),
    ("DerivedCoreProperties.txt", "DerivedCoreProperties.txt", "39d35161f2954497f69e08bdb9e701493f476a3d30222de20028feda36c1dabd"),
    ("DerivedNormalizationProps.txt", "DerivedNormalizationProps.txt", "4d4c03892dea9146d674b686e495df2d55a28d071ac474041d73518f887abddc"),
    ("NameAliases.txt", "NameAliases.txt", "9953f0fcebf5ea8091c5c581e4df0e43f20d2533c84ccca7987a9bb819a896a8"),
    ("Scripts.txt", "Scripts.txt", "9e88f0a677df47311106340be8ede2ecdacd9c1c931831218d2be6d5508e0039"),
    ("StandardizedVariants.txt", "StandardizedVariants.txt", "36e799b2c5d902af094b4dd2cb60622bffc079824bfd0bf62e3a636d698b3fb5"),
    ("DerivedBidiClass.txt", "extracted/DerivedBidiClass.txt", "71ed943a49c58568d8d92e80ecc2ba2f06e62aee9c8ebb0e6e8bd2c3ed8b180e"),
    ("emoji-data.txt", "emoji/emoji-data.txt", "f1365a5173eee18e1f98b240cdc492e84a25f1ce7e0c9d1094eb29c41a22696a"),
    ("emoji-variation-sequences.txt", "emoji/emoji-variation-sequences.txt", "71d93ec015011371a027ba2bc0a63155d381c6e0b94a586c1a88a49400cd6864"),
};

// Двоичные свойства, которые переносятся в выходной файл: имя свойства и файл, где оно определено.
var binaryProperties = new (string Property, string File)[]
{
    ("Default_Ignorable_Code_Point", "DerivedCoreProperties.txt"),
    ("White_Space", "PropList.txt"),
    ("Bidi_Control", "PropList.txt"),
    ("Join_Control", "PropList.txt"),
    ("Variation_Selector", "PropList.txt"),
    ("Noncharacter_Code_Point", "PropList.txt"),
    ("Prepended_Concatenation_Mark", "PropList.txt"),
    ("Regional_Indicator", "PropList.txt"),
    ("Unified_Ideograph", "PropList.txt"),
    ("Extended_Pictographic", "emoji-data.txt"),
    ("Emoji_Modifier", "emoji-data.txt"),
    ("Emoji_Modifier_Base", "emoji-data.txt"),
};

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Использование: dotnet run tools/UnicodeDataGenerator.cs -- <каталог UCD> [<выходной файл>]");
    return 2;
}

var ucdDirectory = Path.GetFullPath(args[0]);
var outputPath = Path.GetFullPath(args.Length == 2 ? args[1] : DefaultOutput);

// ---- 1. Проверка исходных файлов ----------------------------------------------------------------

foreach (var (name, _, expectedHash) in sourceFiles)
{
    var path = Path.Combine(ucdDirectory, name);
    if (!File.Exists(path))
    {
        Console.Error.WriteLine($"Не найден файл {path}.");
        return 1;
    }

    var actualHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    if (!string.Equals(actualHash, expectedHash, StringComparison.Ordinal))
    {
        Console.Error.WriteLine($"Контрольная сумма {name} не совпадает: ожидалась {expectedHash}, получена {actualHash}.");
        Console.Error.WriteLine($"Нужны файлы UCD версии {UcdVersion} без изменений.");
        return 1;
    }
}

// ---- 2. UnicodeData.txt: имена, общая категория, класс комбинирования, канонические разложения ----

var names = new string?[CodeSpaceSize];
var generalCategory = new string[CodeSpaceSize];
Array.Fill(generalCategory, "Cn");
var combiningClass = new byte[CodeSpaceSize];
var hasCanonicalDecomposition = new bool[CodeSpaceSize];
var inCanonicalDecomposition = new bool[CodeSpaceSize];

int? rangeStart = null;
foreach (var fields in ReadDataLines("UnicodeData.txt"))
{
    var codePoint = ParseCodePoint(fields[0]);
    var name = fields[1];
    var category = fields[2];
    var ccc = byte.Parse(fields[3], CultureInfo.InvariantCulture);

    if (name.EndsWith(", First>", StringComparison.Ordinal))
    {
        rangeStart = codePoint;
        continue;
    }

    var start = codePoint;
    string? rangePrefix = null;
    if (name.EndsWith(", Last>", StringComparison.Ordinal))
    {
        start = rangeStart ?? throw new InvalidDataException($"Диапазон без начала: {fields[0]}.");
        rangeStart = null;

        // Алгоритмические имена NR2 (Unicode Standard, раздел 4.8) для диапазонов, записанных парой строк.
        if (name.StartsWith("<CJK Ideograph", StringComparison.Ordinal))
        {
            rangePrefix = "CJK UNIFIED IDEOGRAPH-";
        }
        else if (name.StartsWith("<Tangut Ideograph", StringComparison.Ordinal))
        {
            rangePrefix = "TANGUT IDEOGRAPH-";
        }
    }

    for (var cp = start; cp <= codePoint; cp++)
    {
        generalCategory[cp] = category;
        combiningClass[cp] = ccc;
        if (rangePrefix is not null)
        {
            names[cp] = rangePrefix + cp.ToString("X4", CultureInfo.InvariantCulture);
        }
        else if (start == codePoint && !name.StartsWith('<'))
        {
            names[cp] = name;
        }
    }

    // Каноническое разложение — поле 5 без тега совместимости в угловых скобках.
    var decomposition = fields[5];
    if (decomposition.Length > 0 && decomposition[0] != '<')
    {
        hasCanonicalDecomposition[codePoint] = true;
        foreach (var part in decomposition.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            inCanonicalDecomposition[ParseCodePoint(part)] = true;
        }
    }
}

// Алгоритмическое разложение слогов хангыля (раздел 3.12) использует чамо L, V и T.
MarkRange(inCanonicalDecomposition, 0x1100, 0x1112);
MarkRange(inCanonicalDecomposition, 0x1161, 0x1175);
MarkRange(inCanonicalDecomposition, 0x11A8, 0x11C2);

// ---- 3. Двоичные свойства ---------------------------------------------------------------------------

var properties = new Dictionary<string, bool[]>(StringComparer.Ordinal);
foreach (var (property, file) in binaryProperties)
{
    var values = new bool[CodeSpaceSize];
    var found = false;
    foreach (var fields in ReadDataLines(file))
    {
        if (fields.Length == 2 && string.Equals(fields[1], property, StringComparison.Ordinal))
        {
            var (start, end) = ParseRange(fields[0]);
            MarkRange(values, start, end);
            found = true;
        }
    }

    if (!found)
    {
        throw new InvalidDataException($"Свойство {property} не найдено в {file}.");
    }

    properties.Add(property, values);
}

// Bidi_Class: нужны только значения сильного направления справа налево (R и AL).
var bidiRightToLeft = new bool[CodeSpaceSize];
var bidiArabicLetter = new bool[CodeSpaceSize];
foreach (var fields in ReadDataLines("DerivedBidiClass.txt"))
{
    var (start, end) = ParseRange(fields[0]);
    if (string.Equals(fields[1], "R", StringComparison.Ordinal))
    {
        MarkRange(bidiRightToLeft, start, end);
    }
    else if (string.Equals(fields[1], "AL", StringComparison.Ordinal))
    {
        MarkRange(bidiArabicLetter, start, end);
    }
}

properties.Add("Bidi_Class=R", bidiRightToLeft);
properties.Add("Bidi_Class=AL", bidiArabicLetter);

// ---- 4. NFC_Quick_Check, письменности ----------------------------------------------------------------

var nfcQuickCheck = new char[CodeSpaceSize];
Array.Fill(nfcQuickCheck, 'Y');
foreach (var fields in ReadDataLines("DerivedNormalizationProps.txt"))
{
    if (fields.Length == 3 && string.Equals(fields[1], "NFC_QC", StringComparison.Ordinal))
    {
        var (start, end) = ParseRange(fields[0]);
        for (var cp = start; cp <= end; cp++)
        {
            nfcQuickCheck[cp] = fields[2][0];
        }
    }
}

var script = new string[CodeSpaceSize];
Array.Fill(script, "Unknown");
foreach (var fields in ReadDataLines("Scripts.txt"))
{
    var (start, end) = ParseRange(fields[0]);
    for (var cp = start; cp <= end; cp++)
    {
        script[cp] = fields[1];
    }
}

// ---- 5. Псевдонимы имён и последовательности вариантов ----------------------------------------------

var aliases = new List<(int CodePoint, string Alias, string Type)>();
foreach (var fields in ReadDataLines("NameAliases.txt"))
{
    // control — имена управляющих символов (у них нет формального имени), abbreviation — сокращения
    // для безопасного отображения невидимых символов: [ZWSP], [NBSP], [RLO].
    if (fields[2] is "control" or "abbreviation")
    {
        aliases.Add((ParseCodePoint(fields[0]), fields[1], fields[2]));
    }
}

var variationSequences = new SortedSet<(int Base, int Selector)>();
foreach (var file in new[] { "StandardizedVariants.txt", "emoji-variation-sequences.txt" })
{
    foreach (var fields in ReadDataLines(file))
    {
        var parts = fields[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            throw new InvalidDataException($"Неожиданная последовательность вариантов «{fields[0]}» в {file}.");
        }

        variationSequences.Add((ParseCodePoint(parts[0]), ParseCodePoint(parts[1])));
    }
}

// ---- 6. Подмножество кодовых точек, для которых сохраняются имена --------------------------------------
// Имена нужны для символов, о которых правила анализа могут сообщить: невидимые, пробельные,
// управляющие и служебные символы, комбинируемые знаки, а также символы, участвующие в канонических
// разложениях (из них состоят фрагменты, не соответствующие NFC).

var namedSubset = new bool[CodeSpaceSize];
for (var cp = 0; cp < CodeSpaceSize; cp++)
{
    var category = generalCategory[cp];
    namedSubset[cp] =
        properties["Default_Ignorable_Code_Point"][cp]
        || properties["White_Space"][cp]
        || properties["Bidi_Control"][cp]
        || properties["Join_Control"][cp]
        || properties["Variation_Selector"][cp]
        || properties["Prepended_Concatenation_Mark"][cp]
        || properties["Emoji_Modifier"][cp]
        || category is "Cc" or "Cf" or "Zs" or "Zl" or "Zp" or "Mn" or "Mc" or "Me"
        || combiningClass[cp] != 0
        || nfcQuickCheck[cp] != 'Y'
        || hasCanonicalDecomposition[cp]
        || inCanonicalDecomposition[cp]
        || cp is 0xFFFC or 0xFFFD or 0x25CC or 0x2423;
}

// ---- 7. Запись результата -----------------------------------------------------------------------------

var output = new StringBuilder();
output.Append("# TextCleaner: справочные данные Unicode — подмножество Unicode Character Database (UCD).\n");
output.Append("# Файл создан программой tools/UnicodeDataGenerator.cs. Не редактируйте его вручную:\n");
output.Append("# порядок обновления описан в docs/DEVELOPMENT.md.\n");
output.Append("#\n");
output.Append(CultureInfo.InvariantCulture, $"# Источник: Unicode Character Database {UcdVersion}, {UcdBaseUrl}\n");
output.Append("# Copyright © 1991-2026 Unicode, Inc. Распространяется на условиях Unicode License V3:\n");
output.Append("# см. LICENSE-Unicode.txt в этом каталоге и https://www.unicode.org/license.txt\n");
output.Append("#\n");
output.Append("# Исходные файлы (SHA-256):\n");
foreach (var (_, ucdPath, hash) in sourceFiles)
{
    output.Append(CultureInfo.InvariantCulture, $"#   {ucdPath} {hash}\n");
}

output.Append("#\n");
output.Append("# Формат: секции [Имя]; в строке — кодовая точка или диапазон XXXX..YYYY и значения через «;».\n");
output.Append('\n');
output.Append(CultureInfo.InvariantCulture, $"[Version]\n{UcdVersion}\n");

foreach (var (property, values) in properties.OrderBy(pair => pair.Key, StringComparer.Ordinal))
{
    output.Append(CultureInfo.InvariantCulture, $"\n[Property {property}]\n");
    foreach (var (start, end) in ToRanges(cp => values[cp]))
    {
        output.Append(FormatRange(start, end)).Append('\n');
    }
}

output.Append("\n[Canonical_Combining_Class]\n");
WriteValueRanges(cp => combiningClass[cp] == 0 ? null : combiningClass[cp].ToString(CultureInfo.InvariantCulture));

output.Append("\n[NFC_Quick_Check]\n");
WriteValueRanges(cp => nfcQuickCheck[cp] == 'Y' ? null : nfcQuickCheck[cp].ToString());

output.Append("\n[Script]\n");
WriteValueRanges(cp => string.Equals(script[cp], "Unknown", StringComparison.Ordinal) ? null : script[cp]);

// Имена вида «префикс + шестнадцатеричный код» (правило NR2, Unicode Standard, раздел 4.8, таблица 4-8)
// не перечисляются по одному: для них записываются диапазоны с префиксом, а имя вычисляется по коду.
var algorithmicPrefixes = new[]
{
    "CJK UNIFIED IDEOGRAPH-",
    "CJK COMPATIBILITY IDEOGRAPH-",
    "TANGUT IDEOGRAPH-",
    "KHITAN SMALL SCRIPT CHARACTER-",
    "NUSHU CHARACTER-",
    "EGYPTIAN HIEROGLYPH-",
};

var algorithmicPrefix = new string?[CodeSpaceSize];
for (var cp = 0; cp < CodeSpaceSize; cp++)
{
    if (names[cp] is { } name)
    {
        algorithmicPrefix[cp] = algorithmicPrefixes.FirstOrDefault(prefix =>
            name.Length == prefix.Length + FormatCodePoint(cp).Length
            && name.StartsWith(prefix, StringComparison.Ordinal)
            && name.EndsWith(FormatCodePoint(cp), StringComparison.Ordinal));
    }
}

output.Append("\n[Name_Prefix]\n");
WriteValueRanges(cp => algorithmicPrefix[cp]);

output.Append("\n[Name]\n");
var namedCount = 0;
for (var cp = 0; cp < CodeSpaceSize; cp++)
{
    if (namedSubset[cp] && algorithmicPrefix[cp] is null && names[cp] is { } name)
    {
        output.Append(FormatCodePoint(cp)).Append(';').Append(name).Append('\n');
        namedCount++;
    }
}

output.Append("\n[Name_Alias]\n");
foreach (var (codePoint, alias, type) in aliases.Where(entry => namedSubset[entry.CodePoint]))
{
    output.Append(FormatCodePoint(codePoint)).Append(';').Append(alias).Append(';').Append(type).Append('\n');
}

output.Append("\n[Variation_Sequence]\n");
foreach (var (baseCodePoint, selector) in variationSequences)
{
    output.Append(FormatCodePoint(baseCodePoint)).Append(' ').Append(FormatCodePoint(selector)).Append('\n');
}

// Число кодовых точек каждой общей категории во всём кодовом пространстве. Тесты сравнивают его
// с CharUnicodeInfo из .NET и так проверяют, что версия Unicode в .NET совпадает с версией данных.
output.Append("\n[General_Category_Count]\n");
foreach (var group in generalCategory.GroupBy(category => category).OrderBy(group => group.Key, StringComparer.Ordinal))
{
    output.Append(CultureInfo.InvariantCulture, $"{group.Key};{group.Count()}\n");
}

Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!); // Путь абсолютный: каталог есть всегда.
File.WriteAllText(outputPath, output.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

Console.WriteLine($"Записан файл {outputPath}");
Console.WriteLine($"  размер: {new FileInfo(outputPath).Length:N0} байт; имён: {namedCount:N0}; последовательностей вариантов: {variationSequences.Count:N0}");
return 0;

// ---- Вспомогательные функции --------------------------------------------------------------------------

IEnumerable<string[]> ReadDataLines(string fileName)
{
    foreach (var rawLine in File.ReadLines(Path.Combine(ucdDirectory, fileName), Encoding.UTF8))
    {
        var commentStart = rawLine.IndexOf('#', StringComparison.Ordinal);
        var line = commentStart >= 0 ? rawLine[..commentStart] : rawLine;
        if (string.IsNullOrWhiteSpace(line))
        {
            continue;
        }

        var fields = line.Split(';');
        for (var i = 0; i < fields.Length; i++)
        {
            fields[i] = fields[i].Trim();
        }

        // Завершающая «;» (как в StandardizedVariants.txt) даёт пустое последнее поле.
        yield return fields.Length > 1 && fields[^1].Length == 0 ? fields[..^1] : fields;
    }
}

void WriteValueRanges(Func<int, string?> valueOf)
{
    var start = 0;
    string? current = valueOf(0);
    for (var cp = 1; cp <= CodeSpaceSize; cp++)
    {
        var value = cp < CodeSpaceSize ? valueOf(cp) : null;
        if (cp < CodeSpaceSize && string.Equals(value, current, StringComparison.Ordinal))
        {
            continue;
        }

        if (current is not null)
        {
            output.Append(FormatRange(start, cp - 1)).Append(';').Append(current).Append('\n');
        }

        start = cp;
        current = value;
    }
}

static IEnumerable<(int Start, int End)> ToRanges(Func<int, bool> contains)
{
    var start = -1;
    for (var cp = 0; cp <= CodeSpaceSize; cp++)
    {
        var inside = cp < CodeSpaceSize && contains(cp);
        if (inside && start < 0)
        {
            start = cp;
        }
        else if (!inside && start >= 0)
        {
            yield return (start, cp - 1);
            start = -1;
        }
    }
}

static void MarkRange(bool[] values, int start, int end)
{
    for (var cp = start; cp <= end; cp++)
    {
        values[cp] = true;
    }
}

static int ParseCodePoint(string text) => int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

static (int Start, int End) ParseRange(string text)
{
    var separator = text.IndexOf("..", StringComparison.Ordinal);
    return separator < 0
        ? (ParseCodePoint(text), ParseCodePoint(text))
        : (ParseCodePoint(text[..separator]), ParseCodePoint(text[(separator + 2)..]));
}

static string FormatCodePoint(int codePoint) => codePoint.ToString("X4", CultureInfo.InvariantCulture);

static string FormatRange(int start, int end) =>
    start == end ? FormatCodePoint(start) : $"{FormatCodePoint(start)}..{FormatCodePoint(end)}";
