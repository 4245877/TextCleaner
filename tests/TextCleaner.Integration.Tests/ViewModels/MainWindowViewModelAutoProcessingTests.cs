using System.IO;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Profiles;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Infrastructure.Settings;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.ViewModels;

/// <summary>
/// Автоматическая обработка при вставке: один запуск на вставку, только результат последнего текста, отмена;
/// ручной режим и ввод текста обработку не запускают. Профиль и режим сохраняются между запусками.
/// </summary>
public sealed class MainWindowViewModelAutoProcessingTests
{
    private const string SampleText = "Система\u00A0менеджменту та перс\u006Fнал\u200B .";

    [Theory]
    [InlineData(ProcessingProfileKind.Standard, "Система менеджменту та персонал .")]
    [InlineData(ProcessingProfileKind.Safe, "Система\u00A0менеджменту та перс\u006Fнал .")]
    public void Paste_ProcessesTextOnce_WithSelectedProfile(ProcessingProfileKind profile, string expected)
    {
        StaDispatcher.Run(async () =>
        {
            var clipboard = new FakeClipboard { Text = SampleText };
            var analyzer = new GatedAnalyzer();
            analyzer.Release();
            var viewModel = CreateViewModel(analyzer, clipboard);
            viewModel.SelectedProfile = profile;
            viewModel.AutoProcessOnPaste = true;

            viewModel.PasteCommand.Execute(null);
            await viewModel.ProcessCommand.ExecutionTask!;

            Assert.Equal(ProcessingState.Completed, viewModel.ProcessingState);
            Assert.Equal(expected, viewModel.ResultDocument.Text);
            Assert.Equal([SampleText], analyzer.AnalyzedTexts);

            // Исходный текст и буфер обмена не изменены
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);
            Assert.Equal(SampleText, clipboard.Text);
        });
    }

    [Fact]
    public void Processing_StartsOnlyByPaste_AndOnlyWhenEnabled()
    {
        StaDispatcher.Run(() =>
        {
            var viewModel = CreateViewModel(new TextAnalyzer(), new FakeClipboard { Text = SampleText });

            // По умолчанию режим ручной
            Assert.False(viewModel.AutoProcessOnPaste);
            viewModel.PasteCommand.Execute(null);
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);

            // Ни включение режима, ни ввод текста обработку не запускают
            viewModel.AutoProcessOnPaste = true;
            viewModel.SourceDocument.Insert(0, "а");
            viewModel.SourceDocument.Insert(1, "б");

            Assert.Null(viewModel.ProcessCommand.ExecutionTask);
            Assert.Equal(ProcessingState.NotStarted, viewModel.ProcessingState);
            Assert.Equal(AnalysisState.NotStarted, viewModel.AnalysisState);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void RepeatedPaste_ShowsOnlyResultOfLastText()
    {
        StaDispatcher.Run(async () =>
        {
            // Анализатор не реагирует на отмену: результат первого текста приходит, но не должен быть показан
            var clipboard = new FakeClipboard { Text = "Перший\u00A0текст" };
            var analyzer = new GatedAnalyzer();
            var viewModel = CreateViewModel(analyzer, clipboard);
            viewModel.AutoProcessOnPaste = true;
            viewModel.PasteCommand.Execute(null);
            var first = viewModel.ProcessCommand.ExecutionTask!;
            await analyzer.Started;

            clipboard.Text = "Другий\u00A0текст";
            viewModel.PasteCommand.Execute(null);
            var second = viewModel.ProcessCommand.ExecutionTask!;
            Assert.True(viewModel.IsBusy);
            Assert.True(viewModel.CancelCommand.CanExecute(null));

            analyzer.Release();
            await first;
            await second;

            Assert.Equal(ProcessingState.Completed, viewModel.ProcessingState);
            Assert.Equal("Другий текст", viewModel.ResultDocument.Text);
            Assert.Equal("Другий\u00A0текст", viewModel.AnalysisResult?.Text);
            Assert.False(viewModel.IsBusy);
        });
    }

    [Theory]
    [InlineData(false, ProcessingState.Canceled)]
    [InlineData(true, ProcessingState.Outdated)]
    public void CancelOrEdit_DuringAutoProcessing_ShowsNoResult(bool edit, ProcessingState expected)
    {
        StaDispatcher.Run(async () =>
        {
            var analyzer = new GatedAnalyzer();
            var viewModel = CreateViewModel(analyzer, new FakeClipboard { Text = SampleText });
            viewModel.AutoProcessOnPaste = true;
            viewModel.PasteCommand.Execute(null);
            await analyzer.Started;

            if (edit)
            {
                viewModel.SourceDocument.Insert(0, "!");
            }
            else
            {
                viewModel.CancelCommand.Execute(null);
            }

            analyzer.Release();
            await viewModel.ProcessCommand.ExecutionTask!;

            Assert.Equal(expected, viewModel.ProcessingState);
            Assert.True(viewModel.IsResultEmpty);
            Assert.False(viewModel.IsBusy);
            Assert.True(viewModel.ProcessCommand.CanExecute(null));
        });
    }

    [Fact]
    public void RejectedPaste_KeepsTextAndResult()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), clipboard: new FakeClipboard { Text = "Новий" })
            {
                AutoProcessOnPaste = true,
            };
            viewModel.PasteRequested += (_, _) => viewModel.ReportLineTooLong();
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.ProcessCommand.ExecuteAsync(null);
            var result = viewModel.ProcessingResult;

            viewModel.PasteCommand.Execute(null);

            Assert.Equal(ClipboardStatus.LineTooLong, viewModel.ClipboardStatus);
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);
            Assert.Same(result, viewModel.ProcessingResult);
            Assert.False(viewModel.IsBusy);
        });
    }

    [Fact]
    public void Settings_AreSavedOnChange_AndRestored()
    {
        StaDispatcher.Run(() =>
        {
            using var directory = new TemporaryDirectory();
            var path = directory.GetPath("settings.json");

            // Первый запуск: значения по умолчанию, файл без изменений настроек не создаётся
            var first = CreateViewModel(path);
            Assert.Equal(ProcessingProfileKind.Standard, first.SelectedProfile);
            Assert.False(first.AutoProcessOnPaste);
            Assert.False(File.Exists(path));
            first.SelectedProfile = ProcessingProfileKind.Safe;
            first.AutoProcessOnPaste = true;

            var second = CreateViewModel(path);
            Assert.Equal(ProcessingProfileKind.Safe, second.SelectedProfile);
            Assert.True(second.AutoProcessOnPaste);

            // Нереализованный профиль мог появиться в файле только извне
            new UserSettingsStore(path).Save(new UserSettings { Profile = ProcessingProfileKind.Academic, AutoProcessOnPaste = true });
            var third = CreateViewModel(path);
            Assert.Equal(ProcessingProfileKind.Standard, third.SelectedProfile);
            Assert.True(third.AutoProcessOnPaste);
            return Task.CompletedTask;
        });

        static MainWindowViewModel CreateViewModel(string path) =>
            new(new TextAnalyzer(), clipboard: new FakeClipboard(), settingsStore: new UserSettingsStore(path));
    }

    /// <summary>Модель представления, для которой вставка заменяет весь исходный текст.</summary>
    private static MainWindowViewModel CreateViewModel(Core.Abstractions.ITextAnalyzer analyzer, FakeClipboard clipboard)
    {
        var viewModel = new MainWindowViewModel(analyzer, clipboard: clipboard);
        viewModel.PasteRequested += (_, text) => viewModel.SourceDocument.Text = text;
        return viewModel;
    }
}
