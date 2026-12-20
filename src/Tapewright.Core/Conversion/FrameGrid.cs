using System.Globalization;

namespace Tapewright.Core.Conversion;

/// <summary>Gives every recorded frame a place on a steady clock, leaving a place empty for each lost frame.</summary>
/// <remarks>The ffmpeg filter in <see cref="PlexVideo.FillGaps"/> follows the same rule.</remarks>
public static class FrameGrid
{
    public const double FramesPerSecond = 30000.0 / 1001;

    /// <summary>Reads when each frame was recorded, in seconds, from the recorder's timing log.</summary>
    public static double[] ReadTimes(IEnumerable<string> timingLog)
    {
        ArgumentNullException.ThrowIfNull(timingLog);

        var times = new List<double>();
        foreach (string line in timingLog)
        {
            if (line.StartsWith("0,", StringComparison.Ordinal) && line.Split(',') is { Length: > 2 } parts)
            {
                times.Add(long.Parse(parts[2], CultureInfo.InvariantCulture) / 90000.0);
            }
        }

        return [.. times];
    }

    /// <summary>Returns the place of each frame, counting from 0.</summary>
    public static int[] Places(IReadOnlyList<double> times)
    {
        ArgumentNullException.ThrowIfNull(times);

        int[] places = new int[times.Count];
        if (places.Length == 0)
        {
            return places;
        }

        double first = times[0] * FramesPerSecond;
        places[0] = (int)Math.Floor(first);
        for (int i = 1; i < places.Length; i++)
        {
            double late = (times[i] * FramesPerSecond) - (first - places[0]) - places[i - 1] - 1;
            places[i] = places[i - 1] + 1 + (Math.Abs(late) > 0.75 ? (int)Math.Round(late) : 0);
        }

        return places;
    }
}
