using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace SlickdealsViewer;

/// <summary>Places children side by side at their own widths, starting a new line when one does not fit.</summary>
public sealed class WrapPanel : Panel
{
    private const double ColumnSpacing = 8, RowSpacing = 6;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Layout(availableSize.Width, arrange: false);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Layout(finalSize.Width, arrange: true);
        return finalSize;
    }

    // Walks the lines once, for both passes, and returns the space they take.
    private Size Layout(double width, bool arrange)
    {
        double x = 0, y = 0, lineHeight = 0, widest = 0;
        foreach (UIElement child in Children)
        {
            var size = child.DesiredSize;
            if (x > 0 && x + size.Width > width)
            {
                x = 0;
                y += lineHeight + RowSpacing;
                lineHeight = 0;
            }

            if (arrange) child.Arrange(new Rect(x, y, size.Width, size.Height));
            widest = Math.Max(widest, x + size.Width);
            x += size.Width + ColumnSpacing;
            lineHeight = Math.Max(lineHeight, size.Height);
        }

        return new Size(widest, y + lineHeight);
    }
}
