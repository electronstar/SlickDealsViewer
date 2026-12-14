using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace SlickdealsViewer;

/// <summary>
/// Scales its content like browser zoom: the content is laid out in the width divided by the zoom,
/// so the cards re-wrap and nothing runs off the side.
/// </summary>
public sealed class ZoomPanel : Panel
{
    private readonly ScaleTransform _scale = new();
    private double _zoom = 1;

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = value;
            _scale.ScaleX = _scale.ScaleY = value;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width / Zoom, double.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.Width * Zoom);
            height = Math.Max(height, child.DesiredSize.Height * Zoom);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            child.RenderTransform = _scale;
            child.Arrange(new Rect(0, 0, finalSize.Width / Zoom, child.DesiredSize.Height));
        }

        return finalSize;
    }
}
