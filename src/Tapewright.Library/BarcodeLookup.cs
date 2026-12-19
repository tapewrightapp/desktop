using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tapewright.Library;

/// <summary>Asks UPCitemdb's free service what a barcode belongs to.</summary>
/// <remarks>
/// Only for when the user asks: the barcode is sent over the internet, and each connection gets 100
/// lookups a day. The answer only helps to find the film, and is not kept.
/// </remarks>
public sealed partial class BarcodeLookup(HttpClient http)
{
    private static readonly Uri Service = new("https://api.upcitemdb.com/prod/trial/lookup");

    /// <summary>Returns the film title for a barcode, or null if the service does not know it.</summary>
    /// <exception cref="HttpRequestException">The service could not be reached, or refused to answer.</exception>
    public async Task<string?> FindTitleAsync(string barcode, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        if (barcode.Length is < 8 or > 14 || !barcode.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("A barcode has 8 to 14 digits.", nameof(barcode));
        }

        using HttpResponseMessage answer = await http.GetAsync(new Uri(Service, $"?upc={barcode}"), cancel);
        if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            return null; // Also how it answers a number that is not a valid barcode.
        }

        answer.EnsureSuccessStatusCode();
        await using Stream body = await answer.Content.ReadAsStreamAsync(cancel);
        using JsonDocument json = await JsonDocument.ParseAsync(body, cancellationToken: cancel);
        return json.RootElement.TryGetProperty("items", out JsonElement items)
            && items.ValueKind == JsonValueKind.Array && items.GetArrayLength() > 0
            && items[0].TryGetProperty("title", out JsonElement title)
            && CleanTitle(title.GetString() ?? string.Empty) is { Length: > 0 } clean
            ? clean
            : null;
    }

    /// <summary>Removes what shops add to a title, such as "[VHS]" and "Clamshell".</summary>
    public static string CleanTitle(string title)
    {
        string clean = Brackets().Replace(title, " ");
        clean = clean.Split(',')[0];
        clean = Extras().Replace(clean, " ");
        return Spaces().Replace(clean, " ").Trim(' ', '-', ':', '.', '/');
    }

    [GeneratedRegex(@"\([^)]*\)?|\[[^\]]*\]?")]
    private static partial Regex Brackets();

    [GeneratedRegex(
        @"\b(a\s+)?walt\s+disney('?s|\s+s)?(\s+(masterpiece|classics?|home\s+video|pictures))?(\s+collection)?\b|\bblack\s+diamond(\s+classics?)?\b|\b(vhs|clamshell|videocassette|video\s+tape|cassette|ntsc|widescreen|sealed)(\s+(tape|movie|video))?\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Extras();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
