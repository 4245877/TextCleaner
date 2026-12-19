using System.Globalization;
using System.Text;
using TextCleaner.Core.Models;
using TextCleaner.Core.Unicode;

namespace TextCleaner.Core.Rules.UnicodeNormalization;

/// <summary>
/// Проверяет соответствие текста форме нормализации NFC (UAX #15), не изменяя текст, и находит фрагменты не в NFC.
/// </summary>
/// <remarks>
/// <para>
/// Текст делится на участки перед символами, которые не могут взаимодействовать с предыдущими при нормализации
/// (класс комбинирования 0 и NFC_Quick_Check = Yes по встроенным данным UCD). Участки нормализуются независимо,
/// поэтому участок, все символы которого такие, заведомо в NFC, а остальные проверяются нормализацией .NET
/// (на Windows — библиотекой ICU). Решение о соответствии NFC принимает нормализация .NET, данные UCD только
/// указывают, где искать.
/// </para>
/// <para>
/// Непарные суррогаты не являются символами Unicode, и нормализация .NET отказывается обрабатывать текст с ними.
/// Поэтому текст делится на сегменты корректного UTF-16 и проверяется по частям; итог для такого текста —
/// «не в NFC», если найден фрагмент не в NFC, иначе «невозможно определить». Несимвол U+FFFE нормализация .NET
/// тоже не принимает, и он тоже разделяет сегменты, но на итог не влияет: это допустимая кодовая точка,
/// которая при нормализации не меняется и ни с чем не соединяется.
/// </para>
/// </remarks>
internal static class NormalizationChecker
{
    /// <summary>Наибольшая длина участка текста, проверяемого одним вызовом нормализации.</summary>
    private const int MaxWindowLength = 1 << 14;

    private const int CancellationCheckInterval = 1 << 16;

    private static readonly Lazy<bool> LazyIsAvailable = new(CheckAvailability);

    /// <summary>Работает ли нормализация Unicode в текущей среде выполнения.</summary>
    public static bool IsAvailable => LazyIsAvailable.Value;

    /// <summary>Проверяет текст.</summary>
    public static NormalizationCheck Check(string text, UnicodeReferenceData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(data);

        var state = new CheckState(text, data);
        var chunkStart = 0;
        var chunkIsSuspicious = false;
        var untilCancellationCheck = CancellationCheckInterval;

        for (var offset = 0; offset < text.Length;)
        {
            if (--untilCancellationCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                untilCancellationCheck = CancellationCheckInterval;
            }

            var unit = text[offset];
            if (unit < 0x300)
            {
                // Все символы до U+0300 имеют класс комбинирования 0 и NFC_Quick_Check = Yes.
                if (chunkIsSuspicious)
                {
                    state.AddSuspiciousChunk(chunkStart, offset);
                    chunkIsSuspicious = false;
                }

                chunkStart = offset;
                offset++;
                continue;
            }

            int codePoint;
            var length = 1;
            if (char.IsHighSurrogate(unit) && offset + 1 < text.Length && char.IsLowSurrogate(text[offset + 1]))
            {
                codePoint = char.ConvertToUtf32(unit, text[offset + 1]);
                length = 2;
            }
            else if (char.IsSurrogate(unit) || unit == '\uFFFE')
            {
                // Непарный суррогат и U+FFFE завершают сегмент: нормализация .NET их не принимает.
                if (chunkIsSuspicious)
                {
                    state.AddSuspiciousChunk(chunkStart, offset);
                    chunkIsSuspicious = false;
                }

                state.FlushWindow();
                state.HasUnpairedSurrogates |= char.IsSurrogate(unit);
                offset++;
                chunkStart = offset;
                continue;
            }
            else
            {
                codePoint = unit;
            }

            if (IsBoundaryBefore(codePoint, data))
            {
                if (chunkIsSuspicious)
                {
                    state.AddSuspiciousChunk(chunkStart, offset);
                    chunkIsSuspicious = false;
                }

                chunkStart = offset;
            }
            else
            {
                chunkIsSuspicious = true;
            }

            offset += length;
        }

        if (chunkIsSuspicious)
        {
            state.AddSuspiciousChunk(chunkStart, text.Length);
        }

        state.FlushWindow();
        return state.ToResult();
    }

    /// <summary>
    /// Может ли перед символом проходить граница независимой нормализации: символ не переупорядочивается
    /// (класс комбинирования 0) и не соединяется с предыдущим (NFC_Quick_Check = Yes).
    /// </summary>
    private static bool IsBoundaryBefore(int codePoint, UnicodeReferenceData data) =>
        data.GetCombiningClass(codePoint) == 0
        && (data.GetProperties(codePoint) & (UnicodeProperty.NfcQuickCheckNo | UnicodeProperty.NfcQuickCheckMaybe)) == 0;

    private static bool CheckAvailability()
    {
        try
        {
            return !"e\u0301".IsNormalized(NormalizationForm.FormC)
                && "\u00E9".IsNormalized(NormalizationForm.FormC)
                && string.Equals("e\u0301".Normalize(NormalizationForm.FormC), "\u00E9", StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException or NotSupportedException
            or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Состояние проверки: окно подозрительных участков и найденные фрагменты.</summary>
    private sealed class CheckState(string text, UnicodeReferenceData data)
    {
        private readonly List<TextSpan> _window = [];
        private readonly List<TextSpan> _fragments = [];
        private bool _hasSuspiciousChunks;

        public bool HasUnpairedSurrogates { get; set; }

        public void AddSuspiciousChunk(int start, int end)
        {
            _hasSuspiciousChunks = true;
            if (_window.Count > 0 && end - _window[0].Start > MaxWindowLength)
            {
                FlushWindow();
            }

            _window.Add(TextSpan.FromBounds(start, end));
        }

        /// <summary>
        /// Проверяет окно одним вызовом нормализации; если окно не в NFC, проверяет каждый его участок.
        /// Между участками окна лежат только символы, заведомо не меняющиеся при нормализации.
        /// </summary>
        public void FlushWindow()
        {
            if (_window.Count == 0)
            {
                return;
            }

            if (IsAvailable)
            {
                var windowSpan = TextSpan.FromBounds(_window[0].Start, _window[^1].End);
                if (!IsNormalized(windowSpan))
                {
                    var found = 0;
                    foreach (var chunk in _window)
                    {
                        if (!IsNormalized(chunk))
                        {
                            _fragments.Add(TrimUnaffectedPrefix(chunk));
                            found++;
                        }
                    }

                    if (found == 0)
                    {
                        _fragments.Add(windowSpan);
                    }
                }
            }

            _window.Clear();
        }

        public NormalizationCheck ToResult()
        {
            NormalizationCheckResult result;
            if (_fragments.Count > 0)
            {
                result = new NormalizationCheckResult(NormalizationStatus.NotNormalized, NormalizationUndeterminedReason.None, _fragments.Count);
            }
            else if (_hasSuspiciousChunks && !IsAvailable)
            {
                result = new NormalizationCheckResult(NormalizationStatus.Undetermined, NormalizationUndeterminedReason.NormalizationUnavailable, 0);
            }
            else if (HasUnpairedSurrogates)
            {
                result = new NormalizationCheckResult(NormalizationStatus.Undetermined, NormalizationUndeterminedReason.InvalidUtf16, 0);
            }
            else
            {
                result = new NormalizationCheckResult(NormalizationStatus.Normalized, NormalizationUndeterminedReason.None, 0);
            }

            return new NormalizationCheck(result, [.. _fragments]);
        }

        private bool IsNormalized(TextSpan span) =>
            text.AsSpan(span.Start, span.Length).IsNormalized(NormalizationForm.FormC);

        /// <summary>
        /// Убирает из начала участка не в NFC символы, которые не участвуют в нарушении: например, пробел перед
        /// знаком ангстрема U+212B или перенос строки перед знаком U+0341. Символ отделяется, если следующий
        /// за ним не взаимодействует с предыдущими или если он сам пробельный или управляющий: такие символы
        /// не начинают ни одной канонической композиции, поэтому со следующими знаками не соединяются.
        /// Буква остаётся вместе со своими знаками.
        /// </summary>
        private TextSpan TrimUnaffectedPrefix(TextSpan chunk)
        {
            var start = chunk.Start;
            while (true)
            {
                var next = start + (char.IsHighSurrogate(text[start]) && start + 1 < chunk.End ? 2 : 1);
                if (next >= chunk.End
                    || !(NeverComposes(start) || IsIndependentOfPrevious(next))
                    || !IsNormalized(TextSpan.FromBounds(start, next))
                    || IsNormalized(TextSpan.FromBounds(next, chunk.End)))
                {
                    return TextSpan.FromBounds(start, chunk.End);
                }

                start = next;
            }
        }

        /// <summary>
        /// Проверяет, что символ не взаимодействует с предыдущими: граница нормализации проходит перед началом его
        /// канонического разложения. Класса комбинирования 0 для этого недостаточно: гласная чамо U+1161 соединяется
        /// с предыдущей согласной, а разложение U+0F73 начинается со знака класса 129.
        /// </summary>
        private bool IsIndependentOfPrevious(int offset)
        {
            var decomposition = char.ConvertFromUtf32(char.ConvertToUtf32(text, offset)).Normalize(NormalizationForm.FormD);
            return IsBoundaryBefore(char.ConvertToUtf32(decomposition, 0), data);
        }

        /// <summary>
        /// Проверяет, что символ пробельный (White_Space) или управляющий (Cc). Ни одно каноническое разложение
        /// UCD 16.0 не начинается с такого символа, кроме одиночных разложений U+2000 и U+2001, которые обратно
        /// не составляются.
        /// </summary>
        private bool NeverComposes(int offset)
        {
            var codePoint = char.ConvertToUtf32(text, offset);
            return data.HasProperty(codePoint, UnicodeProperty.WhiteSpace)
                || CharUnicodeInfo.GetUnicodeCategory(codePoint) == UnicodeCategory.Control;
        }
    }
}
