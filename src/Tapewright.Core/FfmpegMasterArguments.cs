using System.Globalization;

namespace Tapewright.Core;

/// <summary>Builds the ffmpeg arguments that turn a recording into a lossless master, and check it.</summary>
public static class FfmpegMasterArguments
{
    // Says how to show the picture, without changing it: upper field first, NTSC colours, 4:3 shape.
    private const string Labels =
        "setparams=field_mode=tff:range=tv:color_primaries=smpte170m:color_trc=smpte170m:colorspace=smpte170m,setsar=10/11";

    /// <summary>
    /// Makes the master, and in the same pass writes a fingerprint of every recorded frame and of the sound.
    /// </summary>
    public static IReadOnlyList<string> Make(
        string recording, TimeSpan? length, string master, string pictureHashes, string soundHash)
    {
        // Cutting the input, not the outputs, makes all three end at the same place.
        string[] end = length is { } l ? ["-t", l.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)] : [];
        return
        [
            "-hide_banner", "-nostats", "-loglevel", "error", "-progress", "pipe:1", "-n",
            .. end, "-i", recording,
            "-map", "0:v", "-map", "0:a", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/90000",
            "-filter:v", Labels,
            "-c:v", "ffv1", "-level", "3", "-coder", "1", "-context", "0", "-g", "1", "-slices", "12", "-slicecrc", "1", "-field_order", "tt",
            "-c:a", "flac", master,
            .. Hashes(pictureHashes, soundHash),
        ];
    }

    /// <summary>Decodes a whole file and writes the same fingerprints for it.</summary>
    public static IReadOnlyList<string> Check(string file, string pictureHashes, string soundHash) =>
    [
        "-hide_banner", "-nostats", "-loglevel", "error", "-progress", "pipe:1", "-n",
        "-i", file,
        .. Hashes(pictureHashes, soundHash),
    ];

    private static string[] Hashes(string pictureHashes, string soundHash) =>
    [
        "-map", "0:v", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/1000", "-f", "framemd5", pictureHashes,
        "-map", "0:a", "-c:a", "pcm_s16le", "-f", "streamhash", "-hash", "md5", soundHash,
    ];
}
