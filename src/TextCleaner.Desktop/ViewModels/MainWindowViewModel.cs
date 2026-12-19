using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ICSharpCode.AvalonEdit.Document;
using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Pipeline;
using TextCleaner.Core.Profiles;
using TextCleaner.Infrastructure.Clipboard;
using TextCleaner.Infrastructure.Settings;

namespace TextCleaner.Desktop.ViewModels;

/// <summary>
/// Модель представления главного окна.
/// </summary>
/// <remarks>
/// <para>
/// Содержит состояние интерфейса (документы текстовых панелей, выбранный профиль), запуск анализа и обработки
/// исходного текста, команды буфера обмена. Алгоритмы находятся в ядре (<see cref="ITextAnalyzer"/>,
/// <see cref="ITextProcessor"/>), доступ к буферу обмена и хранение настроек — в инфраструктуре
/// (<see cref="IClipboardService"/>, <see cref="UserSettingsStore"/>); модель представления только вызывает их
/// и хранит результаты.
/// </para>
/// <para>
/// Анализ и обработка выполняются в фоновом потоке над неизменяемым снимком документа, поэтому интерфейс
/// не блокируется; одновременно выполняется только одна из этих операций. Любое изменение исходного текста
/// отменяет выполняющуюся операцию и сбрасывает результаты: показанные замечания и обработанный текст всегда
/// относятся к тексту, который сейчас находится в поле. Изменение профиля сбрасывает только результат обработки:
/// на анализ профиль не влияет.
/// </para>
/// </remarks>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly ITextAnalyzer _analyzer;
    private readonly ITextProcessor _processor;
    private readonly IClipboardService _clipboard;
    private readonly UserSettingsStore? _settingsStore;

    /// <summary>Номер версии исходного текста; увеличивается при каждом изменении.</summary>
    private int _sourceRevision;

    /// <summary>Создаёт модель представления с сервисами по умолчанию (используется также дизайнером XAML).</summary>
    public MainWindowViewModel()
        : this(new TextAnalyzer())
    {
    }

    /// <summary>Создаёт модель представления.</summary>
    /// <param name="analyzer">Анализатор текста.</param>
    /// <param name="processor">Обработчик текста; по умолчанию — <see cref="TextProcessor"/>.</param>
    /// <param name="clipboard">Буфер обмена; по умолчанию — системный (<see cref="WindowsClipboardService"/>).</param>
    /// <param name="settingsStore">
    /// Хранилище настроек; если не задано, действуют значения по умолчанию и изменения не сохраняются.
    /// </param>
    public MainWindowViewModel(
        ITextAnalyzer analyzer,
        ITextProcessor? processor = null,
        IClipboardService? clipboard = null,
        UserSettingsStore? settingsStore = null)
    {
        ArgumentNullException.ThrowIfNull(analyzer);

        _analyzer = analyzer;
        _processor = processor ?? new TextProcessor();
        _clipboard = clipboard ?? new WindowsClipboardService();

        // Хранилище подключается после восстановления значений, иначе они тут же записывались бы обратно.
        // Профиль, который приложение не поддерживает, мог попасть в файл только извне.
        var settings = settingsStore?.Load() ?? new UserSettings();
        SelectedProfile = IsSupported(settings.Profile) ? settings.Profile : ProcessingProfileKind.Standard;
        AutoProcessOnPaste = settings.AutoProcessOnPaste;
        _settingsStore = settingsStore;

        // Поле результата только для чтения: история изменений не нужна и удерживала бы в памяти прежние результаты.
        ResultDocument.UndoStack.SizeLimit = 0;

        SourceDocument.TextChanged += OnSourceTextChanged;
        ResultDocument.TextChanged += OnResultTextChanged;
    }

    /// <summary>
    /// Текст из буфера обмена нужно вставить в поле исходного текста. Вставку выполняет представление:
    /// положение курсора и выделение известны только ему.
    /// </summary>
    public event EventHandler<string>? PasteRequested;

    /// <summary>
    /// Документ поля исходного текста.
    /// </summary>
    /// <remarks>
    /// Используется модель документа AvalonEdit, а не строка: она не копирует весь текст при каждом
    /// изменении и позволяет получить неизменяемый снимок текста для анализа в фоновом потоке.
    /// </remarks>
    public TextDocument SourceDocument { get; } = new();

    /// <summary>
    /// Документ поля обработанного текста (только для чтения в интерфейсе): результат последней обработки
    /// текущего текста выбранным профилем.
    /// </summary>
    public TextDocument ResultDocument { get; } = new();

    /// <summary>
    /// Выбранный профиль обработки. Поддерживаются <see cref="ProcessingProfileKind.Safe"/> и
    /// <see cref="ProcessingProfileKind.Standard"/>; на анализ профиль не влияет.
    /// </summary>
    [ObservableProperty]
    public partial ProcessingProfileKind SelectedProfile { get; set; }

    /// <summary>Обрабатывать текст выбранным профилем сразу после вставки.</summary>
    [ObservableProperty]
    public partial bool AutoProcessOnPaste { get; set; }

    /// <summary>Состояние анализа.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnalysisRunning), nameof(IsBusy))]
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

    /// <summary>Состояние обработки.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProcessingRunning), nameof(IsBusy))]
    public partial ProcessingState ProcessingState { get; private set; }

    /// <summary>Результат последней обработки текущего текста выбранным профилем или <see langword="null"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FixCount), nameof(RemovedCount), nameof(ReplacedCount))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial ProcessingResult? ProcessingResult { get; private set; }

    /// <summary>Сообщение об ошибке последней обработки, если она завершилась ошибкой.</summary>
    [ObservableProperty]
    public partial string? ProcessingErrorMessage { get; private set; }

    /// <summary>Итог последней вставки или копирования; сбрасывается при изменении текста или результата.</summary>
    [ObservableProperty]
    public partial ClipboardStatus ClipboardStatus { get; private set; }

    /// <summary>Анализ выполняется.</summary>
    public bool IsAnalysisRunning => AnalysisState == AnalysisState.Running;

    /// <summary>Обработка выполняется.</summary>
    public bool IsProcessingRunning => ProcessingState == ProcessingState.Running;

    /// <summary>Выполняется анализ или обработка; их можно отменить.</summary>
    public bool IsBusy => IsAnalysisRunning || IsProcessingRunning;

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

    /// <summary>Число исправлений последней обработки или <see langword="null"/>, если обработки нет.</summary>
    public int? FixCount => ProcessingResult?.Edits.Count;

    /// <summary>Число удалённых символов (кодовых точек) или <see langword="null"/>, если обработки нет.</summary>
    public int? RemovedCount => ProcessingResult?.RemovedCount;

    /// <summary>Число заменённых символов (кодовых точек) или <see langword="null"/>, если обработки нет.</summary>
    public int? ReplacedCount => ProcessingResult?.ReplacedCount;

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
        try
        {
            await AnalyzeCurrentTextAsync(revision, cancellationToken);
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

    private bool CanAnalyze() => !IsSourceEmpty && !IsProcessingRunning;

    /// <summary>
    /// Обрабатывает исходный текст выбранным профилем в фоновом потоке и показывает результат в поле
    /// обработанного текста. Если актуального результата анализа нет, сначала анализирует текст (результат
    /// анализа показывается, как после команды «Анализировать»). Если текст или профиль изменится до завершения,
    /// обработка отменяется, а её результат не показывается.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanProcess))]
    private async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var revision = _sourceRevision;
        var profile = SelectedProfile;

        ResetProcessingResult();
        ProcessingState = ProcessingState.Running;

        try
        {
            if ((AnalysisResult ?? await AnalyzeCurrentTextAsync(revision, cancellationToken)) is not { } analysis)
            {
                return;
            }

            var result = await Task.Run(() => _processor.Process(analysis, profile, cancellationToken), cancellationToken);

            // Пока шла обработка, текст или профиль могли измениться: тогда результат относится к прежним данным
            // и не показывается. Если отмену запросили, когда обработка успела завершиться, результат тоже
            // не показывается: пользователь отказался от него.
            if (revision != _sourceRevision)
            {
                return;
            }

            if (profile != SelectedProfile)
            {
                ProcessingState = ProcessingState.Outdated;
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            ResultDocument.Text = result.Text;
            ProcessingResult = result;
            ProcessingState = ProcessingState.Completed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (revision == _sourceRevision)
            {
                if (AnalysisState == AnalysisState.Running)
                {
                    AnalysisState = AnalysisState.Canceled;
                }

                ProcessingState = profile == SelectedProfile ? ProcessingState.Canceled : ProcessingState.Outdated;
            }
        }
#pragma warning disable CA1031 // Любая ошибка обработки показывается пользователю, а не завершает приложение.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            if (revision == _sourceRevision)
            {
                if (AnalysisState == AnalysisState.Running)
                {
                    AnalysisErrorMessage = exception.Message;
                    AnalysisState = AnalysisState.Failed;
                }

                ProcessingErrorMessage = exception.Message;
                ProcessingState = ProcessingState.Failed;
            }
        }
    }

    private bool CanProcess() => !IsSourceEmpty && !IsBusy && IsSupported(SelectedProfile);

    /// <summary>Профили «Академический» и «Пользовательский» не реализованы.</summary>
    private static bool IsSupported(ProcessingProfileKind profile) =>
        profile is ProcessingProfileKind.Safe or ProcessingProfileKind.Standard;

    /// <summary>Отменяет выполняющийся анализ или обработку (Esc).</summary>
    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel()
    {
        if (AnalyzeCommand.IsRunning)
        {
            AnalyzeCommand.Cancel();
        }

        if (ProcessCommand.IsRunning)
        {
            ProcessCommand.Cancel();
        }
    }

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

    /// <summary>
    /// Вставляет обычный текст из буфера обмена в поле исходного текста (см. <see cref="PasteRequested"/>)
    /// и, если включено <see cref="AutoProcessOnPaste"/>, запускает обработку.
    /// </summary>
    [RelayCommand]
    private void Paste()
    {
        string? text;
        try
        {
            text = _clipboard.GetText();
        }
        catch (ExternalException)
        {
            ClipboardStatus = ClipboardStatus.PasteFailed;
            return;
        }

        if (text is null)
        {
            ClipboardStatus = ClipboardStatus.NothingToPaste;
            return;
        }

        ClipboardStatus = ClipboardStatus.None;
        var revision = _sourceRevision;
        PasteRequested?.Invoke(this, text);

        // Вставка уже отменила прежнюю операцию. Отменённая команда могла ещё не завершиться, поэтому проверяется
        // состояние, а не ProcessCommand.CanExecute: результат прежнего текста всё равно не будет показан.
        if (AutoProcessOnPaste && revision != _sourceRevision && CanProcess())
        {
            ProcessCommand.Execute(null);
        }
    }

    /// <summary>
    /// Сообщает, что представление отказалось вставить текст: поле не может показать такую длинную строку без зависания.
    /// </summary>
    public void ReportLineTooLong() => ClipboardStatus = ClipboardStatus.LineTooLong;

    /// <summary>Копирует весь обработанный текст в буфер обмена. Без результата обработки команда недоступна.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy()
    {
        if (ProcessingResult is not { } result)
        {
            return;
        }

        try
        {
            _clipboard.SetText(result.Text);
            ClipboardStatus = ClipboardStatus.Copied;
        }
        catch (ExternalException)
        {
            ClipboardStatus = ClipboardStatus.CopyFailed;
        }
    }

    /// <summary>Пустой результат не копируется: он только стёр бы содержимое буфера обмена.</summary>
    private bool CanCopy() => ProcessingResult is { Text.Length: > 0 };

    /// <summary>
    /// Анализирует текущий текст в фоновом потоке и показывает результат. Возвращает <see langword="null"/>,
    /// если текст изменился, пока шёл анализ: результат относится к прежнему тексту и не показывается
    /// (состояние уже «устарел»). Если отмену запросили, когда анализ успел завершиться, результат тоже
    /// не показывается.
    /// </summary>
    private async Task<TextAnalysisResult?> AnalyzeCurrentTextAsync(int revision, CancellationToken cancellationToken)
    {
        // Снимок документа неизменяем и может читаться из другого потока; сам документ — нет.
        var snapshot = SourceDocument.CreateSnapshot();

        ResetResult();
        AnalysisState = AnalysisState.Running;

        var stopwatch = Stopwatch.StartNew();
        var result = await Task.Run(() => _analyzer.Analyze(snapshot.Text, cancellationToken), cancellationToken);
        stopwatch.Stop();

        if (revision != _sourceRevision)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        AnalysisElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
        AnalysisResult = result;
        AnalysisState = AnalysisState.Completed;
        return result;
    }

    private void OnSourceTextChanged(object? sender, EventArgs e)
    {
        _sourceRevision++;
        ClipboardStatus = ClipboardStatus.None;
        if (AnalyzeCommand.IsRunning)
        {
            AnalyzeCommand.Cancel();
        }

        if (ProcessCommand.IsRunning)
        {
            ProcessCommand.Cancel();
        }

        // Результаты, отменённые операции и ошибки относятся к прежнему тексту.
        if (IsSourceEmpty)
        {
            ResetResult();
            AnalysisState = AnalysisState.NotStarted;
            ResetProcessingResult();
            ProcessingState = ProcessingState.NotStarted;
        }
        else
        {
            if (AnalysisState is AnalysisState.Running or AnalysisState.Completed or AnalysisState.Failed)
            {
                ResetResult();
                AnalysisState = AnalysisState.Outdated;
            }

            if (ProcessingState is ProcessingState.Running or ProcessingState.Completed or ProcessingState.Failed)
            {
                ResetProcessingResult();
                ProcessingState = ProcessingState.Outdated;
            }
        }

        OnPropertyChanged(nameof(IsSourceEmpty));
        ClearCommand.NotifyCanExecuteChanged();
        AnalyzeCommand.NotifyCanExecuteChanged();
        ProcessCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedProfileChanged(ProcessingProfileKind value)
    {
        // Результат обработки относится к прежнему профилю. Выполняющаяся обработка отменяется, и её состояние
        // меняется, когда она завершится: до этого не начинается другая операция.
        if (ProcessCommand.IsRunning)
        {
            ProcessCommand.Cancel();
        }
        else if (ProcessingState is ProcessingState.Completed or ProcessingState.Failed)
        {
            ResetProcessingResult();
            ProcessingState = ProcessingState.Outdated;
        }

        ProcessCommand.NotifyCanExecuteChanged();
        SaveSettings();
    }

    partial void OnAutoProcessOnPasteChanged(bool value) => SaveSettings();

    private void SaveSettings() => _settingsStore?.Save(
        new UserSettings { Profile = SelectedProfile, AutoProcessOnPaste = AutoProcessOnPaste });

    partial void OnAnalysisStateChanged(AnalysisState value) => NotifyOperationCommandsChanged();

    partial void OnProcessingStateChanged(ProcessingState value) => NotifyOperationCommandsChanged();

    /// <summary>Анализ и обработка не выполняются одновременно; отмена доступна, пока одна из них выполняется.</summary>
    private void NotifyOperationCommandsChanged()
    {
        AnalyzeCommand.NotifyCanExecuteChanged();
        ProcessCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    private void ResetResult()
    {
        SelectedIssue = null;
        AnalysisResult = null;
        AnalysisElapsedMilliseconds = null;
        AnalysisErrorMessage = null;
    }

    private void ResetProcessingResult()
    {
        ProcessingResult = null;
        ProcessingErrorMessage = null;
        ClipboardStatus = ClipboardStatus.None;
        if (ResultDocument.TextLength > 0)
        {
            ResultDocument.Text = string.Empty;
        }
    }

    private void OnResultTextChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsResultEmpty));
        ClearCommand.NotifyCanExecuteChanged();
    }
}
