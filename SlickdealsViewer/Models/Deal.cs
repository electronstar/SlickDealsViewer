using System.Globalization;

namespace SlickdealsViewer.Models;

/// <summary>One deal card. The text fields are kept as the site shows them.</summary>
public sealed class Deal
{
    public string ThreadId { get; init; } = "";
    public string Title { get; init; } = "";
    public Uri Link { get; init; } = null!;
    public string? ImageUrl { get; init; }
    public DateTime? Posted { get; init; }            // local time, for sorting
    public string PostedText { get; init; } = "";     // "Today 6:51 AM"
    public string Price { get; init; } = "";          // "$99", "Free", "15% Off", "from $191"
    public string OriginalPrice { get; init; } = "";
    public string ExtraInfo { get; init; } = "";      // "+ Free S&H"
    public string Store { get; init; } = "";
    public string Score { get; init; } = "";
    public string Comments { get; init; } = "";
    public bool IsHot { get; init; }
    public bool IsPromoted { get; init; }
    public int? PercentOff { get; init; }
    public string Category { get; set; } = "Other";
    public bool IsNew { get; set; }                   // not seen before this run

    // "+26", "1,204" or "1.5k" as a number, for sorting.
    public double ScoreValue
    {
        get
        {
            var text = Score.Replace(",", "").Trim();
            var thousands = text.EndsWith('k') || text.EndsWith('K');
            if (thousands) text = text[..^1];
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value * (thousands ? 1000 : 1) : 0;
        }
    }

    public string PercentOffDisplay => PercentOff is { } p ? $"-{p}%" : "";
    public string Votes => $"▲ {(Score.Length > 0 ? Score : "0")}   💬 {(Comments.Length > 0 ? Comments : "0")}";
}
