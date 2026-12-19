#:project ../src/TextCleaner.Core/TextCleaner.Core.csproj
#:property PublishAot=false

// Замер производительности анализа текста TextCleaner.Core.
//
// Анализирует тексты размером 10 тыс., 100 тыс., 1 млн и 5 млн символов (единиц UTF-16) трёх видов
// и выводит таблицу Markdown: время анализа (медиана и минимум нескольких запусков), объём памяти,
// выделенной за один анализ, и объём памяти, который занимает результат.
//
// Запуск из корня репозитория (только в конфигурации Release, иначе время не показательно):
//   dotnet run -c Release tools/AnalysisBenchmark.cs
//
// Результаты зависят от компьютера; последние измеренные значения — в docs/DEVELOPMENT.md.

using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text;
using TextCleaner.Core.Analysis;

int[] sizes = [10_000, 100_000, 1_000_000, 5_000_000];

// Типичный многоязычный текст: кириллица, латиница, эмодзи, другие письменности, ссылки,
// отдельные особенности (NBSP, ZWSP, CRLF); примерно одно замечание на 70 символов.
const string Typical =
    "Україна — держава у Східній Європі. П’ять об'єктів, північно-східний регіон, COVID-19.\r\n"
    + "Россия, «ёлка», объём — 15\u00A0км. The quick brown fox jumps over the lazy dog; e-mail: user@example.com.\r\n"
    + "Emoji 😀 👨‍👩‍👧 ❤️ and math ∑ ≤ × ±; Ελληνικά, עברית, العربية, हिन्दी, 中文, 日本語.\r\n"
    + "See https://example.org/path?x=1 and doi:10.1000/xyz123. Сло\u200Bво с невидимым символом.\r\n\r\n";

// Текст без замечаний: обычная проза с переносами одного вида.
const string Clean =
    "Мова — це не лише засіб спілкування, а й спосіб мислення. Кожне слово має історію.\r\n"
    + "Язык развивается вместе с обществом, и словари фиксируют лишь часть этого процесса.\r\n"
    + "Language is a living system; dictionaries record only a part of its history.\r\n";

// Плотный текст: особенность Unicode почти в каждом слове (наихудший случай для числа замечаний).
const string Dense =
    "Сло\u200Bво сло\u00ADво  два\u00A0слова e\u0301 \u202Eabc\u202C a\u2009b x\uFEFFy \u0007 \u2066z\u2069 tail \n"
    + "\u0430\u0306 \u3000 ok\u200D \u2028 конец\u200B\r";

(string Name, string Unit)[] profiles =
[
    ("Типичный многоязычный текст", Typical),
    ("Текст без замечаний", Clean),
    ("Плотный текст (особенность почти в каждом слове)", Dense),
];

var analyzer = new TextAnalyzer();

// Прогрев: JIT-компиляция и загрузка справочных данных Unicode не входят в замеры
foreach (var (_, unit) in profiles)
{
    analyzer.Analyze(Repeat(unit, 200_000));
}

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Дата: {DateTime.Now:yyyy-MM-dd HH:mm}"));
Console.WriteLine($".NET: {Environment.Version}; ОС: {Environment.OSVersion.VersionString}; логических процессоров: {Environment.ProcessorCount}");
Console.WriteLine($"Процессор: {GetProcessorName()}");
Console.WriteLine($"Сборка мусора: {(GCSettings.IsServerGC ? "серверная" : "рабочей станции")}, {GCSettings.LatencyMode}");
Console.WriteLine($"Версия данных Unicode: {analyzer.UnicodeVersion}");
Console.WriteLine();

foreach (var (name, unit) in profiles)
{
    Console.WriteLine($"### {name}");
    Console.WriteLine();
    Console.WriteLine("| Размер, символов | Время, мс (медиана) | Время, мс (минимум) | Запусков | Замечаний | Выделено за анализ, МБ | Занимает результат, МБ |");
    Console.WriteLine("|---:|---:|---:|---:|---:|---:|---:|");

    foreach (var size in sizes)
    {
        var text = Repeat(unit, size);
        var runs = size >= 1_000_000 ? 5 : 15;
        var times = new double[runs];
        long allocated = 0;
        long retained = 0;
        var issueCount = 0;

        for (var run = 0; run < runs; run++)
        {
            CollectGarbage();
            var memoryBefore = GC.GetTotalMemory(forceFullCollection: true);
            var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);

            var stopwatch = Stopwatch.StartNew();
            var result = analyzer.Analyze(text);
            stopwatch.Stop();

            allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
            // Небольшие отрицательные значения — погрешность измерения, а не освобождённая память
            retained = Math.Max(0, GC.GetTotalMemory(forceFullCollection: true) - memoryBefore);
            times[run] = stopwatch.Elapsed.TotalMilliseconds;
            issueCount = result.Issues.Count;
            GC.KeepAlive(result);
        }

        Array.Sort(times);
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"| {size:N0} | {times[runs / 2]:F1} | {times[0]:F1} | {runs} | {issueCount:N0} | {allocated / 1048576.0:F1} | {retained / 1048576.0:F1} |"));
    }

    Console.WriteLine();
}

static string Repeat(string unit, int length)
{
    var builder = new StringBuilder(length + unit.Length);
    while (builder.Length < length)
    {
        builder.Append(unit);
    }

    // Обрезка может разделить суррогатную пару или CRLF — это тоже допустимый ввод анализатора
    return builder.ToString(0, length);
}

static void CollectGarbage()
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
}

static string GetProcessorName()
{
    if (!OperatingSystem.IsWindows())
    {
        return "не определён";
    }

    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
    return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "не определён";
}
