namespace TextCleaner.Core.Models;

/// <summary>
/// Категория диагностического замечания. Состав правил каждой категории описан в docs/UNICODE-RULES.md.
/// </summary>
public enum IssueCategory
{
    /// <summary>Кодирование: некорректный UTF-16, символ замены U+FFFD, несимволы, частные и неназначенные кодовые точки.</summary>
    Encoding,

    /// <summary>Невидимые и служебные символы: символы нулевой ширины, селекторы вариантов, теги, символы форматирования.</summary>
    InvisibleCharacters,

    /// <summary>Пробелы: нестандартные пробелы, повторяющиеся пробелы, пробелы в конце строки, смешанные сочетания.</summary>
    Whitespace,

    /// <summary>Управляющие символы C0 и C1 (кроме табуляции и переносов строк).</summary>
    ControlCharacters,

    /// <summary>Управление направлением текста (Bidi_Control).</summary>
    BidirectionalText,

    /// <summary>Переносы строк: нестандартные разделители и смешение форматов.</summary>
    LineBreaks,

    /// <summary>Unicode-нормализация: фрагменты, не соответствующие форме NFC.</summary>
    Normalization,

    /// <summary>Комбинируемые знаки: знак без основы, слишком длинные и повторяющиеся последовательности знаков.</summary>
    CombiningMarks,

    /// <summary>Смешение алфавитов: латинские и кириллические буквы одинакового начертания в одном слове.</summary>
    MixedScripts,

    /// <summary>Типографика: редкие формы тире и дефисов.</summary>
    Typography,
}
