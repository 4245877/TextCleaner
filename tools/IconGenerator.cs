#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property PublishAot=false

// Генератор значка приложения TextCleaner.
//
// Рисует значок средствами WPF — синий скруглённый квадрат, белая буква «T» и жёлтая искра — и записывает файл ICO
// в src/TextCleaner.Desktop/Resources/Icons/TextCleaner.ico. Каждый размер отрисовывается из векторного рисунка
// отдельно, поэтому мелкие значки не получаются уменьшением крупного. Вручную файл значка не редактируется.
//
// Запуск из корня репозитория:
//   dotnet run tools/IconGenerator.cs [-- <выходной файл>]

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class IconGenerator
{
    private const string DefaultOutput = "src/TextCleaner.Desktop/Resources/Icons/TextCleaner.ico";

    /// <summary>Размеры, из которых Windows выбирает значок для заголовка окна, панели задач и проводника.</summary>
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 256];

    [STAThread]
    private static void Main(string[] args)
    {
        var output = args.Length > 0 ? args[0] : DefaultOutput;
        var icon = CreateIcon();
        var blobs = Sizes.Select(size => size == 256 ? EncodePng(Render(icon, size)) : EncodeDib(Render(icon, size), size)).ToList();
        WriteIco(output, blobs);
        Console.WriteLine($"{output}: размеров {Sizes.Length}, байт {new FileInfo(output).Length}");
    }

    /// <summary>Рисунок в системе координат 16 × 16: на этой сетке линии буквы совпадают с пикселями.</summary>
    private static DrawingGroup CreateIcon()
    {
        var background = new LinearGradientBrush(Color.FromRgb(0x2B, 0x88, 0xD8), Color.FromRgb(0x0C, 0x58, 0x9C), 90);
        var sparkle = new SolidColorBrush(Color.FromRgb(0xFF, 0xD3, 0x4D));
        var icon = new DrawingGroup();
        icon.Children.Add(new GeometryDrawing(background, null, new RectangleGeometry(new Rect(1, 1, 14, 14), 3, 3)));
        icon.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(4, 4, 8, 2))));
        icon.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(7, 6, 2, 6))));
        icon.Children.Add(new GeometryDrawing(sparkle, null, CreateSparkle(new Point(12.4, 11.4), 2.2)));
        icon.Freeze();
        return icon;
    }

    /// <summary>Четырёхлучевая искра с вогнутыми сторонами.</summary>
    private static PathGeometry CreateSparkle(Point center, double radius)
    {
        var inner = radius * 0.18;
        var figure = new PathFigure { StartPoint = new Point(center.X, center.Y - radius), IsClosed = true };
        figure.Segments.Add(new QuadraticBezierSegment(new Point(center.X + inner, center.Y - inner), new Point(center.X + radius, center.Y), true));
        figure.Segments.Add(new QuadraticBezierSegment(new Point(center.X + inner, center.Y + inner), new Point(center.X, center.Y + radius), true));
        figure.Segments.Add(new QuadraticBezierSegment(new Point(center.X - inner, center.Y + inner), new Point(center.X - radius, center.Y), true));
        figure.Segments.Add(new QuadraticBezierSegment(new Point(center.X - inner, center.Y - inner), new Point(center.X, center.Y - radius), true));
        return new PathGeometry([figure]);
    }

    private static RenderTargetBitmap Render(Drawing icon, int size)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(size / 16.0, size / 16.0));
            context.DrawDrawing(icon);
            context.Pop();
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    private static byte[] EncodePng(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// 32-битный DIB, как в классических значках: строки снизу вверх, альфа-канал без предварительного умножения,
    /// за ним нулевая маска AND (прозрачность задаёт альфа-канал).
    /// </summary>
    private static byte[] EncodeDib(BitmapSource image, int size)
    {
        var pixels = new byte[size * size * 4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
        var maskSize = (size + 31) / 32 * 4 * size;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);                // размер BITMAPINFOHEADER
        writer.Write(size);
        writer.Write(size * 2);          // высота изображения и маски вместе
        writer.Write((ushort)1);         // плоскостей
        writer.Write((ushort)32);        // бит на пиксель
        writer.Write(0);                 // без сжатия
        writer.Write(pixels.Length + maskSize);
        writer.Write(new byte[16]);      // разрешение и палитра не используются
        for (var row = size - 1; row >= 0; row--)
        {
            writer.Write(pixels, row * size * 4, size * 4);
        }

        writer.Write(new byte[maskSize]);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteIco(string path, List<byte[]> blobs)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((ushort)0);         // зарезервировано
        writer.Write((ushort)1);         // тип: значок
        writer.Write((ushort)Sizes.Length);
        var offset = 6 + (16 * Sizes.Length);
        for (var i = 0; i < Sizes.Length; i++)
        {
            writer.Write((byte)(Sizes[i] % 256)); // 256 записывается как 0
            writer.Write((byte)(Sizes[i] % 256));
            writer.Write((ushort)0);     // число цветов палитры (палитры нет) и зарезервированный байт
            writer.Write((ushort)1);     // плоскостей
            writer.Write((ushort)32);    // бит на пиксель
            writer.Write(blobs[i].Length);
            writer.Write(offset);
            offset += blobs[i].Length;
        }

        foreach (var blob in blobs)
        {
            writer.Write(blob);
        }
    }
}
