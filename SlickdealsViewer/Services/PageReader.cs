using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SlickdealsViewer.Models;

namespace SlickdealsViewer.Services;

/// <summary>Reads the deal cards out of the Slickdeals page that is open in the WebView.</summary>
public static class PageReader
{
    // Runs in the page. It only reads what is already there: no requests, clicks or scrolling.
    // If Slickdeals changes its markup, these selectors are what to update.
    public const string Script = """
        (() => [...document.querySelectorAll('.dealCardGridV2')].map(card => {
            const find = s => card.querySelector(s);
            const text = s => (find(s)?.textContent || '').replace(/\s+/g, ' ').trim();
            const holder = card.closest('[data-threadid]') || find('[data-threadid]');
            const title = find('.dealCardGridV2__title');
            const link = title?.closest('a') || title?.querySelector('a');
            return {
                id: holder?.getAttribute('data-threadid') || '',
                title: text('.dealCardGridV2__title'),
                link: link?.href || '',
                image: find('img.dealCardImage__image')?.src || '',
                posted: text('.dealCardUserInfo__timestamp'),
                price: text('.dealCardGridV2__finalPrice'),
                originalPrice: text('.dealCardGridV2__listPrice'),
                extraInfo: text('.dealCardGridV2__extraInfo'),
                store: text('.dealCardGridV2__store'),
                score: text('.dealCardVoting__dealScoreText'),
                comments: text('.dealCardComments__count'),
                badges: text('.dealCardGridV2__badges'),
                hot: !!find('.dealCardGridV2__fireIcon')
            };
        }))()
        """;

    // The Popular Deals page is a table of rows, not cards. It gives no original price or extra
    // text. Its pictures are 100px thumbnails loaded late; the same address serves a 300px one.
    public const string PopularScript = """
        (() => [...document.querySelectorAll('.dealRow')].map(row => {
            const find = s => row.querySelector(s);
            const text = s => (find(s)?.textContent || '').replace(/\s+/g, ' ').trim();
            const image = find('img.dealImg')?.getAttribute('data-original') || '';
            return {
                id: row.getAttribute('data-threadid') || '',
                title: text('.dealTitle'),
                link: find('.dealTitle a')?.href || '',
                image: image.replace('/100x100/', '/300x300/'),
                posted: (text('.dealLinks').match(/Posted (Today|Yesterday|\d\d-\d\d-\d{4})/) || [])[1] || '',
                price: text('.priceCol'),
                store: text('.dealLinks .blueprint'),
                score: text('.ratingCol .num').replace('+', ''),
                comments: (text('.activityCol').match(/([\d,]+) Comments?/) || [])[1] || ''
            };
        }))()
        """;

    private sealed record Card(
        string? Id, string? Title, string? Link, string? Image, string? Posted, string? Price,
        string? OriginalPrice, string? ExtraInfo, string? Store, string? Score, string? Comments,
        string? Badges, bool Hot);

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static bool IsSlickdeals(Uri? uri) =>
        uri is { Scheme: "https" } &&
        (uri.Host == "slickdeals.net" || uri.Host.EndsWith(".slickdeals.net", StringComparison.Ordinal));

    /// <summary>Turns the script's JSON result into deals, one per thread.</summary>
    public static IReadOnlyList<Deal> Parse(string json)
    {
        var cards = JsonSerializer.Deserialize<List<Card>>(json, Options) ?? new();

        return cards.Select(ToDeal).OfType<Deal>()
            .GroupBy(d => d.ThreadId)
            .Select(g => g.First())
            .ToList();
    }

    private static Deal? ToDeal(Card card)
    {
        if (string.IsNullOrEmpty(card.Title) ||
            !Uri.TryCreate(card.Link, UriKind.Absolute, out var link) || !IsSlickdeals(link))
        {
            return null;
        }

        var id = card.Id;
        if (string.IsNullOrEmpty(id))
        {
            var match = Regex.Match(link.AbsolutePath, @"/f/(\d+)");
            id = match.Success ? match.Groups[1].Value : link.AbsoluteUri;
        }

        var image = Uri.TryCreate(card.Image, UriKind.Absolute, out var src) && src.Scheme == "https" ? card.Image : null;

        return new Deal
        {
            ThreadId = id,
            Title = card.Title,
            Link = link,
            ImageUrl = image,
            Posted = ParsePosted(card.Posted, DateTime.Now),
            PostedText = PostedText(card.Posted),
            Price = card.Price ?? "",
            OriginalPrice = card.OriginalPrice ?? "",
            ExtraInfo = card.ExtraInfo ?? "",
            Store = card.Store ?? "",
            Score = card.Score ?? "",
            Comments = card.Comments ?? "",
            IsHot = card.Hot,
            IsPromoted = card.Badges?.Contains("Promoted", StringComparison.OrdinalIgnoreCase) == true,
            PercentOff = PercentOff(card.Price, card.OriginalPrice),
        };
    }

    // The popular list writes dates as "12-09-2026"; show them like the cards do.
    private static string PostedText(string? text) =>
        DateTime.TryParseExact(text, "MM-dd-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US")) : text ?? "";

    // "Today 6:51 AM", "Yesterday 7:55 AM" or "Dec 6, 2026 6:27 AM". The popular list gives no
    // time: "Today", "Yesterday" or "12-09-2026".
    private static DateTime? ParsePosted(string? text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        if (DateTime.TryParseExact(text, "MM-dd-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var numeric))
            return numeric;

        var match = Regex.Match(text, @"^(Today|Yesterday)(?:\s+(.+))?$", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            var time = default(DateTime);
            if (match.Groups[2].Success &&
                !DateTime.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out time))
                return null;
            var day = match.Groups[1].Value.Equals("Today", StringComparison.OrdinalIgnoreCase) ? now.Date : now.Date.AddDays(-1);
            return day + time.TimeOfDay;
        }

        return DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-US"), DateTimeStyles.None, out var date) ? date : null;
    }

    // Only when both are plain amounts, so "from $191" or "$15 Off" never gets a percentage.
    private static int? PercentOff(string? price, string? original)
    {
        if (Amount(price) is not { } now || Amount(original) is not { } was || now <= 0 || was <= now) return null;
        return (int)Math.Round((1 - now / was) * 100);
    }

    private static decimal? Amount(string? text)
    {
        var match = Regex.Match(text ?? "", @"^\$([\d,]+(?:\.\d+)?)$");
        return match.Success && decimal.TryParse(match.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value : null;
    }
}
