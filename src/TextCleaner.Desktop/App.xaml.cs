using System.Windows;
using TextCleaner.Core.Analysis;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Desktop.Views;

namespace TextCleaner.Desktop;

/// <summary>
/// Точка входа и корень композиции приложения: здесь создаются главное окно, его модель представления
/// и сервисы ядра.
/// </summary>
/// <remarks>
/// Зависимости собираются вручную: на этапе 2 единственный сервис ядра — анализатор текста.
/// Контейнер внедрения зависимостей будет оправдан, когда сервисов станет больше (см. docs/ARCHITECTURE.md).
/// </remarks>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var mainWindow = new MainWindow(new MainWindowViewModel(new TextAnalyzer()));
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
