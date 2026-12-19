using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ICSharpCode.AvalonEdit.Document;
using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Desktop.ViewModels;

/// <summary>
/// Модель представления главного окна.
/// </summary>
/// <remarks>
/// <para>
/// Содержит состояние интерфейса (документы текстовых панелей, выбранный профиль) и запуск анализа исходного
/// текста. Алгоритмы анализа находятся в ядре (<see cref="TextAnalyzer"/>, интерфейс <see cref="ITextAnalyzer"/>),
/// модель представления только вызывает их и хранит результат.
/// </para>
/// <para>
/// Анализ выполняется в фоновом потоке над неизменяемым снимком документа, поэтому интерфейс не блокируется.
/// Любое изменение исходного текста отменяет выполняющийся анализ и сбрасывает результаты: показанные
/// замечания всегда относятся к тексту, который сейчас находится в поле. Профиль на анализ не влияет,
/// поле обработанного текста не заполняется.
/// </para>
/// </remarks>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly ITextAnalyzer _analyzer;

    /// <summary>Номер версии исходного текста; увеличивается при каждом изменении.</summary>
    private int _sourceRevision;

    /// <summary>Создаёт модель представления с анализатором по умолчанию (используется также дизайнером XAML).</summary>
    public MainWindowViewModel()
        : this(new TextAnalyzer())
    {
    }

    /// <summary>Создаёт модель представления.</summary>
    /// <param name="analyzer">Анализатор текста.</param>
    public MainWindowViewModel(ITextAnalyzer analyzer)
    {
        ArgumentNullException.ThrowIfNull(analyzer);

        _analyzer = analyzer;
        SelectedProfile = ProcessingProfileKind.Standard;

        SourceDocument.TextChanged += OnSourceTextChanged;
        ResultDocument.TextChanged += OnResultTextChanged;
    }

    /// <summary>
    /// Документ поля исходного текста.
    /// </summary>
    /// <remarks>
    /// Используется модель документа AvalonEdit, а не строка: она не копирует весь текст при каждом
    /// изменении и позволяет получить неизменяемый снимок текста для анализа в фоновом потоке.
    /// </remarks>
    public TextDocument SourceDocument { get; } = new();

    /// <summary>
    /// Документ поля обработанного текста (только для чтения в интерфейсе). На этапе 2 остаётся пустым.
    /// </summary>
    public TextDocument ResultDocument { get; } = new();

    /// <summary>
    /// Выбранный профиль обработки. На этапе 2 не влияет ни на анализ, ни на результат.
    /// </summary>
    [ObservableProperty]
    public partial ProcessingProfileKind SelectedProfile { get; set; }

    /// <summary>Состояние анализа.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnalysisRunning))]
    public partial AnalysisState AnalysisState { get; private set; }

    /// <summary>Результат последнего анализа текущего текста или <see langword="null"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Issues), nameof(Statistics), nameof(LineBreakSummary), nameof(IssueCount),
        nameof(CriticalCount), nameof(WarningCount), nameof(InformationCount), nameof(IssueCategoryCounts),
        nameof(HasResult), nameof(HasIssues), nameof(HasNoIssues))]
    public partial TextAnalysisResult? AnalysisResult { get; private set; }

    /// <summary>
    /// Длительность последнего анализа в миллисекундах (вместе с получением снимка текста и переключением потоков)
    /// или <see langword="null"/>, если результата нет.
    /// </summary>
    [ObservableProperty]
    public partial long? AnalysisElapsedMilliseconds { get; private set; }

    /// <summary>Сообщение об ошибке последнего анализа, если он завершился ошибкой.</summary>
    [ObservableProperty]
    public partial string? AnalysisErrorMessage { get; private set; }

    /// <summary>Замечание, выбранное в списке.</summary>
    [ObservableProperty]
    public partial AnalysisIssue? SelectedIssue { get; set; }

    /// <summary>Анализ выполняется.</summary>
    public bool IsAnalysisRunning => AnalysisState == AnalysisState.Running;

    /// <summary>Есть результат анализа текущего текста.</summary>
    public bool HasResult => AnalysisResult is not null;

    /// <summary>Анализ выполнен и найдены замечания.</summary>
    public bool HasIssues => AnalysisResult is { Issues.Count: > 0 };

    /// <summary>Анализ выполнен и замечаний нет.</summary>
    public bool HasNoIssues => AnalysisResult is { Issues.Count: 0 };

    /// <summary>Замечания последнего анализа (пустой список, если анализа нет).</summary>
    public IReadOnlyList<AnalysisIssue> Issues => AnalysisResult?.Issues ?? [];

    /// <summary>Статистика последнего анализа или <see langword="null"/>.</summary>
    public TextStatistics? Statistics => AnalysisResult?.Statistics;

    /// <summary>Число замечаний или <see langword="null"/>, если анализа нет.</summary>
    public int? IssueCount => AnalysisResult?.Statistics.Issues.Total;

    /// <summary>Число критических замечаний или <see langword="null"/>, если анализа нет.</summary>
    public int? CriticalCount => AnalysisResult?.Statistics.Issues.BySeverity[IssueSeverity.Critical];

    /// <summary>Число предупреждений или <see langword="null"/>, если анализа нет.</summary>
    public int? WarningCount => AnalysisResult?.Statistics.Issues.BySeverity[IssueSeverity.Warning];

    /// <summary>Число информационных замечаний или <see langword="null"/>, если анализа нет.</summary>
    public int? InformationCount => AnalysisResult?.Statistics.Issues.BySeverity[IssueSeverity.Information];

    /// <summary>Число замечаний по категориям; только категории, в которых есть замечания, в порядке перечисления.</summary>
    public IReadOnlyList<KeyValuePair<IssueCategory, int>> IssueCategoryCounts =>
        AnalysisResult?.Statistics.Issues.ByCategory.Where(pair => pair.Value > 0).ToArray() ?? [];

    /// <summary>
    /// Использованные варианты переноса строк с их числом, например «CRLF 12 · LF 1»,
    /// или <see langword="null"/>, если анализа нет или переносов нет.
    /// </summary>
    public string? LineBreakSummary
    {
        get
        {
            var counts = AnalysisResult?.Statistics.LineBreaks;
            if (counts is null || counts.Total == 0)
            {
                return null;
            }

            (string Label, int Count)[] kinds =
            [
                ("CRLF", counts.CarriageReturnLineFeed), ("LF", counts.LineFeed), ("CR", counts.CarriageReturn),
                ("NEL", counts.NextLine), ("LS", counts.LineSeparator), ("PS", counts.ParagraphSeparator),
            ];
            return string.Join(" · ", kinds.Where(kind => kind.Count > 0)
                .Select(kind => string.Create(CultureInfo.CurrentCulture, $"{kind.Label} {kind.Count:N0}")));
        }
    }

    /// <summary>Версия встроенных данных Unicode, например «16.0.0».</summary>
    public string UnicodeVersion => _analyzer.UnicodeVersion;

    /// <summary>
    /// Поле исходного текста пусто (используется для показа подсказки).
    /// </summary>
    public bool IsSourceEmpty => SourceDocument.TextLength == 0;

    /// <summary>
    /// Поле обработанного текста пусто (используется для показа подсказки).
    /// </summary>
    public bool IsResultEmpty => ResultDocument.TextLength == 0;

    /// <summary>
    /// Анализирует исходный текст в фоновом потоке. Если текст изменится до завершения анализа,
    /// анализ отменяется, а его результат не показывается.
    /// </summary>
    [RelayCommand(IncludeCancelCommand = true, CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        var revision = _sourceRevision;

        // Снимок документа неизменяем и может читаться из другого потока; сам документ — нет.
        var snapshot = SourceDocument.CreateSnapshot();

        ResetResult();
        AnalysisState = AnalysisState.Running;

        try
        {
            var stopwatch = Stopwatch.StartNew();
            var result = await Task.Run(() => _analyzer.Analyze(snapshot.Text, cancellationToken), cancellationToken);
            stopwatch.Stop();

            // Пока анализ выполнялся, текст мог измениться: тогда результат относится к прежнему тексту и не
            // показывается (состояние уже «устарел»). Если отмену запросили, когда анализ успел завершиться,
            // результат тоже не показывается: пользователь отказался от него.
            if (revision != _sourceRevision)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            AnalysisElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
            AnalysisResult = result;
            AnalysisState = AnalysisState.Completed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (revision == _sourceRevision)
            {
                AnalysisState = AnalysisState.Canceled;
            }
        }
#pragma warning disable CA1031 // Любая ошибка анализа показывается пользователю, а не завершает приложение.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            if (revision == _sourceRevision)
            {
                AnalysisErrorMessage = exception.Message;
                AnalysisState = AnalysisState.Failed;
            }
        }
    }

    private bool CanAnalyze() => !IsSourceEmpty;

    /// <summary>
    /// Очищает оба текстовых поля. Действие можно отменить в поле исходного текста (Ctrl+Z).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        SourceDocument.Text = string.Empty;
        ResultDocument.Text = string.Empty;
    }

    private bool CanClear() => !IsSourceEmpty || !IsResultEmpty;

    private void OnSourceTextChanged(object? sender, EventArgs e)
    {
        _sourceRevision++;
        if (AnalyzeCommand.IsRunning)
        {
            AnalyzeCommand.Cancel();
        }

        // Результаты, отменённый анализ и ошибка относятся к прежнему тексту.
        if (IsSourceEmpty)
        {
            ResetResult();
            AnalysisState = AnalysisState.NotStarted;
        }
        else if (AnalysisState is AnalysisState.Running or AnalysisState.Completed or AnalysisState.Failed)
        {
            ResetResult();
            AnalysisState = AnalysisState.Outdated;
        }

        OnPropertyChanged(nameof(IsSourceEmpty));
        ClearCommand.NotifyCanExecuteChanged();
        AnalyzeCommand.NotifyCanExecuteChanged();
    }

    private void ResetResult()
    {
        SelectedIssue = null;
        AnalysisResult = null;
        AnalysisElapsedMilliseconds = null;
        AnalysisErrorMessage = null;
    }

    private void OnResultTextChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsResultEmpty));
        ClearCommand.NotifyCanExecuteChanged();
    }
}
