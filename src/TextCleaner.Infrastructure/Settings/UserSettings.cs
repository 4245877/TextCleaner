using TextCleaner.Core.Profiles;

namespace TextCleaner.Infrastructure.Settings;

/// <summary>
/// Настройки, которые сохраняются между запусками. Значения по умолчанию действуют при первом запуске.
/// Тексты и содержимое буфера обмена не сохраняются.
/// </summary>
public sealed record UserSettings
{
    /// <summary>Профиль обработки.</summary>
    public ProcessingProfileKind Profile { get; init; } = ProcessingProfileKind.Standard;

    /// <summary>Обрабатывать текст сразу после вставки.</summary>
    public bool AutoProcessOnPaste { get; init; }
}
