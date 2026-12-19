namespace TextCleaner.Desktop.ViewModels;

/// <summary>
/// Состояние анализа исходного текста в главном окне.
/// </summary>
public enum AnalysisState
{
    /// <summary>Анализ ещё не выполнялся.</summary>
    NotStarted,

    /// <summary>Анализ выполняется.</summary>
    Running,

    /// <summary>Анализ выполнен; результаты относятся к текущему тексту.</summary>
    Completed,

    /// <summary>Анализ отменён пользователем.</summary>
    Canceled,

    /// <summary>Исходный текст изменён после анализа или во время него; результаты сброшены.</summary>
    Outdated,

    /// <summary>Анализ завершился ошибкой.</summary>
    Failed,
}
