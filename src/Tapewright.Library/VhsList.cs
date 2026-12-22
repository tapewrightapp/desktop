using System.Globalization;
using System.Text;

namespace Tapewright.Library;

/// <summary>
/// Tapewright's own list of US VHS editions, from the vhs-database repository, shipped with the app so that it works
/// offline. Only checked records are kept. Its data is public domain (CC0).
/// </summary>
public sealed class VhsList : IReleaseSource
{
    private const string Checked = "verified";

    private readonly Release[] _releases;

    private VhsList(Release[] releases) => _releases = releases;

    public string Name => "Tapewright's VHS list";

    public bool HasCleanTitles => true;

    public bool IsOffline => true;

    /// <summary>Gets how many editions the list knows.</summary>
    public int Count => _releases.Length;

    /// <summary>Reads the list, or gives an empty one if the file is missing.</summary>
    public static VhsList Load(string path) =>
        File.Exists(path) ? Read(File.ReadAllText(path, Encoding.UTF8)) : new VhsList([]);

    /// <summary>Reads the list from its CSV text.</summary>
    public static VhsList Read(string csv)
    {
        ArgumentNullException.ThrowIfNull(csv);
        List<string[]> rows = Rows(csv);
        if (rows.Count == 0)
        {
            return new VhsList([]);
        }

        string[] header = rows[0];
        int Column(string name) => Array.IndexOf(header, name) is >= 0 and var i ? i : throw new FormatException($"The VHS list has no {name} column.");
        int upc = Column("upc"), film = Column("wikidata_id"), title = Column("title"), year = Column("vhs_year"),
            edition = Column("edition"), studio = Column("studio"), number = Column("catalog_number"), status = Column("status");

        return new VhsList(
        [
            .. rows.Skip(1)
                .Where(r => r.Length == header.Length && r[status] == Checked && r[upc].Length > 0 && r[title].Length > 0)
                .Select(r => new Release(r[title], Blank(r[edition]), int.TryParse(r[year], CultureInfo.InvariantCulture, out int y) ? y : null, r[upc], Blank(r[studio]))
                {
                    FilmId = r[film].StartsWith('Q') && long.TryParse(r[film].AsSpan(1), CultureInfo.InvariantCulture, out long id) ? id : null,
                    CatalogNumber = Blank(r[number]),
                    IsChecked = true,
                }),
        ]);
    }

    public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<Release>>([.. _releases.Where(r => ReleaseSearch.Matches(r.Title, title))]);

    /// <summary>Finds every edition with this barcode, as several printings can share one.</summary>
    public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        string wanted = barcode.TrimStart('0');
        return Task.FromResult<IReadOnlyList<Release>>([.. _releases.Where(r => r.Barcode.TrimStart('0') == wanted)]);
    }

    /// <summary>Finds every edition of a film, matched by its Wikidata number rather than by title.</summary>
    public IReadOnlyList<Release> Of(long film) => [.. _releases.Where(r => r.FilmId == film)];

    private static string? Blank(string value) => value.Length == 0 ? null : value;

    // RFC 4180: commas and line breaks may sit inside quotes, and two quotes stand for one.
    private static List<string[]> Rows(string csv)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                row.Add(field.ToString().Trim());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString().Trim());
                field.Clear();
                if (row.Count > 1 || row[0].Length > 0)
                {
                    rows.Add([.. row]);
                }

                row.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        row.Add(field.ToString().Trim());
        if (row.Count > 1 || row[0].Length > 0)
        {
            rows.Add([.. row]);
        }

        return rows;
    }
}
