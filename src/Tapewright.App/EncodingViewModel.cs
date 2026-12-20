using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.Core;
using Tapewright.Core.Conversion;

namespace Tapewright.App;

/// <summary>One thing to choose, with its official name and what it means in plain words.</summary>
public sealed record CodecChoice(string Name, string Help, string? Star = null)
{
    public override string ToString() => Name;
}

/// <summary>The codecs and their settings. The lists are in the order of the enums they stand for.</summary>
public sealed partial class EncodingViewModel : ObservableObject
{
    private const string Best = "★ Recommended", New = "★ Modern";

    private readonly SettingsViewModel _settings;
    private readonly FfmpegSetup _setup;
    private readonly HttpClient _http;
    private bool _hasFastAv1 = true;

    public EncodingViewModel(SettingsViewModel settings, FfmpegSetup setup, HttpClient http)
    {
        (_settings, _setup, _http) = (settings, setup, http);
        settings.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    public static IReadOnlyList<CodecChoice> Videos { get; } =
    [
        new("H.265 (HEVC)", "As good as H.264 in files about a quarter smaller. Plays on most devices made since 2016.", Best),
        new("H.264 (AVC)", "Plays on everything, also on old devices. Larger files."),
        new("AV1", "The newest and smallest. Slow to make, and needs a recent device to play.", New),
        new("DNxHR HQ", "For editing programs. Very large files."),
    ];

    public static IReadOnlyList<CodecChoice> Audios { get; } =
    [
        new("AAC", "Plays on everything.", Best),
        new("Opus", "Sounds better at low bitrates. Older devices may not play it.", New),
        new("AC-3", "For older home theater receivers."),
        new("FLAC", "Lossless, with larger files."),
        new("ALAC", "Lossless, for Apple devices."),
        new("PCM", "Uncompressed. Uses an MKV file."),
    ];

    public static IReadOnlyList<CodecChoice> Containers { get; } =
        [new("MP4", "Plays on everything.", Best), new("MKV", "Holds every codec. Some TVs cannot play it.")];

    public static IReadOnlyList<CodecChoice> MasterVideos { get; } =
    [
        new("FFV1", "The smallest, with checksums in every frame. Made for archives.", Best),
        new("Ut Video", "Quick to open and edit. About a sixth larger."),
        new("HuffYUV", "For older editing programs. About a third larger."),
        new("Uncompressed", "More than three times as large."),
    ];

    public static IReadOnlyList<CodecChoice> MasterAudios { get; } =
        [new("FLAC", "Lossless, with a checksum.", Best), new("ALAC", "Lossless, for Apple programs."), new("WavPack", "Lossless."), new("PCM", "Uncompressed.")];

    public static IReadOnlyList<CodecChoice> Recordings { get; } =
    [
        new("Ut Video", "Light work for the computer, which helps avoid dropped frames. About 26 GB an hour.", Best),
        new("FFV1", "A seventh smaller, but harder work while the tape plays."),
        new("HuffYUV", "For older editing programs. About 29 GB an hour."),
        new("Uncompressed", "Needs a fast disk. About 78 GB an hour."),
    ];

    public static IReadOnlyList<string> Speeds { get; } = ["Slow ★", "Very slow", "Medium", "Fast"];

    public static IReadOnlyList<string> Tunes { get; } = ["None ★", "Film", "Grain", "Animation"];

    public static IReadOnlyList<string> Rates { get; } = ["Quality ★", "Bitrate"];

    public static IReadOnlyList<string> Deinterlacers { get; } = ["BWDIF ★", "W3FDIF", "ESTDIF", "YADIF"];

    public static IReadOnlyList<string> Channels { get; } = ["As recorded", "Mono", "Left to both", "Right to both"];

    public static string InstallText { get; } = $"Download SVT-AV1 ({FfmpegPackage.MoreCodecs.Megabytes} MB)";

    private EncodingOptions Options => _settings.Encoding;

    public int Video
    {
        get => (int)Options.Video;
        set
        {
            // Each codec has a quality scale of its own, so a number does not carry over.
            Change(value, Options with { Video = (CopyVideo)value, Quality = null });
            _ = LookForEncoderAsync();
        }
    }

    public int Audio { get => (int)Options.Audio; set => Change(value, Options with { Audio = (CopyAudio)value }); }

    public int Container { get => Options.RealContainer == CopyContainer.Mkv ? 1 : 0; set => Change(value, Options with { Container = (CopyContainer)value }); }

    public bool CanChooseContainer => Options.Video != CopyVideo.DnxHr && Options.Audio != CopyAudio.Pcm;

    public int MasterVideo { get => Math.Max(0, (int)Options.MasterVideo - 1); set => Change(value, Options with { MasterVideo = value == 0 ? LosslessVideo.Recommended : (LosslessVideo)(value + 1) }); }

    public int MasterAudio { get => (int)Options.MasterAudio; set => Change(value, Options with { MasterAudio = (LosslessAudio)value }); }

    // This list starts with Ut Video, and the enum with FFV1.
    public int Recording
    {
        get => Options.Recording switch { LosslessVideo.Ffv1 => 1, LosslessVideo.HuffYuv => 2, LosslessVideo.Uncompressed => 3, _ => 0 };
        set => Change(value, Options with
        {
            Recording = value switch { 1 => LosslessVideo.Ffv1, 2 => LosslessVideo.HuffYuv, 3 => LosslessVideo.Uncompressed, _ => LosslessVideo.Recommended },
        });
    }

    /// <summary>Returns the official names of what a recording holds.</summary>
    public static string RecordingName(EncodingOptions options) => options.Recording switch
    {
        LosslessVideo.Ffv1 => "FFV1",
        LosslessVideo.HuffYuv => "HuffYUV",
        LosslessVideo.Uncompressed => "YUY2",
        _ => "Ut Video",
    } + ", PCM";

    public string VideoHelp => Videos[Video].Help;

    public string AudioHelp => Audios[Audio].Help;

    public string ContainerHelp => Options.RealContainer == CopyContainer.Mov ? "DNxHR is always saved as MOV, for editing programs." : Containers[Container].Help;

    public string MasterVideoHelp => MasterVideos[MasterVideo].Help;

    public string MasterAudioHelp => MasterAudios[MasterAudio].Help;

    public string RecordingHelp => Recordings[Recording].Help;

    /// <summary>Gets or sets a value indicating whether the advanced settings are in view.</summary>
    public bool IsAdvanced { get => _settings.ShowAdvanced; set => _settings.ShowAdvanced = value; }

    public bool HasEncoderSettings => Options.Video != CopyVideo.DnxHr;

    public bool IsX26 => Options.Video is CopyVideo.H264 or CopyVideo.H265;

    public int Rate { get => Options.VideoKbps is null ? 0 : 1; set => Change(value, Options with { VideoKbps = value == 0 ? null : Options.VideoKbps ?? 3000 }); }

    public bool IsConstantQuality => Options.VideoKbps is null;

    public string QualityHint => $"{EncodingOptions.TestedQuality(Options.Encoder(_settings.UseNvidia, _hasFastAv1))} ★";

    public decimal? Quality { get => Options.Quality; set => Change(0, Options with { Quality = (int?)value }); }

    public decimal? VideoKbps { get => Options.VideoKbps; set => Change(0, Options with { VideoKbps = (int?)value ?? Options.VideoKbps }); }

    public int Speed { get => (int)Options.Speed; set => Change(value, Options with { Speed = (EncoderSpeed)value }); }

    public int Tune { get => (int)Options.Tune; set => Change(value, Options with { Tune = (EncoderTune)value }); }

    public bool TenBit { get => Options.TenBit; set => Change(0, Options with { TenBit = value }); }

    public decimal? KeyframeSeconds { get => Options.KeyframeSeconds; set => Change(0, Options with { KeyframeSeconds = (int?)value ?? 2 }); }

    public decimal? BFrames { get => Options.BFrames; set => Change(0, Options with { BFrames = (int?)value }); }

    public decimal? Lookahead { get => Options.Lookahead; set => Change(0, Options with { Lookahead = (int?)value }); }

    public decimal? AqStrength { get => (decimal?)Options.AqStrength; set => Change(0, Options with { AqStrength = (double?)value }); }

    public string? Parameters { get => Options.Parameters; set => Change(0, Options with { Parameters = string.IsNullOrWhiteSpace(value) ? null : value }); }

    public int Deinterlacer { get => (int)Options.Deinterlacer; set => Change(value, Options with { Deinterlacer = (Deinterlacer)value }); }

    public decimal? NoiseLuma { get => (decimal)Options.NoiseLuma; set => Change(0, Options with { NoiseLuma = (double?)value ?? 2 }); }

    public decimal? NoiseChroma { get => (decimal)Options.NoiseChroma; set => Change(0, Options with { NoiseChroma = (double?)value ?? 3 }); }

    public decimal? NoiseLumaTime { get => (decimal)Options.NoiseLumaTime; set => Change(0, Options with { NoiseLumaTime = (double?)value ?? 4 }); }

    public decimal? NoiseChromaTime { get => (decimal)Options.NoiseChromaTime; set => Change(0, Options with { NoiseChromaTime = (double?)value ?? 6 }); }

    public decimal? CropLeft { get => Options.CropLeft; set => Change(0, Options with { CropLeft = (int?)value ?? EncodingOptions.DefaultLeft }); }

    public decimal? CropTop { get => Options.CropTop; set => Change(0, Options with { CropTop = (int?)value ?? EncodingOptions.DefaultTop }); }

    public decimal? CropRight { get => Options.CropRight; set => Change(0, Options with { CropRight = (int?)value ?? EncodingOptions.DefaultRight }); }

    public decimal? CropBottom { get => Options.CropBottom; set => Change(0, Options with { CropBottom = (int?)value ?? EncodingOptions.DefaultBottom }); }

    public bool HasAudioBitrate => Options.RealAudio is CopyAudio.Aac or CopyAudio.Opus or CopyAudio.Ac3;

    public decimal? AudioKbps { get => Options.AudioKbps; set => Change(0, Options with { AudioKbps = (int?)value ?? 192 }); }

    public int Channel { get => (int)Options.Channels; set => Change(value, Options with { Channels = (ChannelMode)value }); }

    public decimal? GainDb { get => (decimal)Options.GainDb; set => Change(0, Options with { GainDb = (double?)value ?? 0 }); }

    /// <summary>Gets what FFmpeg will be told, for those who know it.</summary>
    public string Command => string.Join(' ', Options.VideoArguments(Options.Encoder(_settings.UseNvidia, _hasFastAv1), 24)
        .Concat(["-vf", PlexVideo.Picture(_settings.Current.Extras, encoding: Options)])
        .Concat(Options.AudioArguments("aresample=async=1000:first_pts=0")));

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>Gets a value indicating whether to offer the fast AV1 encoder.</summary>
    public bool IsMissingFastAv1 => Options.Video == CopyVideo.Av1 && !_hasFastAv1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    public partial bool IsInstalling { get; set; }

    public bool CanInstall => !IsInstalling;

    [ObservableProperty]
    public partial double Percent { get; set; }

    /// <summary>Looks whether the FFmpeg in use has the fast AV1 encoder.</summary>
    public async Task LookForEncoderAsync()
    {
        if (Options.Video == CopyVideo.Av1 && _setup.Find() is { } program)
        {
            _hasFastAv1 = await new Ffmpeg(program).HasEncoderAsync("libsvtav1");
            OnPropertyChanged(string.Empty);
        }
    }

    [RelayCommand]
    private void Reset()
    {
        Problem = null;
        _settings.Encoding = new EncodingOptions();
    }

    [RelayCommand]
    private async Task InstallAsync()
    {
        IsInstalling = true;
        Problem = null;
        try
        {
            await _setup.InstallAsync(_http, FfmpegPackage.MoreCodecs, new Progress<double>(done => Percent = done * 100));
            await LookForEncoderAsync();
        }
        catch (Exception problem) when (problem is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            Problem = $"The encoder could not be added. {problem.Message}";
        }
        finally
        {
            IsInstalling = false;
        }
    }

    // A list reports -1 while its items change. Anything out of range is explained, and not kept.
    private void Change(int index, EncodingOptions options, [CallerMemberName] string? name = null)
    {
        if (index < 0)
        {
            return;
        }

        Problem = options.Problem;
        if (Problem is null && options != Options)
        {
            _settings.Encoding = options;
        }

        OnPropertyChanged(name);
    }
}
