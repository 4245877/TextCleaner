using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using TextCleaner.Core.Models;
using TextCleaner.Desktop.ViewModels;

namespace TextCleaner.Desktop.Views;

/// <summary>
/// Главное окно приложения.
/// </summary>
/// <remarks>
/// Состояние и команды находятся в <see cref="MainWindowViewModel"/>, оформление — в ресурсах приложения.
/// Код представления ограничен инициализацией и переходом от замечания анализа к его фрагменту в поле исходного
/// текста (выделение, прокрутка и подсветка фрагмента): это задачи представления, а не модели.
/// </remarks>
public partial class MainWindow : Window
{
    private readonly IssueHighlightRenderer _issueHighlight = new();

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        InitializeComponent();
        DataContext = viewModel;

        SourceEditor.TextArea.TextView.BackgroundRenderers.Add(_issueHighlight);
        SourceEditor.TextChanged += (_, _) => SetIssueHighlight(null);
    }

    /// <summary>Выделяет в исходном тексте фрагмент выбранного замечания, не забирая фокус у списка.</summary>
    private void OnIssueSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var issue = IssuesList.SelectedItem as AnalysisIssue;
        SetIssueHighlight(issue);
        if (issue is not null)
        {
            ShowInSourceEditor(issue);
        }
    }

    private void OnIssueListMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(IssuesList, source) is ListViewItem { Content: AnalysisIssue issue })
        {
            FocusSourceEditor(issue);
            e.Handled = true;
        }
    }

    private void OnIssueListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && IssuesList.SelectedItem is AnalysisIssue issue)
        {
            FocusSourceEditor(issue);
            e.Handled = true;
        }
    }

    private void FocusSourceEditor(AnalysisIssue issue)
    {
        ShowInSourceEditor(issue);
        SourceEditor.Focus();
    }

    private void SetIssueHighlight(AnalysisIssue? issue)
    {
        if (issue is null)
        {
            _issueHighlight.Clear();
        }
        else
        {
            var key = issue.Severity switch
            {
                IssueSeverity.Critical => "Brush.Severity.Critical",
                IssueSeverity.Warning => "Brush.Severity.Warning",
                _ => "Brush.Severity.Information",
            };
            var color = TryFindResource(key) is SolidColorBrush brush ? brush.Color : Colors.SteelBlue;
            _issueHighlight.Show(issue.Span, color);
        }

        SourceEditor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
    }

    private void ShowInSourceEditor(AnalysisIssue issue)
    {
        // Замечания сбрасываются при любом изменении текста, поэтому их позиции относятся к текущему документу;
        // проверка границ защищает от рассинхронизации, если это правило когда-либо нарушится.
        var document = SourceEditor.Document;
        if (document is null || issue.Span.End > document.TextLength)
        {
            return;
        }

        SourceEditor.Select(issue.Span.Start, issue.Span.Length);
        SourceEditor.ScrollTo(issue.Position.Line, issue.Position.Column);
    }
}
