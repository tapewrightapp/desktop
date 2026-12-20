using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Tapewright.Library;

/// <summary>What a search found.</summary>
/// <param name="Releases">The editions, each listed once.</param>
/// <param name="Problems">What went wrong, in words for the user.</param>
public sealed record ReleaseResults(IReadOnlyList<Release> Releases, IReadOnlyList<string> Problems);

/// <summary>
/// Finds the VHS editions of a film by asking every source, and finds the film for a barcode by asking them
/// in turn until one knows it.
/// </summary>
/// <remarks>Answers are remembered only until the app closes.</remarks>
public sealed class ReleaseSearch(IReadOnlyList<IReleaseSource> sources, FilmCatalogue? films = null)
{
    private const int MostRivals = 30;

    private readonly Dictionary<(string Key, bool Abroad), ReleaseResults> _remembered = [];

    /// <summary>Finds the editions of a film.</summary>
    /// <param name="title">The film.</param>
    /// <param name="abroad">Whether to look for tapes sold outside the US as well.</param>
    /// <param name="cancel">Stops looking.</param>
    public Task<ReleaseResults> FindTitleAsync(string title, bool abroad = false, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        // "The Lost World: Jurassic Park" has every word of "Jurassic Park", but is another film.
        string[] rivals = [.. (films?.Search(title, MostRivals) ?? []).Select(f => f.Title).Where(t => Matches(t, title) && !Matches(title, t))];
        return FindAsync(
            Simple(title),
            abroad,
            async source => [.. (await source.FindTitleAsync(title.Trim(), cancel))
                .Where(r => Matches(r.Title, title) && !IsSequel(r.Title, title) && !rivals.Any(rival => Matches(r.Title, rival)))],
            stopAtFirst: false,
            cancel);
    }

    /// <summary>Finds the tape with this barcode.</summary>
    public Task<ReleaseResults> FindBarcodeAsync(string barcode, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        if (barcode.Length is < 8 or > 14 || !barcode.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("A barcode has 8 to 14 digits.", nameof(barcode));
        }

        return FindAsync(barcode, !Studios.IsAmerican(barcode), source => source.FindBarcodeAsync(barcode, cancel), stopAtFirst: true, cancel);
    }

    /// <summary>Checks that a found title has every word that was asked for.</summary>
    internal static bool Matches(string found, string wanted)
    {
        var words = Simple(found).Split(' ').ToHashSet();
        return Simple(wanted).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => w == "the" || words.Contains(w));
    }

    /// <summary>Checks for a number right after the title, as in "Ghostbusters 2", or a volume of a series.</summary>
    internal static bool IsSequel(string found, string wanted)
    {
        string[] words = Simple(found).Split(' ');
        string[] asked = Simple(wanted).Split(' ');
        int next = Array.LastIndexOf(words, asked[^1]) + 1;
        return (next > 0 && next < words.Length && words[next] is "2" or "3" or "4" or "5" or "6" or "7" or "8" or "9" or "ii" or "iii" or "iv" or "v" or "vi")
            || (words.Any(w => w is "vol" or "volume") && !asked.Any(w => w is "vol" or "volume"));
    }

    private static string Simple(string text)
    {
        var simple = new StringBuilder();
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                simple.Append(char.ToLowerInvariant(c));
            }
            else if (c is not ('\'' or '’') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                simple.Append(' ');
            }
        }

        return string.Join(' ', simple.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Lists each barcode once, with everything known about it, and the best supported first.</summary>
    internal static IReadOnlyList<Release> Merge(IEnumerable<Release> found) =>
    [
        .. found.GroupBy(r => r.Barcode.Length > 0 ? r.Barcode.TrimStart('0') : $"{r.Edition}|{r.Year}|{r.Studio}")
            .Select(same => same.OrderByDescending(r => r.Evidence).First() with
            {
                Edition = same.Select(r => r.Edition).FirstOrDefault(e => e is not null),
                Year = same.Select(r => r.Year).FirstOrDefault(y => y is not null),
                Studio = same.Select(r => r.Studio).FirstOrDefault(s => s is not null),
                Mentions = same.Sum(r => r.Mentions),
            })
            .OrderBy(r => r.Country is not null).ThenByDescending(r => r.Evidence).ThenBy(r => r.Year),
    ];

    private static string Explain(string source, Exception problem) => problem switch
    {
        LimitReachedException limit => $"{source} has reached its limit for now. It can be asked again at {limit.Until.ToLocalTime():t}.",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => $"{source} has reached its limit, which can last until tomorrow.",
        HttpRequestException { StatusCode: HttpStatusCode.ServiceUnavailable } => $"{source} is busy.",
        JsonException or System.Xml.XmlException => $"{source} gave an answer Tapewright does not understand.",
        _ => $"{source} could not be reached.",
    };

    private async Task<ReleaseResults> FindAsync(
        string key, bool abroad, Func<IReleaseSource, Task<IReadOnlyList<Release>>> ask, bool stopAtFirst, CancellationToken cancel)
    {
        if (_remembered.TryGetValue((key, abroad), out ReleaseResults? before))
        {
            return before;
        }

        var found = new List<Release>();
        var problems = new List<string>();
        foreach (IReleaseSource source in sources.Where(s => abroad || !s.IsAbroad))
        {
            try
            {
                found.AddRange(await ask(source));
            }
            catch (Exception problem) when (!cancel.IsCancellationRequested
                && problem is HttpRequestException or OperationCanceledException or JsonException or LimitReachedException or System.Xml.XmlException)
            {
                problems.Add(Explain(source.Name, problem));
            }

            if (stopAtFirst && found.Count > 0)
            {
                break;
            }
        }

        var results = new ReleaseResults(Merge(found), problems);
        if (problems.Count == 0)
        {
            _remembered[(key, abroad)] = results;
        }

        return results;
    }
}
