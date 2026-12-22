using System.Diagnostics;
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
/// <remarks>Answers are kept in the store only if the source's licence allows it, and otherwise until the app closes.</remarks>
public sealed class ReleaseSearch(IReadOnlyList<IReleaseSource> sources, FilmCatalogue? films = null, IAnswerStore? store = null)
{
    private const int MostRivals = 30;

    private readonly Dictionary<(string Key, bool Abroad, bool Online), ReleaseResults> _remembered = [];

    /// <summary>Checks whether any source covers these tapes, so that nothing is promised when none does.</summary>
    /// <param name="abroad">Whether tapes sold outside the US count.</param>
    /// <param name="online">Whether services on the internet may be asked.</param>
    public bool CanSearch(bool abroad, bool online = true) => sources.Any(s => Asks(s, abroad, online));

    /// <summary>Finds the editions of a film.</summary>
    /// <param name="title">The film.</param>
    /// <param name="abroad">Whether to look for tapes sold outside the US as well.</param>
    /// <param name="year">The year the film came out, if known. No tape of it can be older.</param>
    /// <param name="film">The film's Wikidata number, if known. Editions that know theirs are matched by it, not by title.</param>
    /// <param name="online">Whether services on the internet may be asked.</param>
    /// <param name="cancel">Stops looking.</param>
    public Task<ReleaseResults> FindTitleAsync(string title, bool abroad = false, int? year = null, long? film = null, bool online = true, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        // "The Lost World: Jurassic Park" has every word of "Jurassic Park", but is another film.
        string[] rivals = [.. (films?.Search(title, MostRivals) ?? []).Select(f => f.Title).Where(t => Matches(t, title) && !Matches(title, t))];
        return FindAsync(
            $"{Simple(title)}|{year}|{film}",
            abroad,
            online,
            source => source.FindTitleAsync(title.Trim(), cancel),
            (source, found) => [.. found
                .Where(r => film is not null && r.FilmId is not null
                    ? r.FilmId == film
                    : Matches(r.Title, title) && !IsSequel(r.Title, title) && !rivals.Any(rival => Matches(r.Title, rival)))
                .Select(r => r with { TitleAgrees = IsSame(r.Title, title), TitleDiffers = source.HasCleanTitles && !IsSame(r.Title, title), IsTooEarly = r.Year < year })],
            stopAtFirst: false,
            cancel);
    }

    /// <summary>Finds the tape with this barcode.</summary>
    public Task<ReleaseResults> FindBarcodeAsync(string barcode, bool online = true, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        if (barcode.Length is < 8 or > 14 || !barcode.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("A barcode has 8 to 14 digits.", nameof(barcode));
        }

        return FindAsync(barcode, !Studios.IsAmerican(barcode), online, source => source.FindBarcodeAsync(barcode, cancel), (_, found) => found, stopAtFirst: true, cancel);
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

    // Catalogues sometimes call the first film of a series "Toy Story 1".
    private static bool IsSame(string found, string wanted) => WithoutThe(found) is var title && (title == WithoutThe(wanted) || title == WithoutThe(wanted) + " 1");

    private static string WithoutThe(string title) => Simple(title) is var simple && simple.StartsWith("the ", StringComparison.Ordinal) ? simple[4..] : Simple(title);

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
        .. found.GroupBy(Key)
            .Select(same => same.OrderByDescending(r => r.Evidence).First() with
            {
                Edition = same.Select(r => r.Edition).FirstOrDefault(e => e is not null),
                Year = same.Select(r => r.Year).FirstOrDefault(y => y is not null),
                Studio = same.Select(r => r.Studio).FirstOrDefault(s => s is not null),
                Mentions = same.Sum(r => r.Mentions),
                NumberAgrees = same.Any(r => r.NumberAgrees),
                TitleAgrees = same.Any(r => r.TitleAgrees),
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

    private static bool Asks(IReleaseSource source, bool abroad, bool online) => (abroad || !source.IsAbroad) && (online || source.IsOffline);

    // Several printings can share a barcode. Checked ones are told apart by their edition.
    private static string Key(Release release) =>
        release.Barcode.Length == 0 ? $"{release.Edition}|{release.Year}|{release.Studio}"
        : release.IsChecked ? $"{release.Barcode.TrimStart('0')}|{release.Edition}"
        : release.Barcode.TrimStart('0');

    private async Task<ReleaseResults> FindAsync(
        string key,
        bool abroad,
        bool online,
        Func<IReleaseSource, Task<IReadOnlyList<Release>>> ask,
        Func<IReleaseSource, IReadOnlyList<Release>, IReadOnlyList<Release>> choose,
        bool stopAtFirst,
        CancellationToken cancel)
    {
        if (_remembered.TryGetValue((key, abroad, online), out ReleaseResults? before))
        {
            return before;
        }

        IReleaseSource[] asked = [.. sources.Where(s => Asks(s, abroad, online))];
        var answers = new List<Answer>();
        if (stopAtFirst)
        {
            foreach (IReleaseSource source in asked)
            {
                answers.Add(await AskAsync(source));
                if (answers[^1].Releases.Count > 0)
                {
                    break;
                }
            }
        }
        else
        {
            answers.AddRange(await Task.WhenAll(asked.Select(AskAsync))); // All at once, so the slowest sets the time.
        }

        foreach (Answer answer in answers.Where(a => !a.WasKept))
        {
            var others = answers.Where(a => a != answer).SelectMany(a => a.Releases).Select(Key).ToHashSet();
            string[] own = [.. answer.Releases.Select(Key).Distinct()];
            store?.NoteUse(answer.Source.Name, (int)answer.Time.TotalMilliseconds, own.Length, own.Count(k => !others.Contains(k)), answer.Problem is not null);
            if (answer.Problem is null && answer.Source.MayBeKept)
            {
                store?.KeepAnswer(answer.Source.Name, key, answer.Releases);
            }
        }

        var results = new ReleaseResults(Merge(answers.SelectMany(a => a.Releases)), [.. answers.Select(a => a.Problem).OfType<string>()]);
        if (results.Problems.Count == 0)
        {
            _remembered[(key, abroad, online)] = results;
        }

        return results;

        async Task<Answer> AskAsync(IReleaseSource source)
        {
            if (source.MayBeKept && store?.Answer(source.Name, key) is { } kept)
            {
                return new Answer(source, kept, null, TimeSpan.Zero, true);
            }

            long start = Stopwatch.GetTimestamp();
            try
            {
                IReadOnlyList<Release> found = choose(source, await ask(source));
                return new Answer(source, found, null, Stopwatch.GetElapsedTime(start), false);
            }
            catch (Exception problem) when (!cancel.IsCancellationRequested
                && problem is HttpRequestException or OperationCanceledException or JsonException or LimitReachedException or System.Xml.XmlException)
            {
                return new Answer(source, [], Explain(source.Name, problem), Stopwatch.GetElapsedTime(start), false);
            }
        }
    }

    private sealed record Answer(IReleaseSource Source, IReadOnlyList<Release> Releases, string? Problem, TimeSpan Time, bool WasKept);
}
