using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TextCleaner.Infrastructure.Clipboard;

/// <summary>
/// Системный буфер обмена Windows. Методы вызываются из потока интерфейса (STA).
/// </summary>
/// <remarks>
/// Если буфер обмена занят другим приложением, обращение повторяется около секунды, и только затем возникает ошибка.
/// При записи это делает сам WPF. При чтении он может вместо ошибки вернуть пустой текст, и занятый буфер обмена
/// нельзя было бы отличить от буфера без текста, поэтому доступность перед чтением проверяется явно.
/// </remarks>
public sealed class WindowsClipboardService : IClipboardService
{
    private const int MaxAttempts = 10;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    /// <inheritdoc />
    public string? GetText()
    {
        WaitUntilAvailable();
        var text = System.Windows.Clipboard.GetText();
        return text.Length > 0 ? text : null;
    }

    /// <inheritdoc />
    public void SetText(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        System.Windows.Clipboard.SetText(text);
    }

    private static void WaitUntilAvailable()
    {
        for (var attempt = 1; !OpenClipboard(IntPtr.Zero); attempt++)
        {
            if (attempt == MaxAttempts)
            {
                // Win32Exception — наследник ExternalException
                throw new Win32Exception();
            }

            Thread.Sleep(RetryDelay);
        }

        _ = CloseClipboard();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr newOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();
}
