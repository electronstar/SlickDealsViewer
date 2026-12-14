using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using SlickdealsViewer.Models;
using SlickdealsViewer.Services;
using SlickdealsViewer.ViewModels;
using Windows.Graphics;
using Windows.System;

namespace SlickdealsViewer;

public sealed partial class MainWindow : Window
{
    private static readonly Uri Home = new("https://slickdeals.net/");
    private Task? _browserReady;

    public MainViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;
        RestoreWindow();

        ViewModel.Start();
        Zoomer.Zoom = ViewModel.Zoom;
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.Zoom)) Zoomer.Zoom = ViewModel.Zoom;
            if (e.PropertyName == nameof(ViewModel.ShowPopular))
            {
                StopGlide();
                DealsScroller.ChangeView(null, 0, null, true);
                if (_offsetBeforeSearch is not null) _offsetBeforeSearch = 0;   // it belonged to the other list
            }
            if (e.PropertyName == nameof(ViewModel.SearchText)) ScrollForSearch();
        };
        AddZoomKeys();
        // Clicking (the scroll bar too) or pressing a key ends a wheel glide, so the two do not fight.
        DealsView.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => StopGlide()), true);
        DealsView.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, _) => StopGlide()), true);
        Root.Loaded += GetDealsOnLaunch;   // the browser needs the window content to be loaded
        ShowDeals(false);
    }

    private double? _offsetBeforeSearch;   // where the unfiltered list was; null when not searching

    // Search results start at the top; clearing the box goes back to where the list was.
    private void ScrollForSearch()
    {
        var searching = ViewModel.SearchText.Trim().Length > 0;
        if (!searching && _offsetBeforeSearch is null) return;

        StopGlide();
        // This is called before the sections are rebuilt, so the offset is still the old one.
        if (searching) _offsetBeforeSearch ??= DealsScroller.VerticalOffset;
        var target = searching ? 0 : _offsetBeforeSearch.GetValueOrDefault();
        if (!searching) _offsetBeforeSearch = null;

        DispatcherQueue.TryEnqueue(() =>
        {
            DealsView.UpdateLayout();   // the new sections need a height before they can be scrolled
            DealsScroller.ChangeView(null, target, null, true);
        });
    }

    // Puts the window back where it was left, and saves its placement on closing.
    private void RestoreWindow()
    {
        var saved = ViewModel.WindowPlacement;
        if (saved is null)
        {
            AppWindow.Resize(new SizeInt32(1400, 950));
        }
        else
        {
            // Keep it on a screen that still exists, in case a monitor has gone or changed.
            var area = DisplayArea.GetFromRect(
                new RectInt32(saved.X, saved.Y, saved.Width, saved.Height), DisplayAreaFallback.Nearest).WorkArea;
            var width = Math.Min(Math.Max(saved.Width, 600), area.Width);
            var height = Math.Min(Math.Max(saved.Height, 400), area.Height);
            AppWindow.MoveAndResize(new RectInt32(
                Math.Clamp(saved.X, area.X, area.X + area.Width - width),
                Math.Clamp(saved.Y, area.Y, area.Y + area.Height - height),
                width, height));
        }

        // Remember the last un-maximized bounds; a maximized or minimized window reports other ones.
        var bounds = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        var maximized = saved?.Maximized == true;
        if (maximized && AppWindow.Presenter is OverlappedPresenter presenter) presenter.Maximize();

        AppWindow.Changed += (window, _) =>
        {
            if (window.Presenter is not OverlappedPresenter { State: not OverlappedPresenterState.Minimized } current) return;
            maximized = current.State == OverlappedPresenterState.Maximized;
            if (!maximized) bounds = new RectInt32(window.Position.X, window.Position.Y, window.Size.Width, window.Size.Height);
        };
        AppWindow.Closing += (_, _) => ViewModel.SaveWindowPlacement(
            new WindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height, maximized));
    }

    // The browser is started on first use.
    private Task BrowserReadyAsync()
    {
        if (_browserReady is null || _browserReady.IsFaulted) _browserReady = StartBrowserAsync();
        return _browserReady;
    }

    private async Task StartBrowserAsync()
    {
        await Browser.EnsureCoreWebView2Async();

        // Links that want a new window go to the default browser.
        Browser.CoreWebView2.NewWindowRequested += async (_, e) =>
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http")
            {
                await Launcher.LaunchUriAsync(uri);
            }
        };
    }

    private async void GetDealsOnLaunch(object sender, RoutedEventArgs e)
    {
        Root.Loaded -= GetDealsOnLaunch;
        await GetDealsAsync();
    }

    // Loads the home page and reads its cards, then the popular list. Runs once, at launch.
    private async Task GetDealsAsync()
    {
        const string Retry = "Close and reopen the app to try again.";
        try
        {
            var deals = await LoadAndReadAsync();
            if (deals.Count == 0)
            {
                ViewModel.ShowMessage($"No deal cards found. Slickdeals may be unreachable or have changed its layout. {Retry}");
                return;
            }

            ViewModel.AddDeals(deals);
            ShowDeals(true);
        }
        catch (Exception ex)
        {
            ViewModel.ShowMessage($"Could not get deals: {ex.Message} {Retry}");
            return;
        }

        // The front page is on screen already; the popular list follows in the hidden browser.
        await AddPopularAsync();
        Browser.Close();   // nothing else is read, and it would hold about a gigabyte
    }

    private async Task AddPopularAsync()
    {
        const string Retry = "Close and reopen the app to try again.";
        try
        {
            ViewModel.ShowMessage("Loading popular deals…");
            var popular = await ReadPopularAsync();
            if (popular.Count == 0)
            {
                ViewModel.ShowMessage($"No popular deals found. {Retry}");
                return;
            }

            ViewModel.AddDeals(popular, popular: true);
        }
        catch (Exception ex)
        {
            ViewModel.ShowMessage($"Could not get popular deals: {ex.Message} {Retry}");
        }
    }

    private async Task<IReadOnlyList<Deal>> ReadPopularAsync()
    {
        const int Pages = 5;   // as many as the site offers
        var deals = new Dictionary<string, Deal>();
        for (var page = 1; page <= Pages; page++)
        {
            await NavigateAsync(new Uri(Home, $"deals/?page={page}&sort=recent"));
            var before = deals.Count;
            var json = await Browser.CoreWebView2.ExecuteScriptAsync(PageReader.PopularScript);
            foreach (var deal in PageReader.Parse(json)) deals.TryAdd(deal.ThreadId, deal);

            // Past the last page the site goes back to the first, so nothing is added.
            if (deals.Count == before) break;
        }

        return deals.Values.ToList();
    }

    // Returns once the new document is there, so the old one is not read.
    private async Task NavigateAsync(Uri address)
    {
        var arrived = new TaskCompletionSource();
        void OnContent(CoreWebView2 sender, CoreWebView2DOMContentLoadedEventArgs args) => arrived.TrySetResult();
        Browser.CoreWebView2.DOMContentLoaded += OnContent;
        try
        {
            Browser.CoreWebView2.Navigate(address.AbsoluteUri);
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            Browser.CoreWebView2.DOMContentLoaded -= OnContent;
        }
    }

    private async Task<IReadOnlyList<Deal>> ReadPageAsync() =>
        PageReader.Parse(await Browser.CoreWebView2.ExecuteScriptAsync(PageReader.Script));

    private async Task<IReadOnlyList<Deal>> LoadAndReadAsync()
    {
        ShowDeals(false);
        ViewModel.ShowMessage("Loading Slickdeals…");
        await BrowserReadyAsync();

        await NavigateAsync(Home);

        // The page fills in its cards afterwards. Read until the number stops growing.
        IReadOnlyList<Deal> deals = Array.Empty<Deal>();
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1.5));
            var latest = await ReadPageAsync();
            var settled = latest.Count > 0 && latest.Count == deals.Count;
            deals = latest;
            if (settled) break;
        }

        return deals;
    }

    private void ShowDeals(bool show)
    {
        DealsView.Visibility = CardBindings.VisibleIf(show);
        Browser.Visibility = CardBindings.VisibleIf(!show);
        SearchBox.IsEnabled = show;
        SortBox.IsEnabled = show;
        NewOnlyButton.IsEnabled = show;
        PopularSwitch.IsEnabled = show;
        ZoomControls.Visibility = CardBindings.VisibleIf(show);   // the page has its own zoom
    }

    private void Section_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CategorySection section }) ViewModel.ToggleSection(section);
    }

    private void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CategoryChip chip }) return;
        chip.IsEnabled = true;   // a hidden section is shown again
        ScrollToSection(chip.Name);
    }

    private void Chip_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is Button { Tag: CategoryChip chip }) chip.IsEnabled = !chip.IsEnabled;
        e.Handled = true;
    }

    // Puts the section's heading at the top, opening it if it is collapsed. A section with no
    // matching deals is not on screen, so nothing happens.
    private void ScrollToSection(string name)
    {
        StopGlide();
        var section = ViewModel.Sections.FirstOrDefault(s => s.Name == name);
        if (section is null) return;
        if (!section.IsExpanded) ViewModel.ToggleSection(section);
        DealsView.UpdateLayout();

        if (SectionList.ContainerFromItem(section) is UIElement element)
        {
            // Measured against the zoom panel, so the zoom is already included.
            var top = element.TransformToVisual(Zoomer).TransformPoint(default).Y;
            DealsScroller.ChangeView(null, top, null);
        }
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ViewModel.ChangeZoom(1);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ViewModel.ChangeZoom(-1);

    private void ZoomReset_Click(object sender, RoutedEventArgs e) => ViewModel.ChangeZoom(0);

    // The wheel is handled here rather than by the ScrollViewer, whose steps are large: each notch
    // moves a shorter way, and the view glides there.
    private const double WheelStep = 100;      // per notch; make larger to scroll faster
    private const double GlideSeconds = 0.07;  // how quickly the view catches up

    private readonly Stopwatch _glideClock = new();
    private double _glidePosition, _glideTarget;
    private bool _gliding;

    private void Deals_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(Zoomer).Properties;
        var delta = properties.MouseWheelDelta;
        if (e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control))
        {
            StopGlide();
            if (delta != 0) ViewModel.ChangeZoom(Math.Sign(delta));
        }
        else
        {
            if (properties.IsHorizontalMouseWheel || delta == 0) return;
            Glide(-delta / 120.0 * WheelStep);   // 120 is one notch
        }

        e.Handled = true;   // otherwise the list scrolls as well
    }

    private void Glide(double distance)
    {
        if (!_gliding)
        {
            _glidePosition = _glideTarget = DealsScroller.VerticalOffset;
            _gliding = true;
            _glideClock.Restart();
            CompositionTarget.Rendering += GlideFrame;
        }

        // Turning the wheel back takes effect at once instead of using up what is left.
        if (Math.Sign(distance) != Math.Sign(_glideTarget - _glidePosition)) _glideTarget = _glidePosition;
        _glideTarget = Math.Clamp(_glideTarget + distance, 0, DealsScroller.ScrollableHeight);
    }

    private void GlideFrame(object? sender, object e)
    {
        var seconds = _glideClock.Elapsed.TotalSeconds;
        _glideClock.Restart();
        _glidePosition += (_glideTarget - _glidePosition) * (1 - Math.Exp(-seconds / GlideSeconds));
        var arrived = Math.Abs(_glideTarget - _glidePosition) < 0.5;
        if (arrived) _glidePosition = _glideTarget;
        DealsScroller.ChangeView(null, _glidePosition, null, true);
        if (arrived) StopGlide();
    }

    private void StopGlide()
    {
        if (!_gliding) return;
        _gliding = false;
        CompositionTarget.Rendering -= GlideFrame;
    }

    // Ctrl with +, - or 0, from the main keys or the number pad. Only active while the deals are showing.
    private void AddZoomKeys()
    {
        const VirtualKey Plus = (VirtualKey)187, Minus = (VirtualKey)189;
        foreach (var (key, steps) in new[]
        {
            (Plus, 1), (VirtualKey.Add, 1),
            (Minus, -1), (VirtualKey.Subtract, -1),
            (VirtualKey.Number0, 0), (VirtualKey.NumberPad0, 0),
        })
        {
            var accelerator = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
            accelerator.Invoked += (_, args) =>
            {
                ViewModel.ChangeZoom(steps);
                args.Handled = true;
            };
            DealsView.KeyboardAccelerators.Add(accelerator);
        }

        DealsView.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    private void ReloadFilters_Click(object sender, RoutedEventArgs e) => ViewModel.Reload();

    private void EditFilters_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(FilterConfig.FilePath) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // No program is associated with .json files.
            try { Process.Start("notepad.exe", $"\"{FilterConfig.FilePath}\""); }
            catch (Win32Exception ex) { ViewModel.ShowMessage($"Could not open filters.json: {ex.Message}"); }
        }
    }

    private async void Card_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Deal deal })
        {
            await Launcher.LaunchUriAsync(deal.Link);
        }
    }
}
