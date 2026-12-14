using System.Text.RegularExpressions;
using SlickdealsViewer.Models;

namespace SlickdealsViewer.Services;

/// <summary>The site's cards carry no category, so one is picked from keywords in the title.</summary>
public sealed class Categorizer
{
    public const string Other = "Other";

    private readonly List<(string Name, Regex Keywords)> _categories = new();

    public Categorizer(IEnumerable<CategoryDefinition> categories)
    {
        foreach (var category in categories)
        {
            var words = category.Keywords.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => Regex.Escape(k.Trim())).ToList();
            if (words.Count == 0) continue;

            // Whole words only, but allow a plural: "toy" matches "Toys", "Steam" does not match "Steamer".
            _categories.Add((category.Name, new Regex($@"(?<!\w)(?:{string.Join('|', words)})(?:e?s)?(?!\w)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
        }
    }

    /// <summary>The first category in filters.json order with a matching keyword.</summary>
    public string Categorize(string title) =>
        _categories.FirstOrDefault(c => c.Keywords.IsMatch(title)).Name ?? Other;
}
