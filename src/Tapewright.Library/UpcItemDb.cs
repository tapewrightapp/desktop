using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tapewright.Library;

/// <summary>UPCitemdb's free service: products and barcodes from US shops.</summary>
/// <remarks>Each connection gets 100 requests a day, 40 of them searches, and 6 a minute.</remarks>
public sealed partial class UpcItemDb(HttpClient http) : IReleaseSource
{
    private const string Service = "https://api.upcitemdb.com/prod/trial/";

    public string Name => "UPCitemdb";

    public bool International => false;

    public async Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel)
    {
        string search = $"{Service}search?type=product&match_mode=1&s={Uri.EscapeDataString(title + " vhs")}";
        (List<Release> tapes, int next) = await AskAsync(search, true, cancel);
        if (tapes.Count < ReleaseSearch.Enough && next > 0)
        {
            // A page has only five products, and some are shirts and posters.
            tapes.AddRange((await AskAsync($"{search}&offset={next}", true, cancel)).Tapes);
        }

        return tapes;
    }

    public async Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) =>
        (await AskAsync($"{Service}lookup?upc={barcode}", false, cancel)).Tapes;

    /// <summary>Removes what shops add to a title, such as "[VHS]" and "Clamshell".</summary>
    public static string CleanTitle(string title)
    {
        string clean = Brackets().Replace(title, " ");
        clean = clean.Split(',')[0];
        clean = Extras().Replace(clean, " ");
        return Spaces().Replace(clean, " ").Trim(' ', '-', ':', '.', '/');
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text ? text : null;

    private async Task<(List<Release> Tapes, int Next)> AskAsync(string address, bool tapesOnly, CancellationToken cancel)
    {
        using HttpResponseMessage answer = await http.GetAsync(new Uri(address), cancel);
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
                string full = Text(item, "title") ?? string.Empty;
                string category = Text(item, "category") ?? "Media";
                bool isTape = category.StartsWith("Media", StringComparison.Ordinal)
                    && (full + category).Contains("vhs", StringComparison.OrdinalIgnoreCase);
                if (CleanTitle(full) is { Length: > 0 } clean && (isTape || !tapesOnly))
                {
                    int? year = Year().Match(full) is { Success: true } y ? int.Parse(y.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : null;
                    tapes.Add(new Release(clean, year, Text(item, "upc") ?? Text(item, "ean"), Text(item, "brand"), null, full, [Name]));
                }
            }
        }

        int next = json.RootElement.TryGetProperty("offset", out JsonElement offset) && offset.TryGetInt32(out int n) ? n : 0;
        return (tapes, next);
    }

    [GeneratedRegex(@"\([^)]*\)?|\[[^\]]*\]?")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"[\[(]((?:19|20)\d\d)[\])]")]
    private static partial Regex Year();

    [GeneratedRegex(
        @"\b(a\s+)?walt\s+disney('?s|\s+s)?(\s+(masterpiece|classics?|home\s+video|pictures))?(\s+collection)?\b|\bblack\s+diamond(\s+classics?)?\b|\b(the\s+)?(special|platinum|limited|collector'?s)\s+edition\b|\b(vhs|clamshell|videocassette|video\s+tape|cassette|ntsc|widescreen|sealed)(\s+(tape|movie|video))?\b|/new\b|/seal\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Extras();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
