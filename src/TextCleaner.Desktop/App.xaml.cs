using System.Windows;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Pipeline;
using TextCleaner.Desktop.ViewModels;
using TextCleaner.Desktop.Views;
using TextCleaner.Infrastructure.Clipboard;
using TextCleaner.Infrastructure.Settings;

namespace TextCleaner.Desktop;

/// <summary>
/// Точка входа и корень композиции приложения: здесь создаются главное окно, его модель представления
/// и сервисы — анализатор и обработчик текста из ядра, буфер обмена и настройки из инфраструктуры.
/// </summary>
/// <remarks>
/// Зависимости собираются вручную: сервисов немного, и все они нужны одной модели представления
/// (см. docs/ARCHITECTURE.md).
/// </remarks>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var viewModel = new MainWindowViewModel(
            new TextAnalyzer(),
            new TextProcessor(),
            new WindowsClipboardService(),
            new UserSettingsStore(UserSettingsStore.DefaultPath));
        var mainWindow = new MainWindow(viewModel);
        MainWindow = mainWindow;
        mainWindow.Show();
    }
}
