namespace TextCleaner.Core.Analysis;

/// <summary>Метка порядка байтов U+FEFF в начале текста.</summary>
internal static class ByteOrderMark
{
    /// <summary>
    /// Текст начинается с одиночной метки U+FEFF — признака кодировки, а не части содержания. Несколько меток
    /// подряд — неоднозначный случай: такие символы считаются содержанием текста.
    /// </summary>
    public static bool IsAtStart(string text) =>
        text.Length > 0 && text[0] == '\uFEFF' && (text.Length == 1 || text[1] != '\uFEFF');
}
