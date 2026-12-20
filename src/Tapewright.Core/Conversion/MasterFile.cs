namespace Tapewright.Core.Conversion;

/// <summary>Makes a lossless master, and proves that nothing changed.</summary>
public static class MasterFile
{
    // Says how to show the picture, without changing it: upper field first, NTSC colours, 4:3 shape.
    private const string Labels =
        "setparams=field_mode=tff:range=tv:color_primaries=smpte170m:color_trc=smpte170m:colorspace=smpte170m,setsar=10/11";

    /// <summary>Output arguments for the master itself.</summary>
    /// <param name="master">The file to make.</param>
    /// <param name="threads">How many processor threads it may use, or null for all of them.</param>
    /// <param name="encoding">Which lossless codecs to use, or null for the tested ones.</param>
    public static IReadOnlyList<string> Output(string master, string? threads = null, EncodingOptions? encoding = null) =>
    [
        "-map", "0:v", "-map", "0:a", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/90000",
        "-filter:v", Labels,
        .. EncodingOptions.Lossless(encoding?.MasterVideo ?? LosslessVideo.Recommended, forRecording: false), "-field_order", "tt",
        .. threads is null ? (string[])[] : ["-threads:v", threads],
        .. EncodingOptions.Lossless(encoding?.MasterAudio ?? LosslessAudio.Flac), "-f", "matroska", master,
    ];

    /// <summary>Output arguments that fingerprint every frame with its time, and the whole sound.</summary>
    public static IReadOnlyList<string> Hashes(string pictures, string sound) =>
    [
        "-map", "0:v", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/1000", "-pix_fmt", "yuv422p", "-f", "framemd5", pictures,
        "-map", "0:a", "-c:a", "pcm_s16le", "-f", "streamhash", "-hash", "md5", sound,
    ];

    /// <summary>Compares two lists of fingerprints and returns how many there are.</summary>
    /// <exception cref="InvalidDataException">They differ.</exception>
    public static long Compare(string before, string after)
    {
        // Lines starting with # describe the file. The rest are time and fingerprint.
        static IEnumerable<string> Read(string path) => File.ReadLines(path).Where(l => !l.StartsWith('#'));

        long count = 0;
        using IEnumerator<string> made = Read(after).GetEnumerator();
        foreach (string expected in Read(before))
        {
            if (!made.MoveNext() || made.Current != expected)
            {
                throw new InvalidDataException($"The master differs from the recording, starting at item {count + 1}.");
            }

            count++;
        }

        return !made.MoveNext() && count > 0
            ? count
            : throw new InvalidDataException("The master and the recording have different lengths.");
    }

    /// <summary>Returns when each fingerprinted frame is shown, in seconds.</summary>
    public static double[] Times(string pictures) =>
    [
        .. File.ReadLines(pictures).Where(l => !l.StartsWith('#'))
            .Select(l => long.Parse(l.Split(',')[2], System.Globalization.CultureInfo.InvariantCulture) / 1000.0),
    ];
}
