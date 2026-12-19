using System.Globalization;

namespace Tapewright.Core;

/// <summary>A place where frames went missing, or extra ones appeared (negative).</summary>
public readonly record struct TimingFault(TimeSpan At, int MissingFrames);

/// <summary>What the timing log says about a recording.</summary>
/// <param name="Frames">Video frames recorded.</param>
/// <param name="Duration">Time from the first frame to the last.</param>
/// <param name="Faults">Places where frames are missing or extra.</param>
/// <param name="AudioMinusClock">
/// Sound recorded, minus the time it spanned. Growth over a long tape means sync drift.
/// </param>
public sealed record TimingReport(
    int Frames, TimeSpan Duration, IReadOnlyList<TimingFault> Faults, TimeSpan AudioMinusClock)
{
    private const double FrameSeconds = 1001.0 / 30000.0;

    // Long enough to average out the card's jitter, which repeats about every 23 frames.
    private const int BlockFrames = 60;

    /// <summary>Reads a log in ffmpeg's framecrc format.</summary>
    public static TimingReport Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var timeBase = new double[2];
        var video = new List<double>();
        double firstAudio = double.NaN, lastAudioEnd = 0, audioLength = 0;

        foreach (string line in lines)
        {
            if (line.StartsWith("#tb ", StringComparison.Ordinal))
            {
                string[] header = line[4..].Split([':', '/'], StringSplitOptions.TrimEntries);
                timeBase[int.Parse(header[0], CultureInfo.InvariantCulture)] =
                    double.Parse(header[1], CultureInfo.InvariantCulture) /
                    double.Parse(header[2], CultureInfo.InvariantCulture);
                continue;
            }

            string[] fields = line.Split(',', StringSplitOptions.TrimEntries);
            if (line.StartsWith('#') || fields.Length < 6)
            {
                continue; // A comment, or a last line cut short by a crash.
            }

            int stream = int.Parse(fields[0], CultureInfo.InvariantCulture);
            double start = long.Parse(fields[2], CultureInfo.InvariantCulture) * timeBase[stream];
            if (stream == 0)
            {
                video.Add(start);
                continue;
            }

            double length = long.Parse(fields[3], CultureInfo.InvariantCulture) * timeBase[stream];
            firstAudio = double.IsNaN(firstAudio) ? start : firstAudio;
            lastAudioEnd = start + length;
            audioLength += length;
        }

        return new TimingReport(
            video.Count,
            video.Count == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(video[^1] - video[0]),
            FindFaults(video),
            double.IsNaN(firstAudio)
                ? TimeSpan.Zero
                : TimeSpan.FromSeconds(audioLength - (lastAudioEnd - firstAudio)));
    }

    // A late frame catches up again; a missing one leaves every later frame behind.
    private static List<TimingFault> FindFaults(List<double> times)
    {
        var faults = new List<TimingFault>();
        double[] lag = [.. times.Chunk(BlockFrames)
            .Where(block => block.Length == BlockFrames)
            .Select((block, b) => Median(block.Select((t, i) => t - (((b * BlockFrames) + i) * FrameSeconds))))];

        if (lag.Length == 0)
        {
            return faults;
        }

        double level = lag[0];
        for (int b = 1; b < lag.Length; b++)
        {
            int settled = Math.Min(b + 1, lag.Length - 1);
            int missing = (int)Math.Round((lag[settled] - level) / FrameSeconds);
            if (Math.Abs(lag[b] - level) < FrameSeconds / 2 || missing == 0)
            {
                level = Math.Abs(lag[b] - level) < FrameSeconds / 2 ? lag[b] : level;
                continue;
            }

            faults.Add(new TimingFault(TimeSpan.FromSeconds(WidestGap(times, b) - times[0]), missing));
            level = lag[settled];
            b = settled;
        }

        return faults;
    }

    private static double WidestGap(List<double> times, int block)
    {
        int from = ((block - 1) * BlockFrames) + 1;
        int to = Math.Min((block + 1) * BlockFrames, times.Count);
        return times[Enumerable.Range(from, to - from).MaxBy(i => times[i] - times[i - 1])];
    }

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        return sorted[sorted.Length / 2];
    }
}
