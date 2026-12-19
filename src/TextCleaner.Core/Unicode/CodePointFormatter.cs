using System.Globalization;
using System.Text;

namespace TextCleaner.Core.Unicode;

/// <summary>
/// Запись кодовых точек в виде «U+XXXX» и безопасное для интерфейса представление фрагментов текста.
/// </summary>
/// <remarks>
/// Безопасное представление никогда не содержит управляющих, невидимых, пробельных символов и символов
/// управления направлением текста: они заменяются подписями в квадратных скобках, например [ZWSP] или [U+2003].
/// Поэтому его можно выводить в списки и подписи, не опасаясь, что символ исказит отображение интерфейса.
/// </remarks>
internal static class CodePointFormatter
{
    /// <summary>Символ, которым показывается обычный пробел (U+2423 OPEN BOX).</summary>
    public const char VisibleSpace = '\u2423';

    /// <summary>Основа для показа отдельного комбинируемого знака (U+25CC DOTTED CIRCLE).</summary>
    public const char DottedCircle = '\u25CC';

    /// <summary>Наибольшее число групп в записи кодов и наибольшее число кодовых точек в безопасном представлении.</summary>
    public const int MaxDisplayedItems = 16;

    /// <summary>Многоточие, которым обозначается сокращённая запись.</summary>
    public const char Ellipsis = '\u2026';

    /// <summary>Возвращает запись «U+XXXX» (не менее четырёх шестнадцатеричных цифр).</summary>
    public static string Format(int codePoint) =>
        string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4}");

    /// <summary>
    /// Возвращает запись последовательности кодовых точек, например «U+0456 U+0308».
    /// Подряд идущие одинаковые кодовые точки сокращаются: «U+0020×3», «U+0061 U+0301×2». Запись длиннее
    /// <see cref="MaxDisplayedItems"/> групп обрезается многоточием.
    /// </summary>
    /// <param name="codePoints">Кодовые точки одного вхождения.</param>
    /// <param name="repeatCount">Сколько раз вхождение повторяется подряд.</param>
    public static string FormatSequence(IReadOnlyList<int> codePoints, int repeatCount = 1)
    {
        ArgumentNullException.ThrowIfNull(codePoints);
        ArgumentOutOfRangeException.ThrowIfLessThan(repeatCount, 1);

        if (codePoints.Count == 1)
        {
            return repeatCount == 1
                ? Format(codePoints[0])
                : string.Create(CultureInfo.InvariantCulture, $"{Format(codePoints[0])}\u00D7{repeatCount}");
        }

        var builder = new StringBuilder();
        var groups = 0;
        for (var index = 0; index < codePoints.Count;)
        {
            var count = 1;
            while (index + count < codePoints.Count && codePoints[index + count] == codePoints[index])
            {
                count++;
            }

            if (groups == MaxDisplayedItems)
            {
                builder.Append(' ').Append(Ellipsis);
                break;
            }

            if (groups > 0)
            {
                builder.Append(' ');
            }

            builder.Append(Format(codePoints[index]));
            if (count > 1)
            {
                builder.Append(CultureInfo.InvariantCulture, $"\u00D7{count}");
            }

            groups++;
            index += count;
        }

        if (repeatCount > 1)
        {
            builder.Insert(0, '(').Append(CultureInfo.InvariantCulture, $")\u00D7{repeatCount}");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Возвращает безопасное представление последовательности кодовых точек (см. описание класса).
    /// Непарные суррогаты передаются как кодовые точки D800–DFFF и показываются подписью [U+D83D].
    /// </summary>
    public static string ToSafeDisplay(IReadOnlyList<int> codePoints, UnicodeReferenceData data)
    {
        ArgumentNullException.ThrowIfNull(codePoints);
        ArgumentNullException.ThrowIfNull(data);

        var builder = new StringBuilder();
        var previousIsVisibleBase = false;
        var shown = Math.Min(codePoints.Count, MaxDisplayedItems);
        for (var index = 0; index < shown; index++)
        {
            var codePoint = codePoints[index];
            var category = CharUnicodeInfo.GetUnicodeCategory(codePoint);

            if (codePoint == ' ')
            {
                builder.Append(VisibleSpace);
                previousIsVisibleBase = true;
            }
            else if (RequiresLabel(codePoint, category, data))
            {
                builder.Append('[').Append(GetLabel(codePoint, data)).Append(']');
                previousIsVisibleBase = false;
            }
            else if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark
                or UnicodeCategory.SpacingCombiningMark)
            {
                // Знак без видимой основы показывается на пунктирном круге, как в таблицах символов Unicode.
                if (!previousIsVisibleBase)
                {
                    builder.Append(DottedCircle);
                }

                builder.Append(char.ConvertFromUtf32(codePoint));
                previousIsVisibleBase = true;
            }
            else
            {
                builder.Append(char.ConvertFromUtf32(codePoint));
                previousIsVisibleBase = true;
            }
        }

        if (codePoints.Count > shown)
        {
            builder.Append(Ellipsis);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Подпись символа без скобок: сокращение из NameAliases.txt (ZWSP, NBSP, RLO) или «U+XXXX».
    /// Для табуляции используется общепринятое «TAB», а не первое сокращение из UCD («HT»).
    /// </summary>
    public static string GetLabel(int codePoint, UnicodeReferenceData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return codePoint == '\t' ? "TAB" : data.GetAbbreviation(codePoint) ?? Format(codePoint);
    }

    /// <summary>
    /// Определяет, нужно ли показывать символ подписью: всё, что не отображается как видимый знак
    /// или может нарушить отображение интерфейса.
    /// </summary>
    private static bool RequiresLabel(int codePoint, UnicodeCategory category, UnicodeReferenceData data)
    {
        if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
            or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
        {
            return true;
        }

        // Игнорируемые по умолчанию символы других категорий: селекторы вариантов (Mn),
        // заполнители хангыля (Lo), CGJ (Mn) и т. п. Символ U+FFFC отображается шрифтами по-разному.
        return data.HasProperty(codePoint, UnicodeProperty.DefaultIgnorableCodePoint) || codePoint == 0xFFFC;
    }
}
