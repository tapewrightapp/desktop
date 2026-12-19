using System.Globalization;

namespace Tapewright.Core;

/// <summary>Builds the ffmpeg arguments for a movie's viewing copy, made from its master.</summary>
public static class FfmpegPlexArguments
{
    // "decimate" assumes that no frame is ever missing, so each lost frame would move the picture ahead
    // of the sound. This counts from the first frame, gives every frame a place on a steady clock, and
    // repeats a frame where one is missing. It moves only when a frame is most of a place off, so small
    // timing errors do nothing.
    private const string FillGaps =
        "setpts='st(2,if(eq(N,0),T*30000/1001,ld(2)));st(1,T*30000/1001-ld(2)-ld(0)-1);" +
        "st(0,if(eq(N,0),0,ld(0)+1+if(gt(abs(ld(1)),0.75),round(ld(1)),0)));" +
        "ld(0)*1001/30000/TB',fps=30000/1001,";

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
    /// <param name="from">Where the copy starts on the tape.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="useNvidia">Uses an NVIDIA graphics card for the video.</param>
    /// <param name="chapters">A file with chapter marks, if the copy has any.</param>
    public static IReadOnlyList<string> Build(string master, string copy, TimeSpan from, TimeSpan to, bool useNvidia = false, string? chapters = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(from, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(to, from);
        static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

        return
        [
            "-hide_banner", "-nostats", "-loglevel", "error", "-progress", "pipe:1", "-n",
            "-ss", Seconds(from), "-t", Seconds(to - from), "-i", master,
            .. chapters is null ? (string[])[] : ["-f", "ffmetadata", "-i", chapters, "-map_chapters", "1"],
            "-map", "0:v", "-map", "0:a",
            "-filter:v", FillGaps + Film, "-fps_mode:v", "cfr", "-r", "24000/1001",
            .. useNvidia ? NvidiaCard : Processor,

            // Follows the master's timestamps, so lost frames and a drifting clock cannot shift the sound.
            "-filter:a", "aresample=async=1000:first_pts=0", "-c:a", "aac", "-b:a", "192k",
            "-movflags", "+faststart", copy,
        ];
    }

    /// <summary>Describes two chapters, so the previews can be watched or skipped.</summary>
    public static string PreviewChapters(TimeSpan from, TimeSpan movie, TimeSpan to)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(movie, from);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(to, movie);
        static string Chapter(string title, TimeSpan start, TimeSpan end) => string.Create(
            CultureInfo.InvariantCulture,
            $"[CHAPTER]\nTIMEBASE=1/1000\nSTART={(long)start.TotalMilliseconds}\nEND={(long)end.TotalMilliseconds}\ntitle={title}\n");

        return ";FFMETADATA1\n" + Chapter("Previews", TimeSpan.Zero, movie - from) + Chapter("Movie", movie - from, to - from);
    }
}
