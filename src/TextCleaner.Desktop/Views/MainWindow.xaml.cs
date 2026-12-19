using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using TextCleaner.Core.Models;
using TextCleaner.Desktop.ViewModels;

namespace TextCleaner.Desktop.Views;

/// <summary>
/// Главное окно приложения.
/// </summary>
/// <remarks>
/// Состояние и команды находятся в <see cref="MainWindowViewModel"/>, оформление — в ресурсах приложения.
/// Код представления ограничен инициализацией, вставкой текста в позицию курсора, защитой полей от очень длинных строк
/// и переходом от замечания анализа к его фрагменту в поле исходного текста (выделение, прокрутка и подсветка
/// фрагмента): это задачи представления, а не модели.
/// </remarks>
public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly IssueHighlightRenderer _issueHighlight = new();

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        LongLineGuard.Attach(SourceEditor, viewModel.SourceDocument);
        LongLineGuard.Attach(ResultEditor, viewModel.ResultDocument);
        SourceEditor.TextArea.TextView.BackgroundRenderers.Add(_issueHighlight);
        SourceEditor.TextChanged += (_, _) => SetIssueHighlight(null);
        DataObject.AddPastingHandler(SourceEditor.TextArea, OnSourceEditorPasting);
        viewModel.PasteRequested += OnPasteRequested;
    }

    /// <summary>
    /// Ctrl+V, Shift+Insert и пункт «Вставить» контекстного меню выполняют ту же команду, что и кнопка «Вставить».
    /// Путь вставки один, поэтому автоматическая обработка запускается один раз на вставку.
    /// </summary>
    private void OnSourceEditorPreviewExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command == ApplicationCommands.Paste)
        {
            _viewModel.PasteCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Текст, перетаскиваемый в поле исходного текста мышью, проверяется так же, как вставляемый: со слишком длинной
    /// строкой он не вставляется. Вставку из буфера обмена редактор сюда не передаёт: её выполняет команда «Вставить».
    /// </summary>
    private void OnSourceEditorPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.IsDragDrop)
        {
            return;
        }

        string? text;
        try
        {
            text = e.DataObject.GetData(DataFormats.UnicodeText, autoConvert: true) as string;
        }
        catch (COMException)
        {
            // Данные, которые не удаётся прочитать, редактор не вставит и сам
            return;
        }

        if (text is not null && !LongLineGuard.CanReplace(SourceEditor.Document, SourceEditor.CaretOffset, 0, text))
        {
            e.CancelCommand();
            _viewModel.ReportLineTooLong();
        }
    }

    /// <summary>
    /// Вставляет текст вместо выделения или в позицию курсора, одним шагом отмены, с переносами строк того вида,
    /// который принят в документе (в пустом поле — CRLF). Текст со слишком длинной строкой не вставляется.
    /// </summary>
    private void OnPasteRequested(object? sender, string text)
    {
        if (!LongLineGuard.CanReplace(SourceEditor.Document, SourceEditor.SelectionStart, SourceEditor.SelectionLength, text))
        {
            _viewModel.ReportLineTooLong();
            return;
        }

        var textArea = SourceEditor.TextArea;
        var newLine = TextUtilities.GetNewLineFromDocument(textArea.Document, textArea.Caret.Line);
        textArea.Selection.ReplaceSelectionWithText(TextUtilities.NormalizeNewLines(text, newLine));
        textArea.Caret.BringCaretToView();
        SourceEditor.Focus();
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
