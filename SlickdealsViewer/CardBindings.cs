using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace SlickdealsViewer;

/// <summary>Functions used by x:Bind in the card template.</summary>
public static class CardBindings
{
    public static ImageSource? Thumbnail(string? url) =>
        url is null ? null : new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = 300, UriSource = new Uri(url) };

    public static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility VisibleIfText(string value) => VisibleIf(value.Length > 0);
}
