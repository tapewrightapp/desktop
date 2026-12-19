using System.Text.Json.Serialization;

namespace Tapewright.Core;

/// <summary>A place on the tape worth checking.</summary>
/// <param name="At">Where it is.</param>
/// <param name="MissingFrames">Frames lost there, if any.</param>
/// <param name="MissingSoundMs">Sound lost there, if any.</param>
public sealed record Problem(TimeSpan At, int MissingFrames, double MissingSoundMs);

/// <summary>What the recorder tells the app, twice a second.</summary>
/// <param name="Position">Length of the recording so far.</param>
/// <param name="PictureSeen">Whether the tape has shown a picture yet.</param>
/// <param name="Frames">Frames recorded.</param>
/// <param name="MissingFrames">Frames lost.</param>
/// <param name="RepeatedFrames">Frames that were exact copies of the one before.</param>
/// <param name="AverageRate">Frames a second, on average.</param>
/// <param name="LongestGapMs">Longest wait between two frames.</param>
/// <param name="JitterMs">How late each recent frame was.</param>
/// <param name="SoundGaps">How many times sound went missing.</param>
/// <param name="SoundMinusClockMs">Sound recorded, minus the time it spanned.</param>
/// <param name="Problems">The most recent places worth checking.</param>
/// <param name="FileBytes">Size of the recording.</param>
/// <param name="FreeBytes">Space left on the drive.</param>
/// <param name="Finished">Why recording ended, or null while it continues.</param>
public sealed record RecorderStatus(
    TimeSpan Position,
    bool PictureSeen,
    int Frames,
    int MissingFrames,
    int RepeatedFrames,
    double AverageRate,
    double LongestGapMs,
    IReadOnlyList<double> JitterMs,
    int SoundGaps,
    double SoundMinusClockMs,
    IReadOnlyList<Problem> Problems,
    long FileBytes,
    long FreeBytes,
    string? Finished)
{
    private const int MostProblems = 200;

    /// <summary>Describes a recording from its measurements.</summary>
    public static RecorderStatus From(
        TimingMonitor timing, bool pictureSeen, long fileBytes, long freeBytes, string? finished)
    {
        ArgumentNullException.ThrowIfNull(timing);

        return new RecorderStatus(
            timing.Duration,
            pictureSeen,
            timing.Frames,
            timing.Faults.Sum(f => f.MissingFrames),
            timing.Repeated,
            timing.AverageRate,
            timing.LongestGap.TotalMilliseconds,
            timing.RecentJitter(),
            timing.SoundGaps.Count,
            timing.AudioMinusClock.TotalMilliseconds,
            [.. timing.Faults.Select(f => new Problem(f.At, f.MissingFrames, 0))
                .Concat(timing.SoundGaps.Select(g => new Problem(g.At, 0, g.Length.TotalMilliseconds)))
                .OrderBy(p => p.At)
                .TakeLast(MostProblems)],
            fileBytes,
            freeBytes,
            finished);
    }
}

/// <summary>Turns <see cref="RecorderStatus"/> into JSON without reflection.</summary>
[JsonSerializable(typeof(RecorderStatus))]
public sealed partial class RecorderStatusJson : JsonSerializerContext;
