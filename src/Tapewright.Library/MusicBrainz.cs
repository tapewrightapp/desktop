using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Tapewright.Library;

/// <summary>MusicBrainz: public-domain facts about concerts and music videos on VHS.</summary>
/// <param name="http">Used to ask it. Must name the app, as MusicBrainz requires.</param>
/// <param name="pause">How long to wait between requests. At most one a second is allowed.</param>
public sealed class MusicBrainz(HttpClient http, TimeSpan? pause = null) : IReleaseSource
{
    private const int Tries = 3;

    public string Name => "MusicBrainz";

    public bool HasCleanTitles => true;

    public bool MayBeKept => true; // Public domain.

    public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel) =>
        AskAsync($"release:\"{title.Replace("\\", string.Empty, StringComparison.Ordinal).Replace("\"", string.Empty, StringComparison.Ordinal)}\"", cancel);

    public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) =>
        AskAsync($"barcode:{barcode}", cancel);

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text ? text : null;

    private async Task<IReadOnlyList<Release>> AskAsync(string query, CancellationToken cancel)
    {
        var address = new Uri("https://musicbrainz.org/ws/2/release?fmt=json&limit=10&query=" + Uri.EscapeDataString(query + " AND format:VHS"));
        for (int attempt = 1; ; attempt++)
        {
            using HttpResponseMessage answer = await http.GetAsync(address, cancel);
            if (answer.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < Tries)
            {
                await Task.Delay(pause ?? TimeSpan.FromSeconds(1.5), cancel); // Often busy for a moment.
                continue;
            }

            answer.EnsureSuccessStatusCode();
            await using Stream body = await answer.Content.ReadAsStreamAsync(cancel);
            using JsonDocument json = await JsonDocument.ParseAsync(body, cancellationToken: cancel);
            return json.RootElement.TryGetProperty("releases", out JsonElement list) ? [.. list.EnumerateArray().Select(Read).OfType<Release>()] : [];
        }
    }

    private static Release? Read(JsonElement item)
    {
        string title = Text(item, "title") ?? string.Empty;
        string? label = item.TryGetProperty("label-info", out JsonElement labels)
            ? labels.EnumerateArray().Select(l => l.TryGetProperty("label", out JsonElement who) && who.ValueKind == JsonValueKind.Object ? Text(who, "name") : null).FirstOrDefault(l => l is not null)
            : null;
        int? year = Text(item, "date") is { Length: >= 4 } date && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int y) ? y : null;
        string? country = Text(item, "country");
        return title.Length == 0 ? null : new Release(title, null, year, Text(item, "barcode") ?? string.Empty, label)
        {
            Country = country is null or "US" or "XW" ? null : country,
        };
    }
}
