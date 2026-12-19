using System.Runtime.InteropServices;
using TextCleaner.Infrastructure.Clipboard;

namespace TextCleaner.Integration.Tests.TestSupport;

/// <summary>
/// Буфер обмена в памяти: тесты не читают и не изменяют настоящий буфер обмена пользователя.
/// </summary>
internal sealed class FakeClipboard : IClipboardService
{
    /// <summary>Код ошибки Windows, которой завершается обращение к занятому буферу обмена.</summary>
    private const int CannotOpenClipboard = unchecked((int)0x800401D0);

    /// <summary>Текст в буфере обмена; <see langword="null"/> — текста нет.</summary>
    public string? Text { get; set; }

    /// <summary>Буфер обмена занят другим приложением: любое обращение завершается ошибкой.</summary>
    public bool IsBusy { get; set; }

    public string? GetText()
    {
        ThrowIfBusy();
        return Text;
    }

    public void SetText(string text)
    {
        ThrowIfBusy();
        Text = text;
    }

    private void ThrowIfBusy()
    {
        if (IsBusy)
        {
            Marshal.ThrowExceptionForHR(CannotOpenClipboard);
        }
    }
}
