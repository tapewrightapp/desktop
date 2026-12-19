using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Tapewright.Library;

/// <summary>The French national library, which keeps a copy of tapes sold in France.</summary>
/// <remarks>Its records may be reused if it is named as the source (Licence Ouverte).</remarks>
public sealed partial class FrenchLibrary(HttpClient http) : IReleaseSource
{
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    public string Name => "French National Library (BnF)";

    public bool International => true;

    public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel) =>
        AskAsync($"bib.title all \"{title.Replace('"', ' ')}\" and bib.anywhere all \"VHS\"", title, cancel);

    public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) =>
        AskAsync($"bib.anywhere all \"{barcode}\" and bib.anywhere all \"VHS\"", null, cancel);

    private async Task<IReadOnlyList<Release>> AskAsync(string query, string? wanted, CancellationToken cancel)
    {
        var address = new Uri("https://catalogue.bnf.fr/api/SRU?version=1.2&operation=searchRetrieve&maximumRecords=20&recordSchema=dublincore&query="
            + Uri.EscapeDataString(query));
        XDocument xml = XDocument.Parse(await http.GetStringAsync(address, cancel));
        var tapes = new List<Release>();
        foreach (XElement record in xml.Descendants().Where(e => e.Name.LocalName == "dc"))
        {
            if (!record.Elements(Dc + "format").Any(f => f.Value.Contains("VHS", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string full = record.Element(Dc + "title")?.Value ?? string.Empty;
            string title = full.Split(" / ")[0].Trim();

            // It also finds "The Lion King" under "Le roi lion", so keep the title that was asked for.
            string shown = wanted is null || ReleaseSearch.Matches(title, wanted) ? title : $"{title} ({wanted})";
            string? barcode = record.Elements(Dc + "description").Select(d => Ean().Match(d.Value)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
            string? date = record.Elements(Dc + "date").Select(d => Digits().Match(d.Value)).FirstOrDefault(m => m.Success)?.Value;
            int? year = date is null ? null : int.Parse(date, CultureInfo.InvariantCulture);
            tapes.Add(new Release(shown, year, barcode, record.Element(Dc + "publisher")?.Value, "France", full, [Name]));
        }

        return tapes;
    }

    [GeneratedRegex(@"EAN (\d{8,14})")]
    private static partial Regex Ean();

    [GeneratedRegex(@"(19|20)\d\d")]
    private static partial Regex Digits();
}
