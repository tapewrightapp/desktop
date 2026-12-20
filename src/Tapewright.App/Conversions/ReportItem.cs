using System.Globalization;
using Tapewright.Core;
using Tapewright.Core.Conversion;

namespace Tapewright.App.Conversions;

/// <summary>What was checked about a tape, in words.</summary>
public sealed class ReportItem(TapeReport report)
{
    /// <summary>Gets the findings, one to a line.</summary>
    public string Findings { get; } = string.Join('\n', new[]
    {
        $"The master has all {report.Frames.ToString("N0", CultureInfo.CurrentCulture)} frames that were recorded.",
        report.LostFrames switch
        {
            0 => "The capture card delivered every frame.",
            1 => "The capture card lost 1 frame. The copies repeat the one before it.",
            int lost => $"The capture card lost {lost.ToString("N0", CultureInfo.CurrentCulture)} frames. The copies repeat the ones before them.",
        },
        report.Sound switch
        {
            SoundTrack.Stereo => "The sound is stereo, as Hi-Fi tracks are.",
            SoundTrack.SameOnBoth => "Both sides of the sound are the same. This is normal for a mono film. Otherwise the VCR played only one Hi-Fi side.",
            SoundTrack.Linear => "The sound is the tape's mono linear track. If the tape has Hi-Fi sound, recording it again will sound much better.",
            _ => null,
        },
    }.OfType<string>().Concat(report.Copies.Values.Distinct().Select(c => $"Copies: {c}.")));

    public IReadOnlyList<string> Moments { get; } =
        [.. report.Moments.Select(m => $"{m.At.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)}   {m.Text}")];

    public string MomentsTitle => Moments.Count switch
    {
        0 => "No places need a closer look",
        1 => "1 place worth checking on the master",
        int many => $"{many} places worth checking on the master",
    };
}
