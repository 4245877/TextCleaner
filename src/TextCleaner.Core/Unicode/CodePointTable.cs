namespace TextCleaner.Core.Unicode;

/// <summary>
/// Таблица значений для всего кодового пространства Unicode (U+0000–U+10FFFF) с доступом за O(1).
/// </summary>
/// <remarks>
/// Кодовое пространство разбито на страницы по 256 кодовых точек. Страницы, все значения которых
/// одинаковы (большинство страниц), хранятся в одном общем экземпляре, поэтому таблица занимает
/// десятки и сотни килобайт, а не мегабайты. После построения таблица неизменна и потокобезопасна.
/// </remarks>
/// <typeparam name="T">Тип значения.</typeparam>
internal sealed class CodePointTable<T>
    where T : struct
{
    /// <summary>Число кодовых точек Unicode (U+0000–U+10FFFF).</summary>
    public const int CodeSpaceSize = 0x110000;

    private const int PageBits = 8;
    private const int PageSize = 1 << PageBits;
    private const int PageMask = PageSize - 1;
    private const int PageCount = CodeSpaceSize >> PageBits;

    private readonly T[][] _pages;

    private CodePointTable(T[][] pages)
    {
        _pages = pages;
    }

    /// <summary>
    /// Возвращает значение для кодовой точки. Для значений вне кодового пространства возвращает значение по умолчанию.
    /// </summary>
    public T this[int codePoint] =>
        (uint)codePoint < CodeSpaceSize ? _pages[codePoint >> PageBits][codePoint & PageMask] : default;

    /// <summary>
    /// Построитель таблицы: значения задаются по диапазонам, затем таблица фиксируется методом <see cref="Build"/>.
    /// </summary>
    public sealed class Builder
    {
        private readonly T[]?[] _pages = new T[]?[PageCount];

        /// <summary>
        /// Изменяет значения в диапазоне кодовых точек <paramref name="start"/>..<paramref name="end"/> включительно.
        /// </summary>
        public void Update(int start, int end, Func<T, T> update)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(start);
            ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(end, CodeSpaceSize);
            ArgumentNullException.ThrowIfNull(update);

            for (var codePoint = start; codePoint <= end; codePoint++)
            {
                var page = _pages[codePoint >> PageBits] ??= new T[PageSize];
                page[codePoint & PageMask] = update(page[codePoint & PageMask]);
            }
        }

        /// <summary>Задаёт одно значение для диапазона кодовых точек.</summary>
        public void Set(int start, int end, T value) => Update(start, end, _ => value);

        /// <summary>Задаёт значение для одной кодовой точки.</summary>
        public void Set(int codePoint, T value)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(codePoint);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(codePoint, CodeSpaceSize);

            var page = _pages[codePoint >> PageBits] ??= new T[PageSize];
            page[codePoint & PageMask] = value;
        }

        /// <summary>
        /// Фиксирует таблицу. Страницы с одинаковыми значениями объединяются в общий экземпляр.
        /// </summary>
        public CodePointTable<T> Build()
        {
            var comparer = EqualityComparer<T>.Default;
            var uniformPages = new Dictionary<T, T[]>();
            var pages = new T[PageCount][];

            for (var index = 0; index < PageCount; index++)
            {
                var page = _pages[index];
                var first = page is null ? default : page[0];
                if (page is null || Array.TrueForAll(page, value => comparer.Equals(value, first)))
                {
                    if (!uniformPages.TryGetValue(first, out var uniform))
                    {
                        uniform = new T[PageSize];
                        Array.Fill(uniform, first);
                        uniformPages.Add(first, uniform);
                    }

                    pages[index] = uniform;
                }
                else
                {
                    pages[index] = page;
                }
            }

            return new CodePointTable<T>(pages);
        }
    }
}
