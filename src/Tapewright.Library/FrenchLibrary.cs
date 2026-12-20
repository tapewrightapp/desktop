using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Tapewright.Library;

/// <summary>The French national library (BnF), which keeps a copy of every tape sold in France.</summary>
/// <remarks>
/// Its records may be reused under France's Open Licence if the source and the date are named, which
/// <see cref="Release.Source"/> does. Asked only when the user wants tapes from abroad.
/// </remarks>
public sealed partial class FrenchLibrary(HttpClient http, TimeProvider? clock = null) : IReleaseSource
{
    private const string Service = "https://catalogue.bnf.fr/api/SRU?version=1.2&operation=searchRetrieve&recordSchema=unimarcXchange&maximumRecords=50&query=";

    private static readonly XNamespace Marc = "info:lc/xmlns/marcxchange-v2";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public string Name => "The French national library";

    public bool IsAbroad => true;

    public bool HasCleanTitles => true;

    public bool MayBeKept => true; // Open Licence, with the source and date in every record.

    public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(title);
        return AskAsync($"bib.title all \"{title.Replace('"', ' ').Replace('\\', ' ')}\" and bib.doctype any \"h\"", cancel);
    }

    public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) =>
        AskAsync($"bib.ean all \"{barcode}\"", cancel);

    private static string[] Values(XElement record, string field, string codes) =>
    [
        .. record.Elements(Marc + "datafield").Where(d => (string?)d.Attribute("tag") == field)
            .Elements(Marc + "subfield").Where(s => (string?)s.Attribute("code") is { } code && codes.Contains(code, StringComparison.Ordinal))
            .Select(s => s.Value.Trim()),
    ];

    private async Task<IReadOnlyList<Release>> AskAsync(string query, CancellationToken cancel)
    {
        await using Stream body = await http.GetStreamAsync(new Uri(Service + Uri.EscapeDataString(query)), cancel);
        XDocument answer = await XDocument.LoadAsync(body, LoadOptions.None, cancel);
        return [.. answer.Descendants(Marc + "record").Select(Read).OfType<Release>()];
    }

    private Release? Read(XElement record)
    {
        string described = string.Join(" ", Values(record, "215", "acd"));
        string? title = Values(record, "500", "a").Concat(Values(record, "200", "a")).FirstOrDefault(); // The original title comes first.
        if (title is null || !described.Contains("VHS", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string system = described.Contains("SECAM", StringComparison.OrdinalIgnoreCase) ? " (SECAM)"
            : described.Contains("PAL", StringComparison.Ordinal) ? " (PAL)" : string.Empty;
        string? studio = Values(record, "210", "c").Concat(Values(record, "214", "c")).FirstOrDefault();
        Match year = Year().Match(string.Join(" ", Values(record, "210", "d").Concat(Values(record, "214", "d"))));
        return new Release(
            title,
            Values(record, "200", "e").FirstOrDefault(),
            year.Success ? int.Parse(year.ValueSpan, CultureInfo.InvariantCulture) : null,
            Values(record, "073", "a").FirstOrDefault() ?? string.Empty,
            studio is null ? null : Role().Replace(studio, string.Empty).Trim(' ', '[', ']'))
        {
            Country = "France" + system,
            Source = $"Bibliothèque nationale de France, {_clock.GetLocalNow():d}",
        };
    }

    [GeneratedRegex(@"\b(19|20)\d\d\b")]
    private static partial Regex Year();

    [GeneratedRegex(@"\[(éd|distrib)[^\]]*\]+")]
    private static partial Regex Role();
}
