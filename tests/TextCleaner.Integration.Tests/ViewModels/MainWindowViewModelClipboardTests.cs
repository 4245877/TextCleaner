using TextCleaner.Core.Analysis;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.ViewModels;

/// <summary>
/// Команды «Вставить» и «Копировать»: точный текст, пустой и занятый буфер обмена, отсутствие результата.
/// Вставка в позицию курсора проверяется вместе с окном (<see cref="Views.MainWindowTests"/>).
/// </summary>
public sealed class MainWindowViewModelClipboardTests
{
    [Fact]
    public void Paste_PassesExactTextToView()
    {
        StaDispatcher.Run(() =>
        {
            const string Text = "Перший\u00A0рядок\nдругий \uD83D\uDE00";
            var viewModel = CreateViewModel(new FakeClipboard { Text = Text }, out var pasted);

            viewModel.PasteCommand.Execute(null);

            Assert.Equal([Text], pasted);
            Assert.Equal(ClipboardStatus.None, viewModel.ClipboardStatus);
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(false, ClipboardStatus.NothingToPaste)]
    [InlineData(true, ClipboardStatus.PasteFailed)]
    public void Paste_WithoutAvailableText_ChangesNothingAndIsReported(bool isBusy, ClipboardStatus expected)
    {
        StaDispatcher.Run(() =>
        {
            var clipboard = new FakeClipboard { IsBusy = isBusy };
            var viewModel = CreateViewModel(clipboard, out var pasted);
            viewModel.SourceDocument.Text = "Текст";

            viewModel.PasteCommand.Execute(null);
            Assert.Empty(pasted);
            Assert.Equal("Текст", viewModel.SourceDocument.Text);
            Assert.Equal(expected, viewModel.ClipboardStatus);

            // Изменение текста сбрасывает сообщение; следующая попытка удаётся
            viewModel.SourceDocument.Insert(0, "!");
            Assert.Equal(ClipboardStatus.None, viewModel.ClipboardStatus);
            clipboard.IsBusy = false;
            clipboard.Text = "Новий";
            viewModel.PasteCommand.Execute(null);
            Assert.Equal(["Новий"], pasted);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void Copy_IsAvailableOnlyForCurrentResult_AndCopiesExactText()
    {
        StaDispatcher.Run(async () =>
        {
            var clipboard = new FakeClipboard { Text = "прежнее содержимое" };
            var viewModel = CreateViewModel(clipboard, out _);
            Assert.False(viewModel.CopyCommand.CanExecute(null));

            // Текст есть, но ещё не обработан
            viewModel.SourceDocument.Text = "П\u0070аця\u00A0та  відпочинок\r\nкінець\n";
            Assert.False(viewModel.CopyCommand.CanExecute(null));

            await viewModel.ProcessCommand.ExecuteAsync(null);
            Assert.True(viewModel.CopyCommand.CanExecute(null));
            viewModel.CopyCommand.Execute(null);
            Assert.Equal("Праця та відпочинок\r\nкінець\n", clipboard.Text);
            Assert.Equal(viewModel.ResultDocument.Text, clipboard.Text);
            Assert.Equal(ClipboardStatus.Copied, viewModel.ClipboardStatus);

            // Результат сброшен: копировать нечего, сообщение о копировании убрано, буфер обмена не изменён
            viewModel.SourceDocument.Insert(0, "!");
            Assert.False(viewModel.CopyCommand.CanExecute(null));
            Assert.Equal(ClipboardStatus.None, viewModel.ClipboardStatus);
            Assert.Equal("Праця та відпочинок\r\nкінець\n", clipboard.Text);
        });
    }

    [Fact]
    public void Copy_BusyClipboard_IsReportedAndCanBeRepeated()
    {
        StaDispatcher.Run(async () =>
        {
            var clipboard = new FakeClipboard { Text = "прежнее содержимое", IsBusy = true };
            var viewModel = CreateViewModel(clipboard, out _);
            viewModel.SourceDocument.Text = "Текст";
            await viewModel.ProcessCommand.ExecuteAsync(null);

            viewModel.CopyCommand.Execute(null);
            Assert.Equal(ClipboardStatus.CopyFailed, viewModel.ClipboardStatus);
            Assert.Equal("прежнее содержимое", clipboard.Text);

            clipboard.IsBusy = false;
            viewModel.CopyCommand.Execute(null);
            Assert.Equal(ClipboardStatus.Copied, viewModel.ClipboardStatus);
            Assert.Equal("Текст", clipboard.Text);
        });
    }

    [Fact]
    public void Copy_IsUnavailableForEmptyResult()
    {
        StaDispatcher.Run(async () =>
        {
            // Текст состоит только из метки порядка байтов, и после обработки ничего не остаётся
            var viewModel = CreateViewModel(new FakeClipboard(), out _);
            viewModel.SourceDocument.Text = "\uFEFF";
            await viewModel.ProcessCommand.ExecuteAsync(null);

            Assert.Equal(string.Empty, viewModel.ProcessingResult?.Text);
            Assert.False(viewModel.CopyCommand.CanExecute(null));
        });
    }

    private static MainWindowViewModel CreateViewModel(FakeClipboard clipboard, out List<string> pasted)
    {
        var viewModel = new MainWindowViewModel(new TextAnalyzer(), clipboard: clipboard);
        var texts = new List<string>();
        viewModel.PasteRequested += (_, text) => texts.Add(text);
        pasted = texts;
        return viewModel;
    }
}
