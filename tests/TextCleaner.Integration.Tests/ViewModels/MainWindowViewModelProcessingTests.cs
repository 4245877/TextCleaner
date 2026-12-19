using TextCleaner.Core.Analysis;
using TextCleaner.Core.Pipeline;
using TextCleaner.Core.Profiles;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.ViewModels;

/// <summary>
/// Обработка из главного окна: результат совпадает с результатом ядра и показывается в поле обработанного текста,
/// исходный текст не изменяется; результат сбрасывается при изменении текста или профиля; обработку можно отменить.
/// </summary>
public sealed class MainWindowViewModelProcessingTests
{
    /// <summary>Примеры из требований этапа 3 в одном тексте.</summary>
    private const string SampleText = "\uFEFFУкра\u00ADїна. Система\u00A0менеджменту, Розвиток  підприємства і\u0308жак.\n";

    /// <summary><see cref="SampleText"/> после обработки стандартным профилем.</summary>
    private const string CleanedText = "Україна. Система менеджменту, Розвиток підприємства їжак.\n";

    [Fact]
    public void Process_IsAvailableOnlyForTextAndImplementedProfiles()
    {
        StaDispatcher.Run(() =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), new TextProcessor());
            Assert.Equal(ProcessingProfileKind.Standard, viewModel.SelectedProfile);
            Assert.False(viewModel.ProcessCommand.CanExecute(null));

            viewModel.SourceDocument.Text = SampleText;
            Assert.True(viewModel.ProcessCommand.CanExecute(null));

            viewModel.SelectedProfile = ProcessingProfileKind.Safe;
            Assert.True(viewModel.ProcessCommand.CanExecute(null));
            viewModel.SelectedProfile = ProcessingProfileKind.Academic;
            Assert.False(viewModel.ProcessCommand.CanExecute(null));
            viewModel.SelectedProfile = ProcessingProfileKind.Custom;
            Assert.False(viewModel.ProcessCommand.CanExecute(null));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void Process_ShowsCleanedText_AndKeepsSource()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), new TextProcessor());
            viewModel.SourceDocument.Text = SampleText;

            await viewModel.ProcessCommand.ExecuteAsync(null);

            Assert.Equal(ProcessingState.Completed, viewModel.ProcessingState);
            Assert.Equal(CleanedText, viewModel.ResultDocument.Text);
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);

            // Анализа не было: он выполнен перед обработкой, и его результат показан
            Assert.Equal(AnalysisState.Completed, viewModel.AnalysisState);
            Assert.Equal(SampleText, viewModel.AnalysisResult?.Text);

            // Те же правки и та же статистика, что у ядра
            var expected = new TextProcessor().Process(
                new TextAnalyzer().Analyze(SampleText, cancellationToken), ProcessingProfileKind.Standard, cancellationToken);
            Assert.Equal(expected.Edits, viewModel.ProcessingResult?.Edits);
            Assert.Equal(expected.Edits.Count, viewModel.FixCount);
            Assert.Equal(expected.RemovedCount, viewModel.RemovedCount);
            Assert.Equal(expected.ReplacedCount, viewModel.ReplacedCount);
        });
    }

    [Fact]
    public void Process_UsesCurrentAnalysis()
    {
        StaDispatcher.Run(async () =>
        {
            var analyzer = new GatedAnalyzer();
            analyzer.Release();
            var viewModel = new MainWindowViewModel(analyzer, new TextProcessor());
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.AnalyzeCommand.ExecuteAsync(null);
            var analysis = viewModel.AnalysisResult;

            await viewModel.ProcessCommand.ExecuteAsync(null);

            Assert.Equal([SampleText], analyzer.AnalyzedTexts);
            Assert.Same(analysis, viewModel.AnalysisResult);
            Assert.Same(analysis, viewModel.ProcessingResult?.Analysis);
            Assert.Equal(CleanedText, viewModel.ResultDocument.Text);
        });
    }

    [Fact]
    public void ProfileChange_ResetsProcessingResult_AndKeepsAnalysis()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), new TextProcessor());
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.ProcessCommand.ExecuteAsync(null);
            var analysis = viewModel.AnalysisResult;

            viewModel.SelectedProfile = ProcessingProfileKind.Safe;

            Assert.Equal(ProcessingState.Outdated, viewModel.ProcessingState);
            Assert.Null(viewModel.ProcessingResult);
            Assert.Null(viewModel.FixCount);
            Assert.True(viewModel.IsResultEmpty);
            Assert.Same(analysis, viewModel.AnalysisResult);

            // Безопасный профиль не трогает мягкий перенос, неразрывный и повторяющиеся пробелы
            await viewModel.ProcessCommand.ExecuteAsync(null);
            Assert.Equal(
                "Укра\u00ADїна. Система\u00A0менеджменту, Розвиток  підприємства їжак.\n", viewModel.ResultDocument.Text);
        });
    }

    [Fact]
    public void SourceChange_ResetsProcessingResult()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), new TextProcessor());
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.ProcessCommand.ExecuteAsync(null);

            viewModel.SourceDocument.Insert(viewModel.SourceDocument.TextLength, "Ще  рядок");

            Assert.Equal(ProcessingState.Outdated, viewModel.ProcessingState);
            Assert.Equal(AnalysisState.Outdated, viewModel.AnalysisState);
            Assert.Null(viewModel.ProcessingResult);
            Assert.True(viewModel.IsResultEmpty);

            await viewModel.ProcessCommand.ExecuteAsync(null);
            Assert.Equal(CleanedText + "Ще рядок", viewModel.ResultDocument.Text);

            viewModel.ClearCommand.Execute(null);
            Assert.Equal(ProcessingState.NotStarted, viewModel.ProcessingState);
            Assert.True(viewModel.IsResultEmpty);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Change_DuringProcessing_DiscardsResult(bool changeText)
    {
        StaDispatcher.Run(async () =>
        {
            // Обработчик не реагирует на отмену: результат приходит, но относится к прежним тексту или профилю
            var processor = new GatedProcessor();
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), processor);
            viewModel.SourceDocument.Text = SampleText;

            var processing = viewModel.ProcessCommand.ExecuteAsync(null);
            await processor.Started;
            if (changeText)
            {
                viewModel.SourceDocument.Insert(0, "!");
            }
            else
            {
                viewModel.SelectedProfile = ProcessingProfileKind.Safe;
            }

            processor.Release();
            await processing;

            Assert.Equal(ProcessingState.Outdated, viewModel.ProcessingState);
            Assert.Null(viewModel.ProcessingResult);
            Assert.True(viewModel.IsResultEmpty);
            Assert.True(viewModel.ProcessCommand.CanExecute(null));
        });
    }

    [Fact]
    public void Cancel_DuringProcessing_ShowsNoResult()
    {
        StaDispatcher.Run(async () =>
        {
            var processor = new GatedProcessor();
            var viewModel = new MainWindowViewModel(new TextAnalyzer(), processor);
            viewModel.SourceDocument.Text = SampleText;

            var processing = viewModel.ProcessCommand.ExecuteAsync(null);
            await processor.Started;
            Assert.True(viewModel.IsProcessingRunning);
            Assert.False(viewModel.ProcessCommand.CanExecute(null));
            Assert.False(viewModel.AnalyzeCommand.CanExecute(null));
            Assert.True(viewModel.CancelCommand.CanExecute(null));

            viewModel.CancelCommand.Execute(null);
            processor.Release();
            await processing;

            Assert.Equal(ProcessingState.Canceled, viewModel.ProcessingState);
            Assert.Null(viewModel.ProcessingResult);
            Assert.True(viewModel.IsResultEmpty);
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);
            Assert.Equal(AnalysisState.Completed, viewModel.AnalysisState);
            Assert.True(viewModel.ProcessCommand.CanExecute(null));
            Assert.False(viewModel.CancelCommand.CanExecute(null));
        });
    }

    [Fact]
    public void Cancel_DuringAnalysisBeforeProcessing_ShowsNoResult()
    {
        StaDispatcher.Run(async () =>
        {
            var analyzer = new GatedAnalyzer();
            var viewModel = new MainWindowViewModel(analyzer, new TextProcessor());
            viewModel.SourceDocument.Text = SampleText;

            var processing = viewModel.ProcessCommand.ExecuteAsync(null);
            await analyzer.Started;
            Assert.True(viewModel.IsAnalysisRunning);
            Assert.True(viewModel.CancelCommand.CanExecute(null));

            viewModel.CancelCommand.Execute(null);
            analyzer.Release();
            await processing;

            Assert.Equal(AnalysisState.Canceled, viewModel.AnalysisState);
            Assert.Equal(ProcessingState.Canceled, viewModel.ProcessingState);
            Assert.Null(viewModel.AnalysisResult);
            Assert.True(viewModel.IsResultEmpty);
        });
    }
}
