using TextCleaner.Core.Abstractions;
using TextCleaner.Core.Models;
using TextCleaner.Core.Pipeline;
using TextCleaner.Core.Profiles;

namespace TextCleaner.Integration.Tests.TestSupport;

/// <summary>
/// Обработчик, который начинает работу и ждёт разрешения завершить её, не реагируя на отмену:
/// так воспроизводится долгая обработка, результат которой приходит после запроса отмены или смены профиля.
/// Результат вычисляет настоящий <see cref="TextProcessor"/>.
/// </summary>
internal sealed class GatedProcessor : ITextProcessor
{
    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(30);

    private readonly TextProcessor _inner = new();
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Завершается, когда обработка началась в фоновом потоке.</summary>
    public Task Started => _started.Task;

    /// <summary>Разрешает обработке завершиться.</summary>
    public void Release() => _gate.TrySetResult();

    public ProcessingResult Process(
        TextAnalysisResult analysis, ProcessingProfileKind profile, CancellationToken cancellationToken = default)
    {
        _started.TrySetResult();
        if (!_gate.Task.Wait(GateTimeout, CancellationToken.None))
        {
            throw new TimeoutException("Тест не разрешил завершить обработку.");
        }

        return _inner.Process(analysis, profile, CancellationToken.None);
    }
}
