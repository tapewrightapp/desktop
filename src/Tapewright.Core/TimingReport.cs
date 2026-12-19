namespace Tapewright.Core;

/// <summary>A place where frames went missing, or extra ones appeared (negative).</summary>
public readonly record struct TimingFault(TimeSpan At, int MissingFrames);

/// <summary>What the timing log says about a finished recording.</summary>
/// <param name="Frames">Video frames recorded.</param>
/// <param name="Repeated">Frames that were exact copies of the one before.</param>
/// <param name="Duration">Time from the first frame to the last.</param>
/// <param name="Faults">Places where frames are missing or extra.</param>
/// <param name="SoundGaps">Places where sound is missing.</param>
/// <param name="AudioMinusClock">
/// Sound recorded, minus the time it spanned. Growth over a long tape means sync drift.
/// </param>
public sealed record TimingReport(
    int Frames,
    int Repeated,
    TimeSpan Duration,
    IReadOnlyList<TimingFault> Faults,
    IReadOnlyList<SoundGap> SoundGaps,
    TimeSpan AudioMinusClock)
{
    /// <summary>Reads a whole log in ffmpeg's framecrc format.</summary>
    public static TimingReport Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var monitor = new TimingMonitor();
        foreach (string line in lines)
        {
            monitor.Add(line);
        }

        monitor.Finish();
        return new TimingReport(
            monitor.Frames,
            monitor.Repeated,
            monitor.Duration,
            monitor.Faults,
            monitor.SoundGaps,
            monitor.AudioMinusClock);
    }
}
