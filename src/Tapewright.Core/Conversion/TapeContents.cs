namespace Tapewright.Core.Conversion;

/// <summary>What is on a tape, worked out from its pictures alone.</summary>
/// <param name="Start">Where the first real picture is.</param>
/// <param name="End">Where the last one ends.</param>
/// <param name="Movie">Where the movie probably starts, if previews come before it.</param>
public sealed record TapeContents(TimeSpan Start, TimeSpan End, TimeSpan? Movie)
{
    private const int MostPlaces = 12;

    // Previews hardly ever last longer.
    private const double LongestPreviews = 45 * 60;

    /// <summary>Gets the places after a blank gap where the movie might start, in order.</summary>
    public IReadOnlyList<TimeSpan> Places { get; init; } = [];

    // The VCR's "play" symbol covers less than this, so it does not count as the start of the tape.
    private const double EnoughForStart = 0.05;

    // The last credits can be a single line of text.
    private const double EnoughForEnd = 0.005;

    // Noise as the tape runs out lasts about a second.
    private const double ShortestPicture = 1.5;

    // After this long without a picture, the tape has probably ended. The VCR may still show its own signs,
    // such as "rewind", so only a full picture that lasts counts from then on.
    private const double LongBlank = 15;
    private const double ShortestReturn = 10;

    private const double ShortestGap = 0.4;

    /// <summary>Finds the blank ends of a tape, and the gap before the movie if its length is known.</summary>
    /// <returns>Null if there is no picture at all.</returns>
    public static TapeContents? Find(Fingerprints tape, int? movieMinutes = null)
    {
        ArgumentNullException.ThrowIfNull(tape);

        double[] detail = new double[tape.Count];
        for (int i = 0; i < detail.Length; i++)
        {
            detail[i] = tape.Detail(i);
        }

        List<(double From, double To)> bold = Runs(tape.Times, i => detail[i] >= EnoughForStart);
        List<(double From, double To)> any = Runs(tape.Times, i => detail[i] >= EnoughForEnd);
        if (bold.Count == 0)
        {
            return null;
        }

        double start = Math.Max(tape.Times[0], bold[0].From - 0.5);
        double last = bold[0].To;
        foreach ((double from, double to) in any.Where(r => r.To > last))
        {
            if (from - last < LongBlank || bold.Any(r => r.From >= from && r.To <= to && r.To - r.From >= ShortestReturn))
            {
                last = to;
            }
        }

        double end = Math.Min(tape.Times[^1], last + 1);
        List<(double Length, double At)> gaps = Gaps(tape.Times, detail, start, end);
        return new TapeContents(
            TimeSpan.FromSeconds(start),
            TimeSpan.FromSeconds(end),
            movieMinutes is { } minutes ? MovieStart(gaps, start, end, minutes * 60) : null)
        {
            Places = [.. gaps.Where(g => g.At < start + LongestPreviews).OrderByDescending(g => g.Length).Take(MostPlaces)
                .Select(g => TimeSpan.FromSeconds(g.At - Lead(g.Length))).Order()],
        };
    }

    // Joins moments that are less than a quarter of a second apart, then drops those too short to matter.
    private static List<(double From, double To)> Runs(double[] times, Func<int, bool> wanted)
    {
        var runs = new List<(double From, double To)>();
        for (int i = 0; i < times.Length; i++)
        {
            if (!wanted(i))
            {
                continue;
            }

            if (runs.Count > 0 && times[i] - runs[^1].To < 0.25)
            {
                runs[^1] = (runs[^1].From, times[i]);
            }
            else
            {
                runs.Add((times[i], times[i]));
            }
        }

        return [.. runs.Where(r => r.To - r.From >= ShortestPicture)];
    }

    // Starts just before the picture does.
    private static double Lead(double gap) => Math.Min(0.5, gap / 2);

    // Finds how long each blank gap is, and when the picture comes back.
    private static List<(double Length, double At)> Gaps(double[] times, double[] detail, double start, double end)
    {
        var gaps = new List<(double Length, double At)>();
        double from = double.NaN;
        for (int i = 0; i < times.Length && times[i] < end; i++)
        {
            if (detail[i] < EnoughForEnd)
            {
                from = double.IsNaN(from) ? times[i] : from;
                continue;
            }

            if (times[i] - from >= ShortestGap && times[i] > start + 5)
            {
                gaps.Add((times[i] - from, times[i]));
            }

            from = double.NaN;
        }

        return gaps;
    }

    // Counts back from the end by the film's length, then looks for the blank gap that fits best. Logos
    // make a movie start a little earlier than that, but hardly ever later. Between gaps that fit about as
    // well, the first one wins: a few extra seconds are better than a movie without its opening.
    private static TimeSpan? MovieStart(List<(double Length, double At)> blanks, double start, double end, double length)
    {
        double expected = end - length;
        if (expected - start < 20)
        {
            return null; // The movie is the whole tape.
        }

        var gaps = new List<(double Score, double At)>();
        foreach ((double gap, double at) in blanks)
        {
            double late = at - expected;
            if (late is > -180 and < 30)
            {
                gaps.Add((Math.Min(gap, 5) - (late > 0 ? late / 5 : -late / 20), at - Lead(gap)));
            }
        }

        return gaps.Count == 0 ? null : TimeSpan.FromSeconds(gaps.First(g => g.Score > gaps.Max(b => b.Score) - 1).At);
    }
}
