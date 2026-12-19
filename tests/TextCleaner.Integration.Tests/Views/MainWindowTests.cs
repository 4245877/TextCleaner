using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using ICSharpCode.AvalonEdit;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Desktop;
using TextCleaner.Desktop.Converters;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Desktop.Views;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.Views;

/// <summary>
/// Главное окно загружается с ресурсами приложения (стили, строки, тема) и показывает результат анализа:
/// список замечаний, статистику, подписи из ресурсов; выбор замечания выделяет его фрагмент в исходном тексте.
/// </summary>
/// <remarks>
/// Окно не показывается на экране: разметка измеряется и упорядочивается вручную. Объект приложения WPF
/// можно создать только один раз за процесс, поэтому все проверки окна собраны в одном тесте.
/// </remarks>
public sealed class MainWindowTests
{
    private const string SampleText = "Первая\u200Bстрока\r\nвторая\u00A0строка\n";

    [Fact]
    public void MainWindow_ShowsAnalysisResult_AndSelectsIssueInSourceEditor()
    {
        StaDispatcher.Run(async () =>
        {
            var application = new App();
            application.InitializeComponent();

            var viewModel = new MainWindowViewModel(new TextAnalyzer());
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

                var severity = new EnumToResourceConverter().Convert(IssueSeverity.Warning, typeof(string), null, CultureInfo.CurrentCulture);
                Assert.Equal("Предупреждение", severity);
                var toolTip = (string?)new IssueToolTipConverter().Convert(issue, typeof(string), null, CultureInfo.CurrentCulture);
                Assert.NotNull(toolTip);
                Assert.Contains("ZERO WIDTH SPACE", toolTip, StringComparison.Ordinal);
                Assert.Contains("Правило: invisible.zero-width-space", toolTip, StringComparison.Ordinal);
                Assert.Contains("Строка 1, столбец 7; смещение 6, длина 1", toolTip, StringComparison.Ordinal);

                // Изменение текста сбрасывает список и статистику
                viewModel.SourceDocument.Insert(0, "!");
                Layout(window);
                Assert.Equal(Visibility.Collapsed, list.Visibility);
                Assert.Equal((string)application.FindResource("Analysis.Status.Outdated"), FindText(window, "AnalysisStatus"));
                Assert.Contains((string)application.FindResource("Common.NoValue"), FindText(window, "SourceCharacterCount"), StringComparison.Ordinal);
            }
            finally
            {
                window.Close();
            }
        });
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
        var element = FindByAutomationId(window, automationId)
            ?? throw new InvalidOperationException($"Элемент {automationId} не найден.");
        // У TextBlock с элементами Run свойство Text пусто: текст собирается из элементов
        var textBlock = (TextBlock)element;
        return textBlock.Inlines.Count == 0
            ? textBlock.Text
            : string.Concat(textBlock.Inlines.OfType<Run>().Select(run => run.Text));
    }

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
