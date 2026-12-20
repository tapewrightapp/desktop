using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Tapewright.Core.Conversion;

/// <summary>Lossless video codecs, for recordings and masters. All give back exactly the same frames.</summary>
public enum LosslessVideo
{
    /// <summary>The choice for this purpose: Ut Video for recordings, which is light work, and FFV1 for masters, which is small.</summary>
    Recommended,
    Ffv1,
    UtVideo,
    HuffYuv,
    Uncompressed,
}

/// <summary>Lossless audio codecs for masters.</summary>
public enum LosslessAudio
{
    Flac,
    Alac,
    WavPack,
    Pcm,
}

/// <summary>Video codecs for viewing copies.</summary>
public enum CopyVideo
{
    H265,
    H264,
    Av1,

    /// <summary>Large files for editing programs. Each frame stands alone.</summary>
    DnxHr,
}

/// <summary>Audio codecs for viewing copies.</summary>
public enum CopyAudio
{
    Aac,
    Opus,
    Ac3,
    Flac,
    Alac,
    Pcm,
}

/// <summary>File types for viewing copies.</summary>
public enum CopyContainer
{
    Mp4,
    Mkv,
    Mov,
}

/// <summary>How much time an encoder takes to find a smaller file.</summary>
public enum EncoderSpeed
{
    Slow,
    Slowest,
    Medium,
    Fast,
}

/// <summary>What an encoder is told about the picture.</summary>
public enum EncoderTune
{
    None,
    Film,
    Grain,
    Animation,
}

/// <summary>Which side of the sound goes where.</summary>
public enum ChannelMode
{
    AsRecorded,
    Mono,
    LeftToBoth,
    RightToBoth,
}

/// <summary>How two fields become whole frames, for tapes not made on film.</summary>
public enum Deinterlacer
{
    Bwdif,
    W3fdif,
    Estdif,
    Yadif,
}

/// <summary>Programs that make video files.</summary>
public enum VideoEncoder
{
    X264,
    X265,
    SvtAv1,
    Aom,
    NvencH264,
    NvencH265,
    NvencAv1,
    DnxHr,
}

/// <summary>Codecs, and everything that can be tuned about them. A new one holds the tested defaults.</summary>
/// <remarks>The measurements behind the defaults are in docs/adr/0011-codecs.md.</remarks>
public sealed partial record EncodingOptions
{
    /// <summary>The part of the frame that copies keep unless told otherwise.</summary>
    public const int DefaultLeft = 10, DefaultTop = 0, DefaultRight = 10, DefaultBottom = 6;

    private static readonly EncodingJson Json = new(new JsonSerializerOptions());

    public LosslessVideo Recording { get; set; }

    public LosslessVideo MasterVideo { get; set; }

    public LosslessAudio MasterAudio { get; set; }

    public CopyVideo Video { get; set; }

    public CopyContainer Container { get; set; }

    /// <summary>Gets the constant quality (CRF, or CQ on NVIDIA), or null for the tested one. Lower is better and larger.</summary>
    public int? Quality { get; set; }

    /// <summary>Gets an average bitrate to aim for, instead of a constant quality.</summary>
    public int? VideoKbps { get; set; }

    public EncoderSpeed Speed { get; set; }

    public EncoderTune Tune { get; set; }

    public bool TenBit { get; set; }

    /// <summary>Gets the longest time between whole frames, in seconds. Also how exactly a copy can be cut without encoding it again.</summary>
    public int KeyframeSeconds { get; set; } = 2;

    public int? BFrames { get; set; }

    public int? Lookahead { get; set; }

    /// <summary>Gets how much detail goes to flat areas, or null for the encoder's own.</summary>
    public double? AqStrength { get; set; }

    /// <summary>Gets settings passed straight to the encoder, such as "deblock=-1,-1:psy-rd=1.0".</summary>
    public string? Parameters { get; set; }

    public CopyAudio Audio { get; set; }

    public int AudioKbps { get; set; } = 192;

    public ChannelMode Channels { get; set; }

    public double GainDb { get; set; }

    public Deinterlacer Deinterlacer { get; set; }

    /// <summary>Gets the strength of the noise reduction: brightness and colour within a frame, then over time.</summary>
    public double NoiseLuma { get; set; } = 2;

    public double NoiseChroma { get; set; } = 3;

    public double NoiseLumaTime { get; set; } = 4;

    public double NoiseChromaTime { get; set; } = 6;

    public int CropLeft { get; set; } = DefaultLeft;

    public int CropTop { get; set; } = DefaultTop;

    public int CropRight { get; set; } = DefaultRight;

    public int CropBottom { get; set; } = DefaultBottom;

    /// <summary>Gets the width of a cropped frame.</summary>
    [JsonIgnore]
    public int Width => 720 - CropLeft - CropRight;

    /// <summary>Gets the height of a cropped frame.</summary>
    [JsonIgnore]
    public int Height => 480 - CropTop - CropBottom;

    [JsonIgnore]
    public string Crop => Invariant($"crop={Width}:{Height}:{CropLeft}:{CropTop}");

    [JsonIgnore]
    public string Denoise => Invariant($"hqdn3d={NoiseLuma}:{NoiseChroma}:{NoiseLumaTime}:{NoiseChromaTime}");

    [JsonIgnore]
    public string PixelFormat => Video == CopyVideo.DnxHr ? "yuv422p" : TenBit ? "yuv420p10le" : "yuv420p";

    /// <summary>Gets the file type that will really be used, because not every type can hold every codec.</summary>
    [JsonIgnore]
    public CopyContainer RealContainer => Video == CopyVideo.DnxHr ? CopyContainer.Mov
        : Container == CopyContainer.Mov || (Container == CopyContainer.Mp4 && Audio == CopyAudio.Pcm) ? CopyContainer.Mkv : Container;

    /// <summary>Gets the audio codec that will really be used.</summary>
    [JsonIgnore]
    public CopyAudio RealAudio => RealContainer == CopyContainer.Mov && Audio is CopyAudio.Opus or CopyAudio.Flac && Video == CopyVideo.DnxHr ? CopyAudio.Pcm : Audio;

    /// <summary>Gets the ending of a copy's file name, with its dot.</summary>
    [JsonIgnore]
    public string Extension => RealContainer switch { CopyContainer.Mkv => ".mkv", CopyContainer.Mov => ".mov", _ => ".mp4" };

    /// <summary>Gets what is wrong with these choices, or null if nothing is.</summary>
    [JsonIgnore]
    public string? Problem =>
        new[] { CropLeft, CropTop, CropRight, CropBottom }.Any(c => c is < 0 or > 160 || c % 2 != 0) ? "Crop each side by an even number of pixels, from 0 to 160."
        : Quality is < 0 or > 63 ? "Quality must be from 0 to 63."
        : VideoKbps is < 100 or > 200_000 ? "The video bitrate must be from 100 to 200,000 kbps."
        : AudioKbps is < 64 or > 640 ? "The audio bitrate must be from 64 to 640 kbps."
        : KeyframeSeconds is < 1 or > 10 ? "The keyframe interval must be from 1 to 10 seconds."
        : BFrames is < 0 or > 16 || Lookahead is < 0 or > 60 || AqStrength is < 0 or > 3 || GainDb is < -30 or > 30 ? "One of the encoder settings is out of range."
        : new[] { NoiseLuma, NoiseChroma, NoiseLumaTime, NoiseChromaTime }.Any(n => n is < 0 or > 30) ? "Noise reduction must be from 0 to 30."
        : !string.IsNullOrWhiteSpace(Parameters) && !ParameterList().IsMatch(Parameters) ? "Write encoder parameters as name=value, with a colon between them."
        : null;

    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <exception cref="FormatException">The text is damaged, or a value is out of range.</exception>
    public static EncodingOptions FromJson(string text)
    {
        try
        {
            EncodingOptions options = JsonSerializer.Deserialize(text, Json.EncodingOptions) ?? new EncodingOptions();
            return options.Problem is { } problem ? throw new FormatException(problem) : options;
        }
        catch (JsonException problem)
        {
            throw new FormatException($"The encoding settings cannot be read. {problem.Message}");
        }
    }

    /// <summary>Returns these choices with another codec wherever this FFmpeg does not have the chosen one.</summary>
    /// <param name="ffmpeg">What will do the work, or null if that is not known.</param>
    public EncodingOptions For(InstalledFfmpeg? ffmpeg)
    {
        if (ffmpeg is null)
        {
            return this;
        }

        CopyVideo video = ffmpeg.Has(Needs(Video)) ? Video : ffmpeg.Has(Needs(CopyVideo.H265)) ? CopyVideo.H265 : CopyVideo.H264;
        return this with
        {
            Video = video,
            Quality = video == Video ? Quality : null, // Each codec has a scale of its own.
            Parameters = video == Video ? Parameters : null,
            Audio = ffmpeg.Has(Needs(Audio)) ? Audio : CopyAudio.Aac,
            MasterVideo = ffmpeg.Has(Needs(MasterVideo)) ? MasterVideo : LosslessVideo.Recommended,
            MasterAudio = ffmpeg.Has(Needs(MasterAudio)) ? MasterAudio : LosslessAudio.Flac,
            Recording = ffmpeg.Has(Needs(Recording)) ? Recording : LosslessVideo.Recommended,
        };
    }

    /// <summary>Returns the encoders that can make a codec, as "one|other".</summary>
    public static string Needs(CopyVideo codec) => codec switch
    {
        CopyVideo.H264 => "libx264",
        CopyVideo.H265 => "libx265",
        CopyVideo.Av1 => "libsvtav1|libaom-av1",
        _ => "dnxhd",
    };

    /// <inheritdoc cref="Needs(CopyVideo)"/>
    public static string Needs(CopyAudio codec) => codec switch
    {
        CopyAudio.Opus => "libopus",
        CopyAudio.Ac3 => "ac3",
        CopyAudio.Flac => "flac",
        CopyAudio.Alac => "alac",
        CopyAudio.Pcm => "pcm_s16le",
        _ => "aac",
    };

    /// <inheritdoc cref="Needs(CopyVideo)"/>
    public static string Needs(LosslessVideo codec) => codec switch
    {
        LosslessVideo.HuffYuv => "huffyuv",
        LosslessVideo.Uncompressed => "rawvideo",
        LosslessVideo.Ffv1 => "ffv1",
        _ => "utvideo",
    };

    /// <inheritdoc cref="Needs(CopyVideo)"/>
    public static string Needs(LosslessAudio codec) => codec switch
    {
        LosslessAudio.Alac => "alac",
        LosslessAudio.WavPack => "wavpack",
        LosslessAudio.Pcm => "pcm_s16le",
        _ => "flac",
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json.EncodingOptions);

    /// <summary>Returns the encoder to use.</summary>
    /// <param name="nvidia">Whether to use an NVIDIA card.</param>
    /// <param name="hasSvt">Whether this ffmpeg has the fast AV1 encoder.</param>
    public VideoEncoder Encoder(bool nvidia, bool hasSvt) => Video switch
    {
        CopyVideo.H264 => nvidia ? VideoEncoder.NvencH264 : VideoEncoder.X264,
        CopyVideo.H265 => nvidia ? VideoEncoder.NvencH265 : VideoEncoder.X265,
        CopyVideo.Av1 => nvidia ? VideoEncoder.NvencAv1 : hasSvt ? VideoEncoder.SvtAv1 : VideoEncoder.Aom,
        _ => VideoEncoder.DnxHr,
    };

    /// <summary>Returns what to call an encoder.</summary>
    public static string NameOf(VideoEncoder encoder) => encoder switch
    {
        VideoEncoder.X264 => "H.264 (x264)",
        VideoEncoder.X265 => "H.265 (x265)",
        VideoEncoder.SvtAv1 => "AV1 (SVT-AV1)",
        VideoEncoder.Aom => "AV1 (libaom)",
        VideoEncoder.NvencH264 => "H.264 (NVENC)",
        VideoEncoder.NvencH265 => "H.265 (NVENC)",
        VideoEncoder.NvencAv1 => "AV1 (NVENC)",
        _ => "DNxHR HQ",
    };

    /// <summary>Returns the tested quality of an encoder. Each has a scale of its own.</summary>
    public static int TestedQuality(VideoEncoder encoder) => encoder switch
    {
        VideoEncoder.X264 or VideoEncoder.Aom or VideoEncoder.SvtAv1 => 18,
        VideoEncoder.NvencAv1 => 24,
        _ => 19,
    };

    /// <summary>Returns ffmpeg's arguments for a copy's video.</summary>
    /// <param name="encoder">See <see cref="Encoder"/>.</param>
    /// <param name="framesPerSecond">Frames a second, rounded.</param>
    /// <param name="threads">How many processor threads it may use, or null for as many as it likes.</param>
    public IReadOnlyList<string> VideoArguments(VideoEncoder encoder, int framesPerSecond, int? threads = null)
    {
        if (encoder == VideoEncoder.DnxHr)
        {
            return ["-c:v", "dnxhd", "-profile:v", "dnxhr_hq"];
        }

        bool nvenc = encoder is VideoEncoder.NvencH264 or VideoEncoder.NvencH265 or VideoEncoder.NvencAv1;
        string quality = (Quality ?? TestedQuality(encoder)).ToString(CultureInfo.InvariantCulture);
        List<string> list = ["-c:v", encoder switch
        {
            VideoEncoder.X264 => "libx264",
            VideoEncoder.X265 => "libx265",
            VideoEncoder.SvtAv1 => "libsvtav1",
            VideoEncoder.Aom => "libaom-av1",
            VideoEncoder.NvencH264 => "h264_nvenc",
            VideoEncoder.NvencH265 => "hevc_nvenc",
            _ => "av1_nvenc",
        },
        ];

        int step = (int)Speed;
        list.AddRange(encoder switch
        {
            VideoEncoder.X264 or VideoEncoder.X265 => ["-preset", new[] { "slow", "veryslow", "medium", "fast" }[step]],
            VideoEncoder.SvtAv1 => ["-preset", new[] { "5", "3", "6", "8" }[step]],
            VideoEncoder.Aom => ["-cpu-used", new[] { "6", "4", "7", "8" }[step], "-row-mt", "1", "-tiles", "2x2"],
            _ => ["-preset", new[] { "p7", "p7", "p5", "p4" }[step], "-tune", "hq", "-rc", "vbr", "-spatial-aq", "1", "-temporal-aq", "1"],
        });

        if (VideoKbps is { } rate)
        {
            list.AddRange(["-b:v", Invariant($"{rate}k")]);
        }
        else
        {
            list.AddRange(nvenc ? ["-cq", quality, "-b:v", "0"] : encoder == VideoEncoder.Aom ? ["-crf", quality, "-b:v", "0"] : ["-crf", quality]);
        }

        string? tune = (encoder, Tune) switch
        {
            (VideoEncoder.X264, EncoderTune.Film) => "film",
            (VideoEncoder.X264 or VideoEncoder.X265, EncoderTune.Grain) => "grain",
            (VideoEncoder.X264 or VideoEncoder.X265, EncoderTune.Animation) => "animation",
            _ => null,
        };
        if (tune is not null)
        {
            list.AddRange(["-tune", tune]);
        }

        // Whole frames come often, and nothing refers back past one, so a copy can be cut without encoding it again.
        list.AddRange(["-g", Invariant($"{KeyframeSeconds * framesPerSecond}")]);
        List<string> own = [];
        if (encoder == VideoEncoder.X265)
        {
            own.AddRange(["log-level=error", "open-gop=0"]);
            Add(own, "bframes", BFrames);
            Add(own, "rc-lookahead", Lookahead);
            Add(own, "aq-strength", AqStrength);
            Add(own, "pools", threads);
        }
        else if (encoder == VideoEncoder.SvtAv1)
        {
            Add(own, "lookahead", Lookahead);
            Add(own, "lp", threads);
        }
        else
        {
            if (encoder is VideoEncoder.NvencH264 && BFrames is null)
            {
                list.AddRange(["-bf", "3"]);
            }
            else if (encoder != VideoEncoder.Aom && BFrames is { } between)
            {
                list.AddRange(["-bf", Invariant($"{between}")]);
            }

            if (encoder == VideoEncoder.Aom)
            {
                list.AddRange(["-lag-in-frames", Invariant($"{Math.Min(Lookahead ?? 35, 48)}")]);
            }
            else if (nvenc || Lookahead is not null)
            {
                list.AddRange(["-rc-lookahead", Invariant($"{Lookahead ?? 32}")]);
            }

            if (nvenc)
            {
                list.AddRange(["-forced-idr", "1"]);
            }

            if (AqStrength is { } strength && encoder != VideoEncoder.Aom)
            {
                list.AddRange(["-aq-strength", nvenc ? Invariant($"{Math.Clamp((int)Math.Round(strength * 8), 1, 15)}") : Invariant($"{strength}")]);
            }

            if (!nvenc && threads is { } most)
            {
                list.AddRange(["-threads:v", Invariant($"{most}")]);
            }
        }

        if (!string.IsNullOrWhiteSpace(Parameters) && !nvenc)
        {
            own.Add(Parameters.Trim());
        }

        if (own.Count > 0)
        {
            list.AddRange([encoder switch
            {
                VideoEncoder.X264 => "-x264-params",
                VideoEncoder.X265 => "-x265-params",
                VideoEncoder.SvtAv1 => "-svtav1-params",
                _ => "-aom-params",
            },
                string.Join(':', own),
            ]);
        }

        return list;
    }

    /// <summary>Returns ffmpeg's arguments for a copy's audio.</summary>
    /// <param name="steady">A filter that comes first.</param>
    public IReadOnlyList<string> AudioArguments(string steady)
    {
        string? sides = Channels switch
        {
            ChannelMode.Mono => "pan=mono|c0=0.5*c0+0.5*c1",
            ChannelMode.LeftToBoth => "pan=stereo|c0=c0|c1=c0",
            ChannelMode.RightToBoth => "pan=stereo|c0=c1|c1=c1",
            _ => null,
        };
        string filter = string.Join(',', new[] { steady, sides, GainDb == 0 ? null : Invariant($"volume={GainDb}dB") }.OfType<string>());
        string rate = Invariant($"{AudioKbps}k");
        return
        [
            "-filter:a", filter, .. RealAudio switch
            {
                CopyAudio.Opus => ["-c:a", "libopus", "-b:a", Invariant($"{Math.Min(AudioKbps, 510)}k")],
                CopyAudio.Ac3 => ["-c:a", "ac3", "-b:a", rate],
                CopyAudio.Flac => ["-c:a", "flac"],
                CopyAudio.Alac => ["-c:a", "alac"],
                CopyAudio.Pcm => ["-c:a", "pcm_s16le"],
                _ => (string[])["-c:a", "aac", "-b:a", rate],
            },
        ];
    }

    /// <summary>Returns the deinterlacing filter, which makes a frame from every field.</summary>
    public string DeinterlaceFilter() => Deinterlacer switch
    {
        Deinterlacer.W3fdif => "w3fdif=mode=field:parity=tff",
        Deinterlacer.Estdif => "estdif=mode=field:parity=tff",
        Deinterlacer.Yadif => "yadif=mode=send_field:parity=tff",
        _ => "bwdif=mode=send_field:parity=tff",
    };

    /// <summary>Returns ffmpeg's arguments for lossless video.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="forRecording">Whether a tape is being recorded, rather than a master made.</param>
    public static IReadOnlyList<string> Lossless(LosslessVideo codec, bool forRecording) => codec switch
    {
        LosslessVideo.UtVideo => ["-c:v", "utvideo", "-pred", "median", "-pix_fmt", "yuv422p"],
        LosslessVideo.HuffYuv => ["-c:v", "huffyuv", "-pred", "median", "-pix_fmt", "yuv422p"],
        LosslessVideo.Uncompressed => ["-c:v", "rawvideo", "-pix_fmt", "yuyv422"],
        LosslessVideo.Recommended when forRecording => Lossless(LosslessVideo.UtVideo, true),
        _ => ["-c:v", "ffv1", "-level", "3", "-coder", "1", "-context", "0", "-g", "1", "-slices", "12", "-slicecrc", "1", .. forRecording ? ["-pix_fmt", "yuv422p"] : (string[])[]],
    };

    /// <summary>Returns ffmpeg's arguments for a master's audio.</summary>
    public static IReadOnlyList<string> Lossless(LosslessAudio codec) =>
        ["-c:a", codec switch { LosslessAudio.Alac => "alac", LosslessAudio.WavPack => "wavpack", LosslessAudio.Pcm => "pcm_s16le", _ => "flac" }];

    /// <summary>Returns how large a lossless file is, compared with the recommended recording. Measured on a real tape.</summary>
    public static double RelativeSize(LosslessVideo codec, bool forRecording) => codec switch
    {
        LosslessVideo.Ffv1 => 0.86,
        LosslessVideo.HuffYuv => 1.13,
        LosslessVideo.Uncompressed => 3.04,
        LosslessVideo.Recommended when !forRecording => 0.86,
        _ => 1,
    };

    private static void Add<T>(List<string> list, string name, T? value)
        where T : struct, IFormattable
    {
        if (value is { } known)
        {
            list.Add($"{name}={known.ToString(null, CultureInfo.InvariantCulture)}");
        }
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    [GeneratedRegex(@"^\s*[A-Za-z0-9_-]+(=[A-Za-z0-9_.,+-]+)?(:[A-Za-z0-9_-]+(=[A-Za-z0-9_.,+-]+)?)*\s*$")]
    private static partial Regex ParameterList();
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(EncodingOptions))]
internal sealed partial class EncodingJson : JsonSerializerContext;
