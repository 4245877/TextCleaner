namespace TextCleaner.Desktop.ViewModels;

/// <summary>
/// Состояние обработки исходного текста в главном окне.
/// </summary>
public enum ProcessingState
{
    /// <summary>Обработка ещё не выполнялась.</summary>
    NotStarted,

    /// <summary>Обработка выполняется (вместе с анализом, если его результата не было).</summary>
    Running,

    /// <summary>Обработка выполнена; результат относится к текущему тексту и профилю.</summary>
    Completed,

    /// <summary>Обработка отменена пользователем.</summary>
    Canceled,

    /// <summary>Исходный текст или профиль изменён после обработки или во время неё; результат сброшен.</summary>
    Outdated,

    /// <summary>Обработка завершилась ошибкой.</summary>
    Failed,
}
