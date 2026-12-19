using System.Globalization;

namespace Tapewright.Core;

/// <summary>Builds the ffmpeg arguments for a movie's viewing copy, made from its master.</summary>
public static class FfmpegPlexArguments
{
    // Rebuilds the original 24 film frames a second, removes the black edges and the noise at the
    // bottom that every VCR leaves, and calms tape noise without softening lines.
    private const string Film =
        "setfield=tff,fieldmatch=order=tff:combmatch=full,yadif=deint=interlaced,decimate," +
        "crop=700:474:10:0,hqdn3d=2:3:4:6,setsar=10/11,format=yuv420p";

    // Looks very slightly better.
    private static readonly string[] Processor = ["-c:v", "libx264", "-preset", "slow", "-crf", "18"];

    // Takes about two thirds of the time.
    private static readonly string[] NvidiaCard =
    [
        "-c:v", "h264_nvenc", "-preset", "p7", "-tune", "hq", "-rc", "vbr", "-cq", "19", "-b:v", "0",
        "-spatial-aq", "1", "-temporal-aq", "1", "-rc-lookahead", "32", "-bf", "3",
    ];

    /// <param name="master">The master. It is only read.</param>
    /// <param name="copy">The MP4 file to make. It must not exist yet.</param>
    /// <param name="from">Where the movie starts on the tape.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="useNvidia">Uses an NVIDIA graphics card for the video.</param>
    public static IReadOnlyList<string> Build(string master, string copy, TimeSpan from, TimeSpan to, bool useNvidia = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(from, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(to, from);
        static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

        return
        [
            "-hide_banner", "-nostats", "-loglevel", "error", "-progress", "pipe:1", "-n",
            "-ss", Seconds(from), "-t", Seconds(to - from), "-i", master,
            "-map", "0:v", "-map", "0:a",
            "-filter:v", Film, "-fps_mode:v", "cfr", "-r", "24000/1001",
            .. useNvidia ? NvidiaCard : Processor,

            // Follows the master's timestamps, so lost frames and a drifting clock cannot shift the sound.
            "-filter:a", "aresample=async=1000:first_pts=0", "-c:a", "aac", "-b:a", "192k",
            "-movflags", "+faststart", copy,
        ];
    }
}
