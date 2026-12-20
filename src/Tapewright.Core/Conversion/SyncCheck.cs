using System.Runtime.InteropServices;

namespace Tapewright.Core.Conversion;

/// <summary>How well a viewing copy keeps time with the tape.</summary>
/// <param name="PictureMs">Typical time of the picture, compared with the tape. Below zero is late.</param>
/// <param name="EarliestMs">The lowest ten-second average.</param>
/// <param name="LatestMs">The highest ten-second average.</param>
/// <param name="SoundMs">The furthest the sound strays. Below zero is late.</param>
/// <param name="Places">How many ten-second stretches had enough movement to measure.</param>
public sealed record SyncResult(double PictureMs, double EarliestMs, double LatestMs, double SoundMs, int Places)
{
    /// <summary>The most anyone should have to tolerate. Broadcasters start to object at about 45 ms early.</summary>
    public const double LimitMs = 60;

    public bool IsGood => Places > 0 && Math.Abs(SoundMs) < 25 && EarliestMs > -LimitMs && LatestMs < LimitMs;

    /// <summary>Gets a value indicating whether moving the sound by a fixed amount would be enough.</summary>
    public bool IsSteady => Places > 0 && LatestMs - EarliestMs < LimitMs;
}

/// <summary>Compares every frame and the sound of a copy with the tape it was made from.</summary>
public static class SyncCheck
{
    /// <summary>Samples a second in the sound used for checking.</summary>
    public const int SoundRate = 8000;

    private const double Search = 0.45;
    private const int Window = 2 * SoundRate;
    private const int MostLag = SoundRate / 4;

    /// <param name="tape">The tape's tiny pictures.</param>
    /// <param name="tapeSound">The tape's sound, starting at its beginning.</param>
    /// <param name="copy">The copy's tiny pictures, with times from its own beginning.</param>
    /// <param name="copySound">The copy's sound.</param>
    /// <param name="from">Where the copy starts on the tape.</param>
    public static SyncResult Compare(
        Fingerprints tape, ReadOnlyMemory<byte> tapeSound, Fingerprints copy, ReadOnlyMemory<byte> copySound, TimeSpan from)
    {
        ArgumentNullException.ThrowIfNull(tape);
        ArgumentNullException.ThrowIfNull(copy);

        double[] offsets = new double[copy.Count];
        Parallel.For(0, copy.Count, i => offsets[i] = PictureOffset(tape, copy, i, from.TotalSeconds));

        // A still picture matches everywhere, and so does a fade once its brightness is left out, so only stretches with some movement count.
        double[] places = [.. Enumerable.Range(0, copy.Count)
            .Where(i => !double.IsNaN(offsets[i]))
            .GroupBy(i => (int)(copy.Times[i] / 10))
            .Where(g => g.Count() >= 12)
            .Select(g => Median(g.Select(i => offsets[i])))];

        return places.Length == 0
            ? new SyncResult(0, 0, 0, SoundOffset(tapeSound, copySound, from), 0)
            : new SyncResult(Median(places), places.Min(), places.Max(), SoundOffset(tapeSound, copySound, from), places.Length);
    }

    private static double PictureOffset(Fingerprints tape, Fingerprints copy, int frame, double from)
    {
        // At 59.94 frames a second, a film's frames are each shown two or three times in a row.
        int near = copy.Count > 1 && copy.Times[1] - copy.Times[0] < 0.025 ? 3 : 1;
        if (frame < near || frame >= copy.Count - near
            || Fingerprints.DifferenceInShape(copy[frame], copy[frame - near]) < 1.5
            || Fingerprints.DifferenceInShape(copy[frame], copy[frame + near]) < 1.5)
        {
            return double.NaN;
        }

        double time = from + copy.Times[frame], best = double.MaxValue, at = 0;
        int first = tape.IndexAt(time - Search), last = first;
        for (; last < tape.Count && tape.Times[last] < time + Search; last++)
        {
            double difference = Fingerprints.DifferenceInShape(copy[frame], tape[last]);
            if (difference < best)
            {
                (best, at) = (difference, tape.Times[last]);
            }
        }

        if (best >= 12)
        {
            return double.NaN;
        }

        // Slow or dim pictures can match several moments almost as well. Those tell nothing about time.
        for (int i = first; i < last; i++)
        {
            if (Math.Abs(tape.Times[i] - at) > 0.06 && Fingerprints.DifferenceInShape(copy[frame], tape[i]) < (best * 1.5) + 0.3)
            {
                return double.NaN;
            }
        }

        return (at - time) * 1000;
    }

    // Slides two seconds of the copy along the tape, once a minute, and returns the worst offset.
    private static double SoundOffset(ReadOnlyMemory<byte> tapeSound, ReadOnlyMemory<byte> copySound, TimeSpan from)
    {
        int length = copySound.Length / 2, start = (int)Math.Round(from.TotalSeconds * SoundRate);
        int[] places = [.. Enumerable.Range(0, 1 + (length / (60 * SoundRate))).Select(m => (m * 60 * SoundRate) + (10 * SoundRate))
            .Where(p => p + Window < length && start + p + Window + MostLag < tapeSound.Length / 2 && start + p >= MostLag)];
        double[] offsets = new double[places.Length];
        Parallel.For(0, places.Length, n =>
        {
            ReadOnlySpan<short> copy = MemoryMarshal.Cast<byte, short>(copySound.Span).Slice(places[n], Window);
            ReadOnlySpan<short> tape = MemoryMarshal.Cast<byte, short>(tapeSound.Span);
            double best = 0;
            int lagOfBest = 0;
            for (int lag = -MostLag; lag <= MostLag; lag++)
            {
                double match = Match(copy, tape.Slice(start + places[n] + lag, Window));
                if (match > best)
                {
                    (best, lagOfBest) = (match, lag);
                }
            }

            offsets[n] = best > 0.6 ? lagOfBest * 1000.0 / SoundRate : double.NaN;
        });

        double[] heard = [.. offsets.Where(o => !double.IsNaN(o))];
        return heard.Length == 0 ? 0 : heard.MaxBy(Math.Abs);
    }

    // 1 for the same sound, 0 for unrelated sounds or silence.
    private static double Match(ReadOnlySpan<short> a, ReadOnlySpan<short> b)
    {
        long both = 0, left = 0, right = 0;
        for (int i = 0; i < a.Length; i++)
        {
            both += a[i] * b[i];
            left += a[i] * a[i];
            right += b[i] * b[i];
        }

        double quietest = 40.0 * 40 * a.Length;
        return left < quietest || right < quietest ? 0 : both / Math.Sqrt((double)left * right);
    }

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        return sorted[sorted.Length / 2];
    }
}
