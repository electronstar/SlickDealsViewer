using System.Text.Json;
using SlickdealsViewer.Models;

namespace SlickdealsViewer.Services;

/// <summary>cache.json: the deals seen before, used to mark the others as new.</summary>
public sealed class CacheService
{
    private const int KeepDays = 30;

    private sealed class CacheFile
    {
        public Dictionary<string, DateTime> Seen { get; set; } = new();   // thread id -> last seen (UTC)
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "cache.json");

    private readonly Dictionary<string, DateTime> _seen = Load();

    // What was known at startup. It does not change while the app runs, so NEW badges
    // survive reading the page again.
    private readonly HashSet<string> _baseline;

    public CacheService() => _baseline = new HashSet<string>(_seen.Keys);

    private static Dictionary<string, DateTime> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(FilePath), Options)?.Seen ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();   // first run, or unreadable
        }
    }

    private const string PopularPrefix = "popular:";

    // The two lists are remembered apart, so a deal that moves to the front page is new there.
    private static string Key(Deal deal, bool popular) => popular ? PopularPrefix + deal.ThreadId : deal.ThreadId;

    public void MarkNew(IEnumerable<Deal> deals, bool popular)
    {
        // Nothing is marked the first time a list is read.
        var known = _baseline.Any(k => k.StartsWith(PopularPrefix, StringComparison.Ordinal) == popular);
        foreach (var deal in deals)
        {
            deal.IsNew = known && !_baseline.Contains(Key(deal, popular));
        }
    }

    /// <summary>
    /// Adds these deals to the file. Earlier ones are kept for a while, because a shorter scroll
    /// reads fewer cards and must not make the rest look new next time.
    /// </summary>
    public void Remember(IEnumerable<Deal> deals, bool popular)
    {
        var now = DateTime.UtcNow;
        foreach (var deal in deals) _seen[Key(deal, popular)] = now;

        var cutoff = now.AddDays(-KeepDays);
        foreach (var id in _seen.Where(p => p.Value < cutoff).Select(p => p.Key).ToList()) _seen.Remove(id);

        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new CacheFile { Seen = _seen }, Options));
        File.Move(temp, FilePath, overwrite: true);
    }
}
