using System.Text;
using TextCleaner.Core.Analysis;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.Homoglyphs;

/// <summary>
/// Соответствие латинских и кириллических букв одинакового начертания и признаки букв.
/// </summary>
/// <remarks>
/// Буква рассматривается вместе с её комбинируемыми знаками и в канонической форме, поэтому «ï» одним символом
/// и «i» со знаком U+0308 — одна и та же буква: решение не зависит от формы нормализации текста.
/// </remarks>
internal static class HomoglyphTable
{
    /// <summary>Апостроф ʼ (U+02BC): по категории Unicode — буква, но здесь рассматривается как апостроф.</summary>
    public const char ModifierApostrophe = '\u02BC';

    /// <summary>Латинские буквы, у которых есть кириллические буквы того же начертания.</summary>
    private const string LatinLetters = "aceiopxyABCEHIKMOPTX";

    /// <summary>Кириллические буквы того же начертания в том же порядке: а с е і о р х у, А В С Е Н І К М О Р Т Х.</summary>
    private const string CyrillicLetters =
        "\u0430\u0441\u0435\u0456\u043E\u0440\u0445\u0443\u0410\u0412\u0421\u0415\u041D\u0406\u041A\u041C\u041E\u0420\u0422\u0425";

    private const string LatinVowels = "aeioyAEIO";

    private const string UkrainianAlphabet = "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя";

    private const string UkrainianOnlyLetters = "іїєґ";

    /// <summary>Граница таблицы готовых признаков: латиница, кириллица и всё, что кодируется до них.</summary>
    private const int TableSize = 0x530;

    private static readonly int LatinScript = UnicodeReferenceData.Instance.GetScriptId("Latin");

    private static readonly int CyrillicScript = UnicodeReferenceData.Instance.GetScriptId("Cyrillic");

    private static readonly LetterTraits[] Table = BuildTable();

    /// <summary>Возвращает признаки одиночного символа или <see cref="LetterTraits.None"/>, если это не буква.</summary>
    public static LetterTraits GetTraits(int codePoint)
    {
        if ((uint)codePoint < TableSize)
        {
            return Table[codePoint];
        }

        return AnalysisContext.IsLetter(codePoint) ? GetLetterTraits(char.ConvertFromUtf32(codePoint)) : LetterTraits.None;
    }

    /// <summary>Возвращает признаки буквы с её комбинируемыми знаками.</summary>
    public static LetterTraits GetLetterTraits(string letter)
    {
        ArgumentException.ThrowIfNullOrEmpty(letter);

        var codePoint = char.ConvertToUtf32(letter, 0);
        var script = UnicodeReferenceData.Instance.GetScriptId(codePoint);
        LetterTraits traits;
        if (script == LatinScript)
        {
            traits = ToCyrillic(letter) switch
            {
                null => LetterTraits.LatinOnly,
                "ї" or "Ї" => LetterTraits.LatinLookalike | LetterTraits.Ukrainian,
                _ => LetterTraits.LatinLookalike,
            };
        }
        else if (script == CyrillicScript)
        {
            traits = GetCyrillicTraits(letter.Normalize(NormalizationForm.FormC)[0]);
        }
        else
        {
            traits = LetterTraits.OtherScript;
        }

        return traits | (Rune.IsUpper(new Rune(codePoint)) ? LetterTraits.Uppercase : LetterTraits.Lowercase);
    }

    /// <summary>
    /// Возвращает кириллическую букву того же начертания (в форме NFC) для латинской буквы с её комбинируемыми
    /// знаками или <see langword="null"/>, если однозначного соответствия нет. Из знаков допускаются ударение
    /// над гласной и две точки: «ï» → «ї», «ë» → «ё».
    /// </summary>
    public static string? ToCyrillic(string letter)
    {
        ArgumentException.ThrowIfNullOrEmpty(letter);

        var decomposed = letter.Normalize(NormalizationForm.FormD);
        var index = LatinLetters.IndexOf(decomposed[0], StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var cyrillic = CyrillicLetters[index];
        return decomposed[1..] switch
        {
            "" => cyrillic.ToString(),
            "\u0301" when LatinVowels.Contains(decomposed[0], StringComparison.Ordinal) => cyrillic + "\u0301",
            "\u0308" when decomposed[0] is 'i' or 'I' or 'e' or 'E' => (cyrillic + "\u0308").Normalize(NormalizationForm.FormC),
            _ => null,
        };
    }

    /// <summary>Возвращает строчную основу латинской буквы без комбинируемых знаков, например «i» для «Ï».</summary>
    public static char GetLatinBase(string letter)
    {
        ArgumentException.ThrowIfNullOrEmpty(letter);

        return char.ToLowerInvariant(letter.Normalize(NormalizationForm.FormD)[0]);
    }

    private static LetterTraits GetCyrillicTraits(char letter)
    {
        var traits = CyrillicLetters.Contains(letter, StringComparison.Ordinal)
            ? LetterTraits.CyrillicLookalike
            : LetterTraits.CyrillicOnly;
        var lowercase = char.ToLowerInvariant(letter);
        if (UkrainianOnlyLetters.Contains(lowercase, StringComparison.Ordinal))
        {
            return traits | LetterTraits.Ukrainian;
        }

        return UkrainianAlphabet.Contains(lowercase, StringComparison.Ordinal) ? traits : traits | LetterTraits.NotUkrainian;
    }

    private static LetterTraits[] BuildTable()
    {
        var table = new LetterTraits[TableSize];
        for (var codePoint = 0; codePoint < table.Length; codePoint++)
        {
            if (AnalysisContext.IsLetter(codePoint) && codePoint != ModifierApostrophe)
            {
                table[codePoint] = GetLetterTraits(char.ConvertFromUtf32(codePoint));
            }
        }

        return table;
    }
}
