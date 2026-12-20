using System.Globalization;
using System.Text.Json.Serialization;
using Tapewright.Core.Conversion;

namespace Tapewright.Core;

/// <summary>Which of a tape's sound tracks the VCR seems to play.</summary>
/// <remarks>VHS has a linear track along its edge, nearly always mono, and often two Hi-Fi tracks within the picture.</remarks>
[JsonConverter(typeof(JsonStringEnumConverter<SoundTrack>))]
public enum SoundTrack
{
    /// <summary>Too little was heard to tell.</summary>
    Unknown,

    /// <summary>Both sides differ, as Hi-Fi tracks do.</summary>
    Stereo,

    /// <summary>Both sides are the same, without the hiss of a linear track: one Hi-Fi side on both, or a mono film.</summary>
    SameOnBoth,

    /// <summary>Both sides are the same, with the steady hiss of the linear track.</summary>
    Linear,
}

/// <summary>How loud parts of one second of sound are, in decibels.</summary>
/// <param name="Middle">What both sides share.</param>
/// <param name="Side">What differs between them.</param>
/// <param name="High">The middle from 12 to 15 kHz.</param>
/// <param name="Top">The middle above 17 kHz, where a linear track has only hiss.</param>
public readonly record struct TrackLevels(double Middle, double Side, double High, double Top)
{
    // Measured on one film and a Panasonic NV-SV100. Hi-Fi stereo: -27 to -8 dB. One sound on both sides: -54 to -49 dB.
    private const double Same = -40, Audible = -45, Hissless = -80;

    /// <summary>Gets whether both sides are the same, or null if it was too quiet to tell.</summary>
    public bool? IsSame => Middle < Audible ? null : Side - Middle < Same;

    /// <summary>Gets how much the top stands out: about +4 dB on a linear track, and -11 dB on Hi-Fi.</summary>
    /// <remarks>A linear track always hisses, at about -61 dB. Much less is not from a tape at all.</remarks>
    public double Hiss => Top < Hissless ? -100 : Top - High;
}

/// <summary>Tells which sound track is playing, while it plays.</summary>
public sealed class SoundTrackDetector
{
    private const int Seconds = 10, Enough = 8;

    private readonly Queue<(bool IsSame, double Hiss)> _last = new();

    /// <summary>Gets the track. It only changes once ten seconds of sound agree, because effects can be mono for a moment.</summary>
    public SoundTrack Track { get; private set; }

    /// <summary>Adds one second of sound.</summary>
    public void Add(TrackLevels levels)
    {
        if (levels.IsSame is not { } same)
        {
            return;
        }

        _last.Enqueue((same, levels.Hiss));
        if (_last.Count > Seconds)
        {
            _last.Dequeue();
        }

        int count = _last.Count(l => l.IsSame);
        if (count >= Enough)
        {
            Track = SoundTracks.Kind(_last.Where(l => l.IsSame).Select(l => l.Hiss));
        }
        else if (_last.Count - count >= Enough)
        {
            Track = SoundTrack.Stereo;
        }
    }
}

/// <summary>Tells which sound track a whole recording has, and where it changes.</summary>
internal static class SoundTracks
{
    // Hi-Fi that breaks up for a few seconds is heard, but not worth a place in the report.
    private const int Shortest = 10;

    /// <summary>Gets a filter that writes both sides, what they share, what differs and two bands of it, once a second.</summary>
    /// <param name="file">The file to write, as filters need it.</param>
    /// <remarks>It passes on both sides mixed together. The first two channels are for <see cref="SoundSides"/>.</remarks>
    public static string Filter(string file) =>
        "aformat=channel_layouts=stereo,pan=5.1|c0=c0|c1=c1|c2=0.5*c0+0.5*c1|c3=0.5*c0-0.5*c1|c4=0.5*c0+0.5*c1|c5=0.5*c0+0.5*c1,"
        + "highpass=f=12000:c=BL,highpass=f=12000:c=BL,lowpass=f=15000:c=BL,lowpass=f=15000:c=BL,highpass=f=17000:c=BR,highpass=f=17000:c=BR,"
        + "asetnsamples=48000:p=0,astats=metadata=1:reset=1:measure_perchannel=RMS_level:measure_overall=none,"
        + $"ametadata=print:file={file},pan=mono|c0=0.5*c0+0.5*c1";

    /// <summary>Reads what the filter wrote.</summary>
    public static IReadOnlyList<TrackLevels> Read(IEnumerable<string> lines)
    {
        const string Start = "lavfi.astats.";
        var levels = new List<TrackLevels>();
        double[] now = new double[7];
        foreach (string line in lines.Where(l => l.StartsWith(Start, StringComparison.Ordinal)))
        {
            int channel = line[Start.Length] - '0';
            if (channel is < 3 or > 6)
            {
                continue;
            }

            string text = line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..];
            now[channel] = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double read) ? Math.Max(-120, read) : -120;
            if (channel == 6)
            {
                levels.Add(new(now[3], now[4], now[5], now[6]));
            }
        }

        return levels;
    }

    /// <summary>Returns the track that plays most of the time, and where another one plays.</summary>
    /// <param name="levels">The levels, once a second.</param>
    /// <param name="start">Where the tape's picture starts, in seconds.</param>
    /// <param name="end">Where it ends.</param>
    public static (SoundTrack Track, IReadOnlyList<Moment> Moments) Find(IReadOnlyList<TrackLevels> levels, double start, double end)
    {
        var parts = new List<(bool IsSame, int From, List<int> Heard)>();
        for (int second = (int)Math.Ceiling(start); second < Math.Min(levels.Count, (int)end); second++)
        {
            if (levels[second].IsSame is { } same)
            {
                if (parts.Count == 0 || parts[^1].IsSame != same)
                {
                    parts.Add((same, second, []));
                }

                parts[^1].Heard.Add(second);
            }
        }

        // What is too short belongs to what is around it. The shortest go first, so that several in a row cannot hide a long one.
        while (parts.Count > 1 && parts.MinBy(p => p.Heard.Count) is var least && least.Heard.Count < Shortest)
        {
            int at = parts.IndexOf(least);
            if (at == 0)
            {
                parts[1] = parts[1] with { From = least.From };
            }
            else
            {
                parts[at - 1].Heard.AddRange(least.Heard);
                if (at + 1 < parts.Count)
                {
                    parts[at - 1].Heard.AddRange(parts[at + 1].Heard);
                    parts.RemoveAt(at + 1);
                }
            }

            parts.RemoveAt(at);
        }

        if (parts.Sum(p => p.Heard.Count) < Shortest)
        {
            return (SoundTrack.Unknown, []);
        }

        bool isSame = parts.Where(p => p.IsSame).Sum(p => p.Heard.Count) > parts.Where(p => !p.IsSame).Sum(p => p.Heard.Count);
        SoundTrack track = isSame ? Kind(parts.Where(p => p.IsSame).SelectMany(p => p.Heard).Where(s => levels[s].IsSame == true).Select(s => levels[s].Hiss)) : SoundTrack.Stereo;
        return (track,
            [.. parts.Where(p => p.IsSame != isSame).Select(p => new Moment(
                TimeSpan.FromSeconds(p.From),
                $"{(p.IsSame ? "The sound falls from stereo to mono" : "The sound is in stereo")} for {p.Heard[^1] + 1 - p.From} seconds"))]);
    }

    /// <summary>Tells a linear track from one Hi-Fi side, by the hiss of several seconds that are the same on both sides.</summary>
    public static SoundTrack Kind(IEnumerable<double> hiss)
    {
        double[] sorted = [.. hiss.Order()];
        return sorted.Length > 0 && sorted[sorted.Length / 2] > 0 ? SoundTrack.Linear : SoundTrack.SameOnBoth;
    }
}
