using System.Runtime.InteropServices;

namespace TextCleaner.Infrastructure.Clipboard;

/// <summary>
/// Обычный текст в системном буфере обмена.
/// </summary>
/// <remarks>
/// Контракт отделён от реализации, чтобы команды интерфейса проверялись без обращения к настоящему буферу обмена.
/// </remarks>
public interface IClipboardService
{
    /// <summary>Возвращает текст из буфера обмена или <see langword="null"/>, если текста в нём нет.</summary>
    /// <returns>Непустой текст или <see langword="null"/>.</returns>
    /// <exception cref="ExternalException">Буфер обмена недоступен, например занят другим приложением.</exception>
    string? GetText();

    /// <summary>Помещает текст в буфер обмена, заменяя его содержимое.</summary>
    /// <param name="text">Непустой текст.</param>
    /// <exception cref="ExternalException">Буфер обмена недоступен, например занят другим приложением.</exception>
    void SetText(string text);
}
