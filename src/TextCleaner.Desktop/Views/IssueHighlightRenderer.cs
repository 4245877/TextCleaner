using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using TextCleaner.Core.Models;

namespace TextCleaner.Desktop.Views;

/// <summary>
/// Подсвечивает в поле исходного текста фрагмент замечания, выбранного в списке: рамка и заливка цветом уровня
/// важности. Фрагмент нулевой ширины (невидимые символы — ZWSP, управляющие символы направления и т. п.)
/// показывается узкой вертикальной меткой, потому что обычное выделение такого фрагмента не видно.
/// </summary>
/// <remarks>
/// Подсветка только рисуется поверх слоя выделения и не изменяет ни текст, ни выделение редактора.
/// </remarks>
internal sealed class IssueHighlightRenderer : IBackgroundRenderer
{
    private const double MinimumWidth = 3;
    private const byte FillAlpha = 0x38;

    private TextSpan? _span;
    private Brush? _fill;
    private Pen? _outline;

    /// <inheritdoc />
    public KnownLayer Layer => KnownLayer.Selection;

    /// <summary>Подсвечивает фрагмент <paramref name="span"/> цветом <paramref name="color"/>.</summary>
    public void Show(TextSpan span, Color color)
    {
        var fill = new SolidColorBrush(Color.FromArgb(FillAlpha, color.R, color.G, color.B));
        fill.Freeze();
        var outlineBrush = new SolidColorBrush(color);
        outlineBrush.Freeze();
        var outline = new Pen(outlineBrush, 1);
        outline.Freeze();

        _span = span;
        _fill = fill;
        _outline = outline;
    }

    /// <summary>Убирает подсветку.</summary>
    public void Clear() => _span = null;

    /// <inheritdoc />
    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(textView);
        ArgumentNullException.ThrowIfNull(drawingContext);

        // Фрагмент мог устареть, если текст изменился до того, как подсветку убрали
        if (_span is not { } span || textView.Document is not { } document || span.End > document.TextLength
            || !textView.VisualLinesValid)
        {
            return;
        }

        var segment = new TextSegment { StartOffset = span.Start, EndOffset = span.End };
        var drawn = false;
        foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
        {
            DrawMarker(drawingContext, rect);
            drawn = true;
        }

        if (!drawn)
        {
            // Для фрагмента без ширины прямоугольников может не быть: метка ставится в его начало
            var position = new TextViewPosition(document.GetLocation(span.Start));
            var top = textView.GetVisualPosition(position, VisualYPosition.LineTop);
            var bottom = textView.GetVisualPosition(position, VisualYPosition.LineBottom);
            if (!double.IsNaN(top.X))
            {
                DrawMarker(drawingContext, new Rect(top - textView.ScrollOffset, bottom - textView.ScrollOffset));
            }
        }
    }

    private void DrawMarker(DrawingContext drawingContext, Rect rect)
    {
        if (rect.Width < MinimumWidth)
        {
            rect = new Rect(rect.X - ((MinimumWidth - rect.Width) / 2), rect.Y, MinimumWidth, rect.Height);
        }

        drawingContext.DrawRectangle(_fill, _outline, rect);
    }
}
