using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tapewright.Library;

/// <summary>UPCitemdb's free service, which knows the barcodes of products sold in the US.</summary>
/// <remarks>
/// Its names come from shops and sellers, so they are never shown. Barcodes from studios that are not known
/// are kept too, but with little evidence. Each connection gets 100 requests a day, only 20 of them title
/// searches, and 6 a minute. It says how many are left, and is not asked again before it will answer.
/// </remarks>
public sealed partial class UpcItemDb(HttpClient http, TimeProvider? clock = null) : IReleaseSource
{
    private static readonly (string Words, string Name)[] Editions =
    [
        ("Masterpiece", "Masterpiece Collection"),
        ("Platinum", "Platinum Edition"),
        ("Black Diamond", "Black Diamond Classics"),
        ("Gold Classic", "Gold Classic Collection"),
        ("Special Edition", "Special Edition"),
        ("Limited Edition", "Limited Edition"),
        ("Collector", "Collector's Edition"),
        ("Director", "Director's Cut"),
        ("Widescreen", "Widescreen"),
    ];

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTimeOffset _searchesFrom, _lookupsFrom;

    private const string Service = "https://api.upcitemdb.com/prod/trial/";

    public string Name => "UPCitemdb";

    public async Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel)
    {
        string search = $"{Service}search?type=product&match_mode=1&s={Uri.EscapeDataString(title + " vhs")}";
        (List<Release> tapes, int next) = await AskAsync(search, true, cancel);
        if (tapes.Count == 0 && next > 0)
        {
            // A page has only a few products, and some are shirts and posters.
            tapes.AddRange((await AskAsync($"{search}&offset={next}", true, cancel)).Tapes);
        }

        return tapes;
    }

    public async Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) =>
        (await AskAsync($"{Service}lookup?upc={barcode}", false, cancel)).Tapes;

    /// <summary>Removes what shops add to a title, such as "[VHS]" and "Clamshell".</summary>
    public static string CleanTitle(string title)
    {
        string clean = CatalogueNumber().Replace(Brackets().Replace(title, " "), " ");
        clean = clean.Split(',')[0];
        clean = Extras().Replace(clean, " ");
        return Spaces().Replace(clean, " ").Trim(' ', '-', ':', '.', '/');
    }

    /// <summary>Returns the name of the edition, if a listing mentions a known one.</summary>
    internal static string? EditionName(string listing)
    {
        string[] names = [.. Editions.Where(e => listing.Contains(e.Words, StringComparison.OrdinalIgnoreCase)).Select(e => e.Name)];
        return Anniversary().Match(listing) is { Success: true } years
            ? string.Join(", ", names.Append($"{years.Groups[1].Value.ToLowerInvariant()} Anniversary Edition"))
            : names.Length > 0 ? string.Join(", ", names) : null;
    }

    private static Release? Read(JsonElement item, bool tapesOnly)
    {
        string listing = Text(item, "title") ?? string.Empty;
        string barcode = Text(item, "upc") ?? Text(item, "ean") ?? string.Empty;
        string title = CleanTitle(listing);
        string? studio = Studios.Issuer(barcode);
        if (title.Length == 0 || barcode.Length == 0)
        {
            return null;
        }

        // A listing with another catalogue number than the one inside its barcode is a seller's mistake.
        Match number = CatalogueNumber().Match(listing);
        bool mistaken = number.Success && !barcode.Contains(number.Groups[1].Value, StringComparison.Ordinal);
        bool isUsTape = listing.Contains("vhs", StringComparison.OrdinalIgnoreCase) && !NotUsTape().IsMatch(listing);
        if (tapesOnly && (mistaken || !isUsTape || !Studios.IsValid(barcode) || !Studios.IsAmerican(barcode) || Merchandise().IsMatch(listing)))
        {
            return null;
        }

        int? year = Year().Match(listing) is { Success: true } y ? int.Parse(y.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : null;
        return new Release(title, EditionName(listing), year, barcode, studio) { NumberAgrees = number.Success && !mistaken };
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text ? text : null;

    private async Task<(List<Release> Tapes, int Next)> AskAsync(string address, bool tapesOnly, CancellationToken cancel)
    {
        DateTimeOffset from = tapesOnly ? _searchesFrom : _lookupsFrom;
        if (from > _clock.GetUtcNow())
        {
            throw new LimitReachedException(from);
        }

        using HttpResponseMessage answer = await http.GetAsync(new Uri(address), cancel);
        if ((answer.StatusCode == HttpStatusCode.TooManyRequests || Number(answer, "X-RateLimit-Remaining") == 0)
            && Number(answer, "X-RateLimit-Reset") is { } reset)
        {
            from = DateTimeOffset.FromUnixTimeSeconds(reset);
            (_searchesFrom, _lookupsFrom) = tapesOnly ? (from, _lookupsFrom) : (_searchesFrom, from);
            if (answer.StatusCode == HttpStatusCode.TooManyRequests && from > _clock.GetUtcNow())
            {
                throw new LimitReachedException(from);
            }
        }

        if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            return ([], 0); // Also how it answers a number that is not a valid barcode.
        }

        answer.EnsureSuccessStatusCode();
        await using Stream body = await answer.Content.ReadAsStreamAsync(cancel);
        using JsonDocument json = await JsonDocument.ParseAsync(body, cancellationToken: cancel);
        var tapes = new List<Release>();
        if (json.RootElement.TryGetProperty("items", out JsonElement items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (Read(item, tapesOnly) is { } tape)
                {
                    tapes.Add(tape);
                }
            }
        }

        int next = json.RootElement.TryGetProperty("offset", out JsonElement offset) && offset.TryGetInt32(out int n) ? n : 0;
        return (tapes, next);
    }

    private static long? Number(HttpResponseMessage answer, string header) =>
        answer.Headers.TryGetValues(header, out IEnumerable<string>? values)
        && long.TryParse(values.First(), NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : null;

    [GeneratedRegex(@"\b(t-?shirt|shirt|tee|hoodie|poster|mug|sticker|magnet|print|canvas|toy|plush|figure|book|soundtrack|cd|notebook|keychain|pillow|blanket|case only|box only|empty)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Merchandise();

    [GeneratedRegex(@"\([^)]*\)?|\[[^\]]*\]?")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"\b(\d{2}th) Anniversary", RegexOptions.IgnoreCase)]
    private static partial Regex Anniversary();

    [GeneratedRegex(@"#\s?(\d{4,6})\b")]
    private static partial Regex CatalogueNumber();

    [GeneratedRegex(@"\b(pal|secam|uk|israeli?|hebrew|spanish|french|german|italian|japan(ese)?|korean?|laserdisc|dvd|blu-?ray|screener|promo(tional)?|trade copy|not for resale|rental)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotUsTape();

    [GeneratedRegex(@"\b(?:VHS|\[|\()\s*,?\s*((?:19[789]|200)\d)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Year();

    [GeneratedRegex(
        @"\b(a\s+)?walt\s+disney('?s|\s+s)?(\s+(masterpiece|classics?|home\s+video|pictures))?(\s+collection)?\b|\bblack\s+diamond(\s+classics?)?\b|\b(the\s+)?(special|platinum|limited|collector'?s)\s+edition\b|\b(vhs|clamshell|videocassette|video\s+tape|cassette|ntsc|widescreen|sealed)(\s+(tape|movie|video))?\b|/new\b|/seal\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Extras();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
