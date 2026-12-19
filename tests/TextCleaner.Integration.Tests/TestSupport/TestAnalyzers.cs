using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Models;

namespace TextCleaner.Integration.Tests.TestSupport;

/// <summary>
/// Анализатор, который начинает работу и ждёт разрешения завершить её, не реагируя на отмену:
/// так воспроизводится долгий анализ, результат которого приходит после изменения текста или запроса отмены.
/// Результат вычисляет настоящий <see cref="TextAnalyzer"/>.
/// </summary>
internal sealed class GatedAnalyzer : ITextAnalyzer
{
    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(30);

    private readonly TextAnalyzer _inner = new();
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Завершается, когда анализ начался в фоновом потоке.</summary>
    public Task Started => _started.Task;

    /// <summary>Тексты, переданные на анализ.</summary>
    public List<string> AnalyzedTexts { get; } = [];

    public string UnicodeVersion => _inner.UnicodeVersion;

    /// <summary>Разрешает анализу завершиться.</summary>
    public void Release() => _gate.TrySetResult();

    public TextAnalysisResult Analyze(string text, CancellationToken cancellationToken = default)
    {
        lock (AnalyzedTexts)
        {
            AnalyzedTexts.Add(text);
        }

        _started.TrySetResult();
        if (!_gate.Task.Wait(GateTimeout, CancellationToken.None))
        {
            throw new TimeoutException("Тест не разрешил завершить анализ.");
        }

        return _inner.Analyze(text, CancellationToken.None);
    }
}

/// <summary>Анализатор, который всегда завершается ошибкой.</summary>
internal sealed class FailingAnalyzer : ITextAnalyzer
{
    public const string Message = "Сбой анализа для теста";

    public string UnicodeVersion => "0.0.0";

    public TextAnalysisResult Analyze(string text, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException(Message);
}
