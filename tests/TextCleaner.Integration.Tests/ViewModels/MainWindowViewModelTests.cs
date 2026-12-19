using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;
using TextCleaner.Core.Profiles;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Integration.Tests.TestSupport;

namespace TextCleaner.Integration.Tests.ViewModels;

/// <summary>
/// Анализ из главного окна: результат относится к тексту, который сейчас в поле; исходный текст не изменяется,
/// поле результата остаётся пустым; анализ отменяется; профиль на анализ не влияет.
/// </summary>
public sealed class MainWindowViewModelTests
{
    /// <summary>Текст с несколькими замечаниями разных категорий и смешанными переносами строк.</summary>
    private const string SampleText = "Пример\u200Bтекста с\u00A0неразрывным пробелом.\r\nВторая  строка\nо\u0301бъект\n";

    [Fact]
    public void Analyze_IsUnavailableForEmptySource()
    {
        StaDispatcher.Run(() =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer());

            Assert.False(viewModel.AnalyzeCommand.CanExecute(null));
            Assert.Equal(AnalysisState.NotStarted, viewModel.AnalysisState);

            viewModel.SourceDocument.Text = "Текст";
            Assert.True(viewModel.AnalyzeCommand.CanExecute(null));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void Analyze_ShowsResultOfCurrentText_AndChangesNoText()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer());
            viewModel.SourceDocument.Text = SampleText;

            await viewModel.AnalyzeCommand.ExecuteAsync(null);

            Assert.Equal(AnalysisState.Completed, viewModel.AnalysisState);
            Assert.NotNull(viewModel.AnalysisResult);

            // Тот же результат, что у ядра, без изменений и потерь
            var expected = new TextAnalyzer().Analyze(SampleText, cancellationToken);
            Assert.Equal(expected.Issues.Select(Describe), viewModel.Issues.Select(Describe));
            Assert.Equal(expected.Statistics.WordCount, viewModel.Statistics?.WordCount);
            Assert.Equal(expected.Statistics.GraphemeCount, viewModel.Statistics?.GraphemeCount);

            // Анализ ничего не изменяет: исходный текст прежний, поле результата пусто
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);
            Assert.Equal(string.Empty, viewModel.ResultDocument.Text);
            Assert.True(viewModel.IsResultEmpty);

            Assert.True(viewModel.HasIssues);
            Assert.Equal(viewModel.Issues.Count, viewModel.IssueCount);
            Assert.Equal(
                viewModel.Issues.Count,
                viewModel.CriticalCount + viewModel.WarningCount + viewModel.InformationCount);
            Assert.Equal(viewModel.Issues.Count, viewModel.IssueCategoryCounts.Sum(pair => pair.Value));
            Assert.All(viewModel.IssueCategoryCounts, pair => Assert.True(pair.Value > 0));
            Assert.Equal("CRLF 1 · LF 2", viewModel.LineBreakSummary);
            Assert.NotNull(viewModel.AnalysisElapsedMilliseconds);
        });
    }

    [Fact]
    public void Analyze_CleanText_HasNoIssues()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer());
            viewModel.SourceDocument.Text = "Чистый текст без особых символов.";

            await viewModel.AnalyzeCommand.ExecuteAsync(null);

            Assert.Equal(AnalysisState.Completed, viewModel.AnalysisState);
            Assert.True(viewModel.HasNoIssues);
            Assert.False(viewModel.HasIssues);
            Assert.Equal(0, viewModel.IssueCount);
            Assert.Empty(viewModel.IssueCategoryCounts);
            Assert.Null(viewModel.LineBreakSummary);
        });
    }

    [Fact]
    public void SourceChange_AfterAnalysis_ResetsResult()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer());
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.AnalyzeCommand.ExecuteAsync(null);
            viewModel.SelectedIssue = viewModel.Issues[0];

            viewModel.SourceDocument.Insert(0, "Новое начало. ");

            Assert.Equal(AnalysisState.Outdated, viewModel.AnalysisState);
            Assert.Null(viewModel.AnalysisResult);
            Assert.Null(viewModel.SelectedIssue);
            Assert.Empty(viewModel.Issues);
            Assert.Null(viewModel.Statistics);
            Assert.Null(viewModel.IssueCount);
            Assert.Null(viewModel.AnalysisElapsedMilliseconds);
        });
    }

    [Fact]
    public void SourceChange_DuringAnalysis_DiscardsResultOfOldText()
    {
        StaDispatcher.Run(async () =>
        {
            // Анализатор не реагирует на отмену: результат старого текста приходит, но не должен быть показан
            var analyzer = new GatedAnalyzer();
            var viewModel = new MainWindowViewModel(analyzer);
            viewModel.SourceDocument.Text = SampleText;

            var analysis = viewModel.AnalyzeCommand.ExecuteAsync(null);
            await analyzer.Started;
            Assert.Equal(AnalysisState.Running, viewModel.AnalysisState);
            Assert.True(viewModel.IsAnalysisRunning);

            viewModel.SourceDocument.Text = "Совсем другой текст";
            analyzer.Release();
            await analysis;

            Assert.Equal(AnalysisState.Outdated, viewModel.AnalysisState);
            Assert.Null(viewModel.AnalysisResult);
            Assert.Empty(viewModel.Issues);
            Assert.Equal([SampleText], analyzer.AnalyzedTexts);

            // Повторный анализ проверяет уже новый текст
            analyzer.Release();
            await viewModel.AnalyzeCommand.ExecuteAsync(null);
            Assert.Equal(AnalysisState.Completed, viewModel.AnalysisState);
            Assert.Equal("Совсем другой текст", viewModel.AnalysisResult?.Text);
        });
    }

    [Fact]
    public void Cancel_DuringAnalysis_ShowsNoResult()
    {
        StaDispatcher.Run(async () =>
        {
            var analyzer = new GatedAnalyzer();
            var viewModel = new MainWindowViewModel(analyzer);
            viewModel.SourceDocument.Text = SampleText;

            var analysis = viewModel.AnalyzeCommand.ExecuteAsync(null);
            await analyzer.Started;
            Assert.False(viewModel.AnalyzeCommand.CanExecute(null));
            Assert.True(viewModel.AnalyzeCancelCommand.CanExecute(null));

            viewModel.AnalyzeCancelCommand.Execute(null);
            analyzer.Release();
            await analysis;

            Assert.Equal(AnalysisState.Canceled, viewModel.AnalysisState);
            Assert.Null(viewModel.AnalysisResult);
            Assert.Equal(SampleText, viewModel.SourceDocument.Text);
            Assert.True(viewModel.AnalyzeCommand.CanExecute(null));
            Assert.False(viewModel.AnalyzeCancelCommand.CanExecute(null));
        });
    }

    [Fact]
    public void Cancel_StopsLongAnalysisOfLargeText()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer());
            viewModel.SourceDocument.Text = string.Concat(Enumerable.Repeat(SampleText, 100_000));

            var analysis = viewModel.AnalyzeCommand.ExecuteAsync(null);
            viewModel.AnalyzeCancelCommand.Execute(null);
            await analysis;

            Assert.Equal(AnalysisState.Canceled, viewModel.AnalysisState);
            Assert.Null(viewModel.AnalysisResult);
        });
    }

    [Fact]
    public void Failure_IsReported_AndResetByTextChange()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new FailingAnalyzer());
            viewModel.SourceDocument.Text = SampleText;

            await viewModel.AnalyzeCommand.ExecuteAsync(null);

            Assert.Equal(AnalysisState.Failed, viewModel.AnalysisState);
            Assert.Equal(FailingAnalyzer.Message, viewModel.AnalysisErrorMessage);
            Assert.Null(viewModel.AnalysisResult);

            viewModel.SourceDocument.Insert(0, "!");
            Assert.Equal(AnalysisState.Outdated, viewModel.AnalysisState);
            Assert.Null(viewModel.AnalysisErrorMessage);
        });
    }

    [Fact]
    public void Clear_ReturnsToInitialState()
    {
        StaDispatcher.Run(async () =>
        {
            var viewModel = new MainWindowViewModel(new TextAnalyzer());
            viewModel.SourceDocument.Text = SampleText;
            await viewModel.AnalyzeCommand.ExecuteAsync(null);

            viewModel.ClearCommand.Execute(null);

            Assert.Equal(AnalysisState.NotStarted, viewModel.AnalysisState);
            Assert.Null(viewModel.AnalysisResult);
            Assert.True(viewModel.IsSourceEmpty);
            Assert.False(viewModel.AnalyzeCommand.CanExecute(null));
        });
    }

    [Fact]
    public void Profile_DoesNotAffectAnalysis()
    {
        StaDispatcher.Run(async () =>
        {
            var results = new List<string[]>();
            foreach (var profile in Enum.GetValues<ProcessingProfileKind>())
            {
                var viewModel = new MainWindowViewModel(new TextAnalyzer()) { SelectedProfile = profile };
                viewModel.SourceDocument.Text = SampleText;
                await viewModel.AnalyzeCommand.ExecuteAsync(null);
                results.Add([.. viewModel.Issues.Select(Describe)]);
                Assert.Equal(string.Empty, viewModel.ResultDocument.Text);
            }

            Assert.All(results, result => Assert.Equal(results[0], result));
        });
    }

    private static string Describe(AnalysisIssue issue) =>
        $"{issue.RuleId} {issue.Severity} {issue.Span} {issue.Position} {issue.CodePointNotation}";
}
