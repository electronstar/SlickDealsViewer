using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SlickdealsViewer.Models;
using SlickdealsViewer.Services;

namespace SlickdealsViewer.ViewModels;

public sealed class CategorySection : INotifyPropertyChanged
{
    private bool _isExpanded;

    public CategorySection(string name, IReadOnlyList<Deal> deals, bool isExpanded)
    {
        Name = name;
        Deals = deals;
        _isExpanded = isExpanded;
    }

    public string Name { get; }
    public IReadOnlyList<Deal> Deals { get; }
    public string CountText => $"({Deals.Count})";
    public string Chevron => IsExpanded ? "" : "";   // down, right

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Chevron)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>One button in the category row. Clicking jumps to its section; right-clicking hides or shows it.</summary>
public sealed class CategoryChip : INotifyPropertyChanged
{
    private readonly Action<CategoryChip> _changed;
    private bool _isEnabled;

    public CategoryChip(string name, bool isEnabled, Action<CategoryChip> changed)
    {
        Name = name;
        _isEnabled = isEnabled;
        _changed = changed;
    }

    public string Name { get; }
    public bool CanToggle => Name != Categorizer.Other;
    public double Opacity => IsEnabled ? 1 : 0.4;   // dim while hidden

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!CanToggle || _isEnabled == value) return;
            _isEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Opacity)));
            _changed(this);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private const string Hint = "Getting deals from Slickdeals…";

    private const double MinZoom = 0.5, MaxZoom = 2.0;

    private readonly CacheService _cache = new();
    private readonly ViewState _view = ViewState.Load();
    private readonly Dictionary<string, Deal> _frontpage = new();   // everything read this run
    private readonly Dictionary<string, Deal> _popular = new();
    private bool _showPopular;

    private FilterConfig _config = new();
    private DateTime? _updated;
    private string? _problem;          // the latest thing that went wrong
    private string _searchText = "";
    private string _statusText = Hint;
    private string _emptyText = Hint;

    public ObservableCollection<CategorySection> Sections { get; } = new();
    public ObservableCollection<CategoryChip> Chips { get; } = new();

    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public string EmptyText { get => _emptyText; private set => Set(ref _emptyText, value); }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value)) BuildSections();
        }
    }

    private bool _newOnly;

    /// <summary>Show only the deals marked NEW. Not remembered between launches.</summary>
    public bool? NewOnly
    {
        get => _newOnly;
        set
        {
            if (Set(ref _newOnly, value == true)) BuildSections();
        }
    }

    /// <summary>Show the Popular Deals list instead of the front page. Not remembered between launches.</summary>
    public bool ShowPopular
    {
        get => _showPopular;
        set
        {
            if (!Set(ref _showPopular, value)) return;
            BuildSections();
            UpdateStatus();
        }
    }

    // The list on screen.
    private Dictionary<string, Deal> Shown => ShowPopular ? _popular : _frontpage;

    public void Start()
    {
        if (!TryLoadConfig())
        {
            try { _config = FilterConfig.LoadDefault(); }
            catch (Exception ex) { _problem = $"filters.default.json: {ex.Message}"; }
        }

        BuildChips();
        UpdateStatus();
    }

    /// <summary>Adds the deals read from the page. A newer reading of a deal replaces the older one.</summary>
    public void AddDeals(IReadOnlyList<Deal> deals, bool popular = false)
    {
        _cache.MarkNew(deals, popular);
        var list = popular ? _popular : _frontpage;
        foreach (var deal in deals) list[deal.ThreadId] = deal;
        _updated = DateTime.Now;
        _problem = null;
        Categorize();
        if (popular == ShowPopular) BuildSections();

        try { _cache.Remember(deals, popular); }
        catch (Exception ex) { _problem = $"cache.json not saved: {ex.Message}"; }
        UpdateStatus();
    }

    /// <summary>Re-reads filters.json. An invalid file leaves the current settings in place.</summary>
    public void Reload()
    {
        if (TryLoadConfig())
        {
            BuildChips();
            Categorize();
            BuildSections();
        }

        UpdateStatus();
    }

    private void SaveCategory(CategoryChip chip)
    {
        var enabled = chip.IsEnabled;
        var definition = _config.Categories.FirstOrDefault(c => c.Name == chip.Name);
        if (definition is null) return;
        definition.Enabled = enabled;
        BuildSections();

        try
        {
            FilterConfig.SaveEnabled(chip.Name, enabled);
            _problem = null;
        }
        catch (Exception ex)
        {
            _problem = $"filters.json not saved: {ex.Message}";
        }

        UpdateStatus();
    }

    /// <summary>Position in the sort box: 0 newest, 1 most votes, 2 title.</summary>
    public int SortIndex
    {
        get => Math.Clamp(_view.Sort, 0, 2);
        set
        {
            if (value < 0 || value == SortIndex) return;
            _view.Sort = value;
            BuildSections();
            SaveView();
        }
    }

    private IEnumerable<Deal> Sorted(IEnumerable<Deal> deals)
    {
        return SortIndex switch
        {
            1 => deals.OrderByDescending(d => d.ScoreValue).ThenByDescending(d => d.Posted),
            2 => deals.OrderBy(d => d.Title, StringComparer.CurrentCultureIgnoreCase),
            _ => deals.OrderByDescending(d => d.Posted),
        };
    }

    public double Zoom => Math.Clamp(_view.Zoom, MinZoom, MaxZoom);
    public string ZoomText => $"{Zoom:P0}";

    /// <summary>Changes the zoom by a number of 10% steps; zero goes back to 100%.</summary>
    public void ChangeZoom(int steps)
    {
        var zoom = steps == 0 ? 1 : Math.Clamp(Math.Round(Zoom + steps * 0.1, 1), MinZoom, MaxZoom);
        if (zoom == Zoom) return;
        _view.Zoom = zoom;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Zoom)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ZoomText)));
        SaveView();
    }

    public WindowPlacement? WindowPlacement => _view.Window;

    public void SaveWindowPlacement(WindowPlacement placement)
    {
        _view.Window = placement;
        SaveView();
    }

    public void ToggleSection(CategorySection section)
    {
        section.IsExpanded = !section.IsExpanded;
        if (section.IsExpanded) _view.Collapsed.Remove(section.Name);
        else _view.Collapsed.Add(section.Name);
        SaveView();
    }

    private void SaveView()
    {
        try { _view.Save(); }
        catch (Exception ex) { ShowMessage($"view.json not saved: {ex.Message}"); }
    }

    public void ShowMessage(string message)
    {
        _problem = message;
        UpdateStatus();
    }

    private bool TryLoadConfig()
    {
        try
        {
            _config = FilterConfig.Load();
            _problem = null;
            return true;
        }
        catch (Exception ex)
        {
            _problem = $"filters.json not loaded: {ex.Message}";
            return false;
        }
    }

    private void Categorize()
    {
        var categorizer = new Categorizer(_config.Categories);
        foreach (var deal in _frontpage.Values.Concat(_popular.Values)) deal.Category = categorizer.Categorize(deal.Title);
    }

    // A to Z, with "Other" last.
    private IEnumerable<string> CategoryNames() =>
        _config.Categories.Select(c => c.Name)
            .Where(n => !string.Equals(n, Categorizer.Other, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .Append(Categorizer.Other);

    private bool IsVisible(string category) =>
        category == Categorizer.Other || _config.Categories.FirstOrDefault(c => c.Name == category)?.Enabled != false;

    private void BuildChips()
    {
        Chips.Clear();
        foreach (var name in CategoryNames())
        {
            Chips.Add(new CategoryChip(name, IsVisible(name), SaveCategory));
        }
    }

    private void BuildSections()
    {
        var byCategory = Shown.Values
            .Where(d => !_newOnly || d.IsNew)
            .Where(d => d.Title.Contains(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .ToLookup(d => d.Category, StringComparer.OrdinalIgnoreCase);

        Sections.Clear();
        foreach (var name in CategoryNames().Where(IsVisible))
        {
            var deals = Sorted(byCategory[name]).ToList();
            if (deals.Count > 0) Sections.Add(new CategorySection(name, deals, !_view.Collapsed.Contains(name)));
        }

        EmptyText = Sections.Count > 0 ? ""
            : Shown.Count == 0 ? (ShowPopular ? "No popular deals yet. The status bar shows whether they are still loading." : Hint)
            : _newOnly && !Shown.Values.Any(d => d.IsNew) ? "Nothing new since last time."
            : "Nothing matches the current filters.";
    }

    private void UpdateStatus()
    {
        var parts = new List<string>();
        if (_updated is { } updated)
        {
            parts.Add($"{Shown.Count} {(ShowPopular ? "popular " : "")}deals · {Shown.Values.Count(d => d.IsNew)} new · updated {updated:t}");
        }
        if (_problem is not null) parts.Add(_problem);
        StatusText = parts.Count > 0 ? string.Join("   |   ", parts) : Hint;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
