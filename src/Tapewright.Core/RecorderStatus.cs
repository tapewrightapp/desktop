using System.Text.Json.Serialization;

namespace Tapewright.Core;

/// <summary>What the recorder tells the app, a few times a second.</summary>
/// <param name="Position">Length of the recording so far.</param>
/// <param name="PictureSeen">Whether the tape has shown a picture yet.</param>
/// <param name="Frames">Frames recorded.</param>
/// <param name="MissingFrames">Frames lost.</param>
/// <param name="RepeatedFrames">Frames that were exact copies of the one before.</param>
/// <param name="AverageRate">Frames a second, on average.</param>
/// <param name="LongestGapMs">Longest wait between two frames.</param>
/// <param name="JitterMs">How late each recent frame was.</param>
/// <param name="SoundGaps">Places where sound is missing.</param>
/// <param name="SoundMinusClockMs">Sound recorded, minus the time it spanned.</param>
/// <param name="FileBytes">Size of the recording.</param>
/// <param name="FreeBytes">Space left on the drive.</param>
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
    long FileBytes,
    long FreeBytes);

/// <summary>Turns <see cref="RecorderStatus"/> into JSON without reflection.</summary>
[JsonSerializable(typeof(RecorderStatus))]
public sealed partial class RecorderStatusJson : JsonSerializerContext;
