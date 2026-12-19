using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Tapewright.Library;

/// <summary>What a search found.</summary>
/// <param name="Releases">The editions, each listed once.</param>
/// <param name="Asked">The sources that were asked.</param>
/// <param name="Problems">What went wrong, in words for the user.</param>
public sealed record ReleaseResults(IReadOnlyList<Release> Releases, IReadOnlyList<string> Asked, IReadOnlyList<string> Problems);

/// <summary>Asks several sources about a tape, best first, and merges what they say.</summary>
/// <remarks>
/// It stops as soon as it has enough, which saves time and the sources' daily limits. Answers are
/// remembered only until the app closes.
/// </remarks>
public sealed class ReleaseSearch(IReadOnlyList<IReleaseSource> sources)
{
    /// <summary>This many editions with a barcode are enough to choose from.</summary>
    public const int Enough = 3;

    private readonly Dictionary<string, ReleaseResults> _remembered = [];

    /// <summary>Finds editions by title. International sources are asked only if wanted, and then always.</summary>
    public Task<ReleaseResults> FindTitleAsync(string title, bool international = false, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        string wanted = title.Trim();
        return FindAsync(
            $"{international}/{Simple(wanted)}",
            international,
            async source => [.. (await source.FindTitleAsync(wanted, cancel)).Where(r => Matches(r.Title, wanted))],
            found => !international && found.Count(r => r.Barcode is not null) >= Enough,
            cancel);
    }

    /// <summary>Finds the tape with this barcode. Every source may be asked, but the first answer is enough.</summary>
    public Task<ReleaseResults> FindBarcodeAsync(string barcode, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        if (barcode.Length is < 8 or > 14 || !barcode.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("A barcode has 8 to 14 digits.", nameof(barcode));
        }

        return FindAsync(barcode, true, source => source.FindBarcodeAsync(barcode, cancel), found => found.Count > 0, cancel);
    }

    /// <summary>Lists each edition once. The same barcode means the same edition.</summary>
    internal static IReadOnlyList<Release> Merge(IEnumerable<Release> releases)
    {
        var merged = new List<Release>();
        foreach (Release next in releases)
        {
            int same = next.Barcode is null ? -1 : merged.FindIndex(r => r.Barcode?.TrimStart('0') == next.Barcode.TrimStart('0'));
            if (same < 0)
            {
                merged.Add(next);
                continue;
            }

            Release first = merged[same]; // From the better source, so its facts win.
            merged[same] = first with
            {
                Year = first.Year ?? next.Year,
                Label = first.Label ?? next.Label,
                Country = first.Country ?? next.Country,
                Sources = [.. first.Sources.Union(next.Sources)],
            };
        }

        return [.. merged.OrderBy(r => r.Barcode is null)];
    }

    /// <summary>Checks that a found title has every word that was asked for.</summary>
    internal static bool Matches(string found, string wanted)
    {
        var words = Simple(found).Split(' ').ToHashSet();
        return Simple(wanted).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => w == "the" || words.Contains(w));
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

    private static string Explain(string source, Exception problem) => problem switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => $"{source} has reached its limit for now. Try again later.",
        HttpRequestException { StatusCode: HttpStatusCode.ServiceUnavailable } => $"{source} is busy.",
        JsonException or XmlException => $"{source} gave an answer Tapewright does not understand.",
        _ => $"{source} could not be reached.",
    };

    private async Task<ReleaseResults> FindAsync(
        string key,
        bool international,
        Func<IReleaseSource, Task<IReadOnlyList<Release>>> ask,
        Func<IReadOnlyList<Release>, bool> isEnough,
        CancellationToken cancel)
    {
        if (_remembered.TryGetValue(key, out ReleaseResults? before))
        {
            return before;
        }

        IReadOnlyList<Release> found = [];
        var asked = new List<string>();
        var problems = new List<string>();
        foreach (IReleaseSource source in sources.Where(s => international || !s.International))
        {
            asked.Add(source.Name);
            try
            {
                found = Merge(found.Concat(await ask(source)));
            }
            catch (Exception problem) when (!cancel.IsCancellationRequested
                && problem is HttpRequestException or OperationCanceledException or JsonException or XmlException)
            {
                problems.Add(Explain(source.Name, problem));
            }

            if (isEnough(found))
            {
                break;
            }
        }

        var results = new ReleaseResults(found, asked, problems);
        if (problems.Count == 0)
        {
            _remembered[key] = results;
        }

        return results;
    }
}
