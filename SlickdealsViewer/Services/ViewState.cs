using System.Text.Json;

namespace SlickdealsViewer.Services;

/// <summary>Where the window was, in screen pixels. The bounds are the un-maximized ones.</summary>
public sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized);

/// <summary>view.json, next to the exe: window placement, zoom, sort order and collapsed sections.</summary>
public sealed class ViewState
{
    public WindowPlacement? Window { get; set; }
    public double Zoom { get; set; } = 1;
    public int Sort { get; set; }          // 0 newest, 1 most votes, 2 title
    public HashSet<string> Collapsed { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "view.json");

    public static ViewState Load()
    {
        try
        {
            var state = JsonSerializer.Deserialize<ViewState>(File.ReadAllText(FilePath), Options) ?? new();
            state.Collapsed ??= new();
            return state;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
}
