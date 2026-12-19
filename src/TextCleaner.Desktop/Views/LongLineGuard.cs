using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;

namespace TextCleaner.Desktop.Views;

/// <summary>
/// Защищает текстовое поле от зависания на очень длинных строках. Сам текст при этом не изменяется.
/// </summary>
/// <remarks>
/// WPF форматирует строку документа целиком, и при переносе по ширине время растёт быстрее длины строки: строка
/// в 1,36 млн символов подвешивает окно. Без переноса та же строка показывается за секунды, поэтому для текста
/// с длинной строкой перенос отключается. Строки, которые и так показывались бы слишком долго, не вставляются.
/// Пороги выбраны по измерениям (docs/ARCHITECTURE.md, раздел «Большие тексты»).
/// </remarks>
internal static class LongLineGuard
{
    /// <summary>
    /// Наибольшая длина строки, которую можно вставить, в единицах UTF-16. Число повторено в сообщении
    /// Source.LongLine.NotPasted.
    /// </summary>
    public const int MaxLineLength = 500_000;

    /// <summary>Наибольшая длина строки, которая показывается с переносом по ширине.</summary>
    public const int MaxWrappedLineLength = 50_000;

    /// <summary>
    /// Наибольшее число табуляций и других управляющих символов в строке, которая показывается с переносом:
    /// каждый такой символ форматируется дольше десятков обычных.
    /// </summary>
    public const int MaxWrappedControlCharacters = 500;

    /// <summary>
    /// Проверяет, что после замены фрагмента документа текстом ни одна строка не окажется длиннее
    /// <see cref="MaxLineLength"/>. Учитывает остатки строк, к которым присоединится текст.
    /// </summary>
    public static bool CanReplace(TextDocument document, int offset, int length, string text)
    {
        var lineLength = offset - document.GetLineByOffset(offset).Offset;
        foreach (var character in text)
        {
            lineLength = character is '\r' or '\n' ? 0 : lineLength + 1;
            if (lineLength > MaxLineLength)
            {
                return false;
            }
        }

        var end = offset + length;
        return lineLength + document.GetLineByOffset(end).EndOffset - end <= MaxLineLength;
    }

    /// <summary>
    /// Отключает в поле перенос по ширине, пока в документе есть длинная строка, — как бы она ни появилась:
    /// вставкой, вводом, отменой или обработкой.
    /// </summary>
    public static void Attach(TextEditor editor, TextDocument document)
    {
        document.Changed += (_, e) =>
        {
            // Пока длинных строк нет, появиться они могут только среди изменённых
            var hasLongLine = GetLines(document, e.Offset, e.InsertionLength).Any(line => IsLong(document, line))
                || (!editor.WordWrap && document.Lines.Any(line => IsLong(document, line)));
            if (hasLongLine == editor.WordWrap)
            {
                SetWordWrap(editor, !hasLongLine);
            }
        };
    }

    private static IEnumerable<DocumentLine> GetLines(TextDocument document, int offset, int length)
    {
        for (var line = document.GetLineByOffset(offset); line is not null && line.Offset <= offset + length; line = line.NextLine)
        {
            yield return line;
        }
    }

    private static bool IsLong(TextDocument document, DocumentLine line) =>
        line.Length > MaxWrappedLineLength
        || (line.Length > MaxWrappedControlCharacters
            && document.GetText(line).Count(char.IsControl) > MaxWrappedControlCharacters);

    private static void SetWordWrap(TextEditor editor, bool isEnabled)
    {
        editor.WordWrap = isEnabled;
        editor.HorizontalScrollBarVisibility = isEnabled ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;

        // Рамки с названиями управляющих символов в длинной строке обходятся дороже переноса: строка в 100 тыс.
        // символов с управляющим символом через каждые 12 показывается 2 с вместо 0,6 с и занимает 2 ГБ памяти.
        editor.Options.ShowBoxForControlCharacters = isEnabled;

        // Область прокрутки сообщит редактору о новом режиме только при разметке окна, а место курсора он вычисляет
        // сразу после вставки или отмены и успел бы отформатировать длинную строку с переносом.
        ((IScrollInfo)editor.TextArea.TextView).CanHorizontallyScroll = !isEnabled;
    }
}
