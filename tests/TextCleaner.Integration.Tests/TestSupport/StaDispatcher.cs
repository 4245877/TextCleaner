using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace TextCleaner.Integration.Tests.TestSupport;

/// <summary>
/// Выполняет асинхронный код теста в отдельном потоке STA с диспетчером WPF — так же, как в приложении:
/// продолжения после <see langword="await"/> возвращаются в этот поток, поэтому порядок событий в тесте
/// детерминирован, а объекты с привязкой к потоку (документы AvalonEdit, элементы WPF) используются из одного потока.
/// </summary>
internal static class StaDispatcher
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public static void Run(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));

            var frame = new DispatcherFrame();
            _ = dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await action();
                }
#pragma warning disable CA1031 // Исключение теста передаётся в поток xUnit и выбрасывается там.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    failure = ExceptionDispatchInfo.Capture(exception);
                }
                finally
                {
                    frame.Continue = false;
                }
            });

            Dispatcher.PushFrame(frame);
            dispatcher.InvokeShutdown();
        })
        {
            IsBackground = true,
            Name = "Тестовый поток STA",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!thread.Join(Timeout))
        {
            throw new TimeoutException($"Тест не завершился за {Timeout.TotalSeconds} с.");
        }

        failure?.Throw();
    }
}
