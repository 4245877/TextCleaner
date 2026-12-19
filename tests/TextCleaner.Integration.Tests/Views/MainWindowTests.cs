using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Profiles;
using TextCleaner.Desktop;
using TextCleaner.Desktop.Converters;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Desktop.Views;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.Views;

/// <summary>
/// Главное окно загружается с ресурсами приложения (стили, строки, тема) и показывает результат анализа:
/// список замечаний, статистику, подписи из ресурсов; выбор замечания выделяет его фрагмент в исходном тексте;
/// обработка выводит очищенный текст в поле обработанного текста; «Вставить» и «Копировать» работают с буфером обмена;
/// вставленный текст обрабатывается автоматически; очень длинные строки не подвешивают окно.
/// </summary>
/// <remarks>
/// Окно не показывается на экране: разметка измеряется и упорядочивается вручную. Объект приложения WPF
/// можно создать только один раз за процесс, поэтому все проверки окна собраны в одном тесте.
/// </remarks>
public sealed class MainWindowTests
{
    private const string SampleText = "Первая\u200Bстрока\r\nвторая\u00A0строка\n";

    [Fact]
    public void MainWindow_WorksWithApplicationResources()
    {
        StaDispatcher.Run(async () =>
        {
            var application = new App();
            application.InitializeComponent();

            await CheckAnalysisAndProcessingAsync(application);
            await CheckPasteAndCopyAsync(application);
            await CheckAutoProcessingAsync();
            await CheckLongLinesAsync(application);
        });
    }

    private static async Task CheckAnalysisAndProcessingAsync(App application)
    {
        var viewModel = new MainWindowViewModel(new TextAnalyzer(), clipboard: new FakeClipboard());
        var window = new MainWindow(viewModel);
        try
        {
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.AnalyzeCommand.ExecuteAsync(null);
            Layout(window);

            var list = (ListView)window.FindName("IssuesList");
            var editor = (TextEditor)window.FindName("SourceEditor");
            Assert.Equal(Visibility.Visible, list.Visibility);
            Assert.Equal(viewModel.Issues.Count, list.Items.Count);

            // Выбор замечания выделяет его фрагмент в исходном тексте и не изменяет текст
            var issue = viewModel.Issues.First(candidate => candidate.RuleId == "invisible.zero-width-space");
            list.SelectedItem = issue;
            Assert.Same(issue, viewModel.SelectedIssue);
            Assert.Equal(issue.Span.Start, editor.SelectionStart);
            Assert.Equal(issue.Span.Length, editor.SelectionLength);
            Assert.Equal(SampleText, editor.Document.Text);

            // Подписи берутся из ресурсов, числа — из статистики анализа
            var status = FindText(window, "AnalysisStatus");
            Assert.Equal((string)application.FindResource("Analysis.Status.Completed"), status);
            Assert.Contains(viewModel.Statistics!.GraphemeCount.ToString(CultureInfo.InvariantCulture),
                FindText(window, "SourceCharacterCount"), StringComparison.Ordinal);

            var converter = new EnumToResourceConverter();
            Assert.Equal("Предупреждение", converter.Convert(IssueSeverity.Warning, typeof(string), null, CultureInfo.CurrentCulture));
            Assert.All(Enum.GetValues<IssueCategory>(), category => Assert.NotEqual(
                category.ToString(), converter.Convert(category, typeof(string), null, CultureInfo.CurrentCulture)));
            var toolTip = (string?)new IssueToolTipConverter().Convert(issue, typeof(string), null, CultureInfo.CurrentCulture);
            Assert.NotNull(toolTip);
            Assert.Contains("ZERO WIDTH SPACE", toolTip, StringComparison.Ordinal);
            Assert.Contains("Правило: invisible.zero-width-space", toolTip, StringComparison.Ordinal);
            Assert.Contains("Строка 1, столбец 7; смещение 6, длина 1", toolTip, StringComparison.Ordinal);

            // «Обработать» доступна; предлагаются только реализованные профили, выбран стандартный
            Assert.True(FindElement<Button>(window, "ProcessButton").IsEnabled);
            var profiles = FindElement<ComboBox>(window, "ProfileSelector");
            Assert.Equal(ProcessingProfileKind.Standard, profiles.SelectedValue);
            Assert.Equal(
                [ProcessingProfileKind.Safe, ProcessingProfileKind.Standard],
                profiles.Items.Cast<ComboBoxItem>().Select(item => item.Tag));

            // Обработка выводит очищенный текст в поле обработанного текста и не изменяет исходный текст:
            // пробел нулевой ширины между буквами остаётся (иначе слова склеятся), неразрывный пробел заменяется
            await viewModel.ProcessCommand.ExecuteAsync(null);
            Layout(window);
            var resultEditor = FindElement<TextEditor>(window, "ResultEditor");
            Assert.Equal("Первая\u200Bстрока\r\nвторая строка\n", resultEditor.Document.Text);
            Assert.Equal(SampleText, editor.Document.Text);
            Assert.Equal((string)application.FindResource("Processing.Status.Completed"), FindText(window, "ProcessingStatus"));
            Assert.Contains("1", FindText(window, "FixCount"), StringComparison.Ordinal);
            Assert.Contains(viewModel.ProcessingResult!.GraphemeCount.ToString(CultureInfo.InvariantCulture),
                FindText(window, "ResultCharacterCount"), StringComparison.Ordinal);

            // Изменение текста сбрасывает список, статистику и результат обработки
            viewModel.SourceDocument.Insert(0, "!");
            Layout(window);
            var noValue = (string)application.FindResource("Common.NoValue");
            Assert.Equal(Visibility.Collapsed, list.Visibility);
            Assert.Equal((string)application.FindResource("Analysis.Status.Outdated"), FindText(window, "AnalysisStatus"));
            Assert.Contains(noValue, FindText(window, "SourceCharacterCount"), StringComparison.Ordinal);
            Assert.Equal(string.Empty, resultEditor.Document.Text);
            Assert.Equal((string)application.FindResource("Processing.Status.Outdated"), FindText(window, "ProcessingStatus"));
            Assert.Contains(noValue, FindText(window, "FixCount"), StringComparison.Ordinal);
            Assert.Contains(noValue, FindText(window, "ResultCharacterCount"), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task CheckPasteAndCopyAsync(App application)
    {
        var clipboard = new FakeClipboard { Text = "\u0043истема\u00A0управління\nперс\u006Fналом" };
        var viewModel = new MainWindowViewModel(new TextAnalyzer(), clipboard: clipboard);
        var window = new MainWindow(viewModel);
        try
        {
            const string Initial = "Початок.\r\nXXX\r\n";
            const string Pasted = "Початок.\r\n\u0043истема\u00A0управління\r\nперс\u006Fналом\r\n";
            viewModel.SourceDocument.Text = Initial;
            Layout(window);
            var editor = (TextEditor)window.FindName("SourceEditor");
            var paste = FindElement<Button>(window, "PasteButton");
            var copy = FindElement<Button>(window, "CopyButton");
            Assert.True(paste.IsEnabled);
            Assert.False(copy.IsEnabled);

            // Вставка вместо выделения: переносы строк приводятся к принятым в документе, курсор — после вставленного текста
            editor.Select(Initial.IndexOf('X', StringComparison.Ordinal), 3);
            await ClickAsync(paste);
            Assert.Equal(Pasted, editor.Document.Text);
            Assert.Equal(Pasted.Length - 2, editor.CaretOffset);
            Assert.Equal(0, editor.SelectionLength);

            // Вставка отменяется одним шагом
            Assert.True(editor.Undo());
            Assert.Equal(Initial, editor.Document.Text);
            Assert.True(editor.Redo());
            Assert.Equal(Pasted, editor.Document.Text);

            // «Копировать» доступна после обработки и копирует результат целиком
            await viewModel.ProcessCommand.ExecuteAsync(null);
            Assert.True(copy.IsEnabled);
            await ClickAsync(copy);
            Assert.Equal("Початок.\r\nСистема управління\r\nперсоналом\r\n", clipboard.Text);
            Assert.Equal((string)application.FindResource("Clipboard.Status.Copied"), FindText(window, "CopyStatus"));

            // Вставка без выделения — в позицию курсора
            clipboard.Text = "Ще ";
            editor.CaretOffset = 0;
            await ClickAsync(paste);
            Assert.Equal("Ще " + Pasted, editor.Document.Text);
            Assert.Equal(3, editor.CaretOffset);
            Assert.False(copy.IsEnabled);
            Assert.Equal(string.Empty, FindText(window, "CopyStatus"));

            // Занятый буфер обмена и буфер без текста: поле не изменяется, причина показана
            clipboard.IsBusy = true;
            await ClickAsync(paste);
            Assert.Equal((string)application.FindResource("Clipboard.Status.Unavailable"), FindText(window, "PasteStatus"));
            clipboard.IsBusy = false;
            clipboard.Text = null;
            await ClickAsync(paste);
            Assert.Equal((string)application.FindResource("Clipboard.Status.NothingToPaste"), FindText(window, "PasteStatus"));
            Assert.Equal("Ще " + Pasted, editor.Document.Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Кнопка «Вставить» и Ctrl+V запускают обработку ровно один раз на вставку.</summary>
    private static async Task CheckAutoProcessingAsync()
    {
        var clipboard = new FakeClipboard { Text = "Перший\u00A0рядок\n" };
        var analyzer = new GatedAnalyzer();
        analyzer.Release();
        var viewModel = new MainWindowViewModel(analyzer, clipboard: clipboard);
        var window = new MainWindow(viewModel);
        try
        {
            Layout(window);
            var editor = (TextEditor)window.FindName("SourceEditor");
            var resultEditor = (TextEditor)window.FindName("ResultEditor");
            var checkBox = FindElement<CheckBox>(window, "AutoProcessOnPasteCheckBox");
            Assert.True(checkBox.IsEnabled);
            Assert.False(checkBox.IsChecked);
            ((IToggleProvider)new CheckBoxAutomationPeer(checkBox)).Toggle();
            Assert.True(viewModel.AutoProcessOnPaste);

            await ClickAsync(FindElement<Button>(window, "PasteButton"));
            await viewModel.ProcessCommand.ExecutionTask!;
            Assert.Equal("Перший рядок\r\n", resultEditor.Document.Text);

            clipboard.Text = "Другий\u00A0рядок";
            PasteFromKeyboard(editor);
            await viewModel.ProcessCommand.ExecutionTask!;
            Assert.Equal("Перший\u00A0рядок\r\nДругий\u00A0рядок", editor.Document.Text);
            Assert.Equal("Перший рядок\r\nДругий рядок", resultEditor.Document.Text);

            Assert.Equal(["Перший\u00A0рядок\r\n", editor.Document.Text], analyzer.AnalyzedTexts);
            Assert.Equal("Другий\u00A0рядок", clipboard.Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// Для текста с длинной строкой перенос по ширине отключается раньше, чем редактор начнёт её форматировать,
    /// и включается снова, когда строки больше нет; слишком длинная строка не вставляется.
    /// </summary>
    private static async Task CheckLongLinesAsync(App application)
    {
        var clipboard = new FakeClipboard();
        var viewModel = new MainWindowViewModel(new TextAnalyzer(), clipboard: clipboard);
        var window = new MainWindow(viewModel);
        try
        {
            Layout(window);
            var editor = (TextEditor)window.FindName("SourceEditor");
            var resultEditor = (TextEditor)window.FindName("ResultEditor");
            Assert.Equal(string.Empty, FindText(window, "LongLineNotice"));

            var longLine = string.Concat(Enumerable.Repeat("слово\u00A0і ", 7_500));
            foreach (var text in new[] { longLine, string.Concat(Enumerable.Repeat("поле\t", 600)) })
            {
                clipboard.Text = "Абзац\r\n" + text;
                PasteFromKeyboard(editor);
                AssertNotWrapped(editor);
                Assert.Equal((string)application.FindResource("Source.LongLine.WrapDisabled"), FindText(window, "LongLineNotice"));

                await viewModel.ProcessCommand.ExecuteAsync(null);
                AssertNotWrapped(resultEditor);
                Assert.Equal(clipboard.Text, editor.Document.Text);

                // Отмена вставки возвращает перенос, повтор — снова отключает
                Assert.True(editor.Undo());
                Assert.True(editor.WordWrap);
                Assert.True(resultEditor.WordWrap);
                Assert.Equal(string.Empty, FindText(window, "LongLineNotice"));
                Assert.True(editor.Redo());
                AssertNotWrapped(editor);
                viewModel.ClearCommand.Execute(null);
                Assert.True(editor.WordWrap);
            }

            // Предел действует и для строки, которая станет слишком длинной вместе с текстом вокруг курсора
            var half = new string('я', 260_000);
            clipboard.Text = half;
            PasteFromKeyboard(editor);
            editor.CaretOffset = 100;
            PasteFromKeyboard(editor);
            Assert.Equal(half, editor.Document.Text);
            Assert.Equal(ClipboardStatus.LineTooLong, viewModel.ClipboardStatus);
            Assert.Equal((string)application.FindResource("Source.LongLine.NotPasted"), FindText(window, "LongLineNotice"));

            // Вместо выделенной строки такая же помещается, следом за переносом строки — тоже
            editor.SelectAll();
            clipboard.Text = half + "\n" + half;
            PasteFromKeyboard(editor);
            Assert.Equal(half + "\r\n" + half, editor.Document.Text);
            Assert.Equal(ClipboardStatus.None, viewModel.ClipboardStatus);

            // Перетаскивание мышью проверяется так же; обычный текст редактор вставляет сам
            Assert.False(Drop(editor, half));
            Assert.Equal(ClipboardStatus.LineTooLong, viewModel.ClipboardStatus);
            Assert.True(Drop(editor, "\r\n" + half));
        }
        finally
        {
            window.Close();
        }

        static bool Drop(TextEditor editor, string text)
        {
            var drop = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), true, DataFormats.UnicodeText);
            editor.TextArea.RaiseEvent(drop);
            return !drop.CommandCancelled;
        }

        static void AssertNotWrapped(TextEditor editor)
        {
            // Без переноса WPF делит строку только каждые несколько тысяч символов, с переносом — на сотни строк экрана
            var lastLine = editor.Document.GetLineByNumber(editor.LineCount);
            Assert.False(editor.WordWrap);
            Assert.InRange(editor.TextArea.TextView.GetOrConstructVisualLine(lastLine).TextLines.Count, 1, 10);
        }
    }

    /// <summary>
    /// Выполняет команду, которую редактор получает по Ctrl+V. Если окно её не перехватит, тест завершится ошибкой
    /// раньше, чем редактор обратится к настоящему буферу обмена.
    /// </summary>
    private static void PasteFromKeyboard(TextEditor editor)
    {
        ExecutedRoutedEventHandler fail = (_, e) =>
        {
            e.Handled = true;
            Assert.Fail("Команда вставки дошла до редактора.");
        };
        CommandManager.AddPreviewExecutedHandler(editor.TextArea, fail);
        try
        {
            ApplicationCommands.Paste.Execute(null, editor.TextArea);
        }
        finally
        {
            CommandManager.RemovePreviewExecutedHandler(editor.TextArea, fail);
        }
    }

    /// <summary>Нажимает кнопку так же, как программа экранного доступа: отключённая кнопка вызвала бы ошибку.</summary>
    private static async Task ClickAsync(Button button)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    private static void Layout(Window window)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1100, 750));
        root.Arrange(new Rect(0, 0, 1100, 750));
        root.UpdateLayout();
    }

    private static string FindText(Window window, string automationId)
    {
        // У TextBlock с элементами Run свойство Text пусто: текст собирается из элементов
        var textBlock = FindElement<TextBlock>(window, automationId);
        return textBlock.Inlines.Count == 0
            ? textBlock.Text
            : string.Concat(textBlock.Inlines.OfType<Run>().Select(run => run.Text));
    }

    private static T FindElement<T>(Window window, string automationId)
        where T : DependencyObject =>
        (T)(FindByAutomationId(window, automationId)
            ?? throw new InvalidOperationException($"Элемент {automationId} не найден."));

    private static DependencyObject? FindByAutomationId(DependencyObject root, string automationId)
    {
        if (string.Equals(AutomationProperties.GetAutomationId(root), automationId, StringComparison.Ordinal))
        {
            return root;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (FindByAutomationId(child, automationId) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
