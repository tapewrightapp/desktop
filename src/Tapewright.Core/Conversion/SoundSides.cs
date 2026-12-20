using System.Globalization;

namespace Tapewright.Core.Conversion;

/// <summary>Finds where one side of the sound is missing, as with a loose cable or a worn tape.</summary>
internal static class SoundSides
{
    // Real stereo tapes differ by up to 9 dB for a second. A cable that falls out makes far more.
    private const double Missing = 25, Uneven = 10, Audible = -50;

    private const int Shortest = 10;

    /// <summary>Gets a filter that writes how loud each side is, once a second.</summary>
    /// <param name="file">The file to write, as filters need it.</param>
    /// <remarks>If the output is mono, ffmpeg would mix both sides together before this unless it asks for stereo.</remarks>
    public static string Filter(string file) =>
        $"aformat=channel_layouts=stereo,asetnsamples=48000:p=0,astats=metadata=1:reset=1:measure_perchannel=RMS_level:measure_overall=none,ametadata=print:file={file}";

    /// <summary>Reads what the filter wrote, in decibels. Silence is -100.</summary>
    public static IReadOnlyList<(double Left, double Right)> Read(IEnumerable<string> lines)
    {
        const string Start = "lavfi.astats.";
        var levels = new List<(double Left, double Right)>();
        double left = double.NaN;
        foreach (string line in lines.Where(l => l.StartsWith(Start, StringComparison.Ordinal)))
        {
            string text = line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..];
            double level = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double read) ? Math.Max(-100, read) : -100;
            if (line[Start.Length] == '1')
            {
                left = level;
            }
            else if (line[Start.Length] == '2' && !double.IsNaN(left))
            {
                levels.Add((left, level));
            }
        }

        return levels;
    }

    /// <summary>Lists where one side is missing for a while, or much quieter through the whole tape.</summary>
    /// <param name="levels">How loud each side is, once a second.</param>
    /// <param name="start">Where the tape's picture starts, in seconds.</param>
    /// <param name="end">Where it ends.</param>
    public static IReadOnlyList<Moment> Find(IReadOnlyList<(double Left, double Right)> levels, double start, double end)
    {
        var found = new List<Moment>();
        int first = (int)Math.Ceiling(start), last = Math.Min(levels.Count, (int)end), from = first;
        int side = 0;
        for (int second = first; second <= last; second++)
        {
            int now = second < last ? Side(levels[second]) : 0;
            if (second < last && now == 0 && Math.Max(levels[second].Left, levels[second].Right) < Audible)
            {
                continue; // Nothing can be heard, so this second cannot tell.
            }

            if (now == side)
            {
                continue;
            }

            if (side != 0 && second - from >= Shortest)
            {
                found.Add(new(TimeSpan.FromSeconds(from), $"No sound on the {Name(side)} for {second - from} seconds"));
            }

            (side, from) = (now, second);
        }

        double[] differences = [.. levels.Skip(first).Take(Math.Max(0, last - first)).Where(l => Math.Max(l.Left, l.Right) >= Audible).Select(l => l.Left - l.Right).Order()];
        if (found.Count == 0 && differences.Length >= 60 && differences[differences.Length / 2] is var usual && Math.Abs(usual) >= Uneven)
        {
            found.Add(new(TimeSpan.FromSeconds(first), $"The {Name(usual < 0 ? -1 : 1)} side is {Math.Abs(usual):0} dB quieter through most of the tape"));
        }

        return found;
    }

    // -1 if the left side is missing, 1 if the right one is.
    private static int Side((double Left, double Right) level) =>
        Math.Max(level.Left, level.Right) < Audible || Math.Abs(level.Left - level.Right) < Missing ? 0 : level.Left < level.Right ? -1 : 1;

    private static string Name(int side) => side < 0 ? "left" : "right";
}
