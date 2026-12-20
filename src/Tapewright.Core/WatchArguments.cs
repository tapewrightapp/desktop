namespace Tapewright.Core;

/// <summary>Builds the ffmpeg arguments for watching the card without recording anything.</summary>
public static class WatchArguments
{
    /// <summary>Width of a picture, in the card's own pixels.</summary>
    public const int Width = 720;

    /// <summary>Height of a picture, in the card's own lines.</summary>
    public const int Height = 480;

    /// <summary>Bytes in one picture: blue, green, red and an unused byte for each pixel.</summary>
    public const int PictureBytes = Width * Height * 4;

    /// <summary>Sound samples a second, for each of the two channels.</summary>
    public const int SampleRate = 48000;

    /// <summary>Returns how many pictures a second arrive.</summary>
    /// <param name="originalLines">Whether both halves of each frame stay together, as they are on the tape.</param>
    public static double PicturesPerSecond(bool originalLines) => (originalLines ? 30000 : 60000) / 1001.0;

    /// <summary>
    /// Sends every picture to standard output and uncompressed sound to a pipe. Both start at the same moment
    /// and never leave anything out, so counting them tells exactly which sound belongs to which picture.
    /// </summary>
    /// <param name="input">The card, or a simulated tape.</param>
    /// <param name="originalLines">Whether to leave the two halves of each frame together, instead of showing them in turn.</param>
    /// <param name="soundAddress">Where the sound goes.</param>
    public static IReadOnlyList<string> Build(IReadOnlyList<string> input, bool originalLines, string soundAddress)
    {
        ArgumentNullException.ThrowIfNull(input);

        string turns = originalLines ? string.Empty : "bwdif=mode=send_field:parity=tff,";
        return
        [
            "-hide_banner", "-nostats", "-loglevel", "error", "-y",
            "-probesize", "32", "-analyzeduration", "0", // Starts sooner. The card's format is known.
            .. input,
            "-map", "0:v",
            "-filter:v", $"setfield=tff,{turns}scale=in_color_matrix=smpte170m:in_range=tv:flags=accurate_rnd+full_chroma_int,format=bgra",
            "-fps_mode:v", "cfr", "-r", originalLines ? "30000/1001" : "60000/1001",
            "-flush_packets", "1", "-f", "rawvideo", "pipe:1",
            "-map", "0:a", "-filter:a", "aresample=async=1:first_pts=0",
            "-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2",
            "-flush_packets", "1", "-f", "s16le", soundAddress,
        ];
    }
}
