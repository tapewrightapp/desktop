using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public class EncodingOptionsTests
{
    [Fact]
    public void ComesBackFromJsonUnchanged()
    {
        var options = new EncodingOptions { Video = CopyVideo.Av1, Audio = CopyAudio.Opus, Quality = 25, TenBit = true, GainDb = -1.5, Parameters = "tune=0", CropLeft = 12 };
        Assert.Equal(options, EncodingOptions.FromJson(options.ToJson()));
        Assert.Equal(new EncodingOptions(), EncodingOptions.FromJson("{}"));
    }

    [Theory]
    [InlineData("""{"CropLeft":7}""")]
    [InlineData("""{"Quality":90}""")]
    [InlineData("""{"KeyframeSeconds":0}""")]
    [InlineData("""{"Parameters":"crf=1 -y c:/other.mkv"}""")]
    [InlineData("""{"Video":"Unknown"}""")]
    [InlineData("nonsense")]
    public void RefusesWhatCannotWork(string json) => Assert.Throws<FormatException>(() => EncodingOptions.FromJson(json));

    [Theory]
    [InlineData(CopyVideo.H265, false, false, "libx265", "19")]
    [InlineData(CopyVideo.H264, false, false, "libx264", "18")]
    [InlineData(CopyVideo.Av1, false, true, "libsvtav1", "22")]
    [InlineData(CopyVideo.Av1, false, false, "libaom-av1", "18")]
    [InlineData(CopyVideo.H265, true, false, "hevc_nvenc", "19")]
    public void EachCodecHasItsOwnTestedQuality(CopyVideo video, bool nvidia, bool svt, string encoder, string quality)
    {
        var options = new EncodingOptions { Video = video };
        IReadOnlyList<string> arguments = options.VideoArguments(options.Encoder(nvidia, svt), 24);
        Assert.Equal(encoder, After(arguments, "-c:v"));
        Assert.Equal(quality, After(arguments, nvidia ? "-cq" : "-crf"));
        Assert.Equal("48", After(arguments, "-g"));
    }

    [Fact]
    public void AdvancedChoicesReachTheEncoder()
    {
        var options = new EncodingOptions { BFrames = 5, Lookahead = 40, AqStrength = 0.8, Parameters = "psy-rd=1.0", Tune = EncoderTune.Grain, Speed = EncoderSpeed.Medium };
        IReadOnlyList<string> arguments = options.VideoArguments(VideoEncoder.X265, 24, 3);
        Assert.Equal("log-level=error:open-gop=0:bframes=5:rc-lookahead=40:aq-strength=0.8:pools=3:psy-rd=1.0", After(arguments, "-x265-params"));
        Assert.Equal(("grain", "medium"), (After(arguments, "-tune"), After(arguments, "-preset")));
    }

    [Fact]
    public void ABitrateReplacesTheQuality()
    {
        IReadOnlyList<string> arguments = new EncodingOptions { VideoKbps = 4000 }.VideoArguments(VideoEncoder.X265, 24);
        Assert.Equal("4000k", After(arguments, "-b:v"));
        Assert.DoesNotContain("-crf", arguments);
    }

    [Theory]
    [InlineData(CopyVideo.H265, CopyContainer.Mp4, CopyAudio.Aac, ".mp4", CopyAudio.Aac)]
    [InlineData(CopyVideo.H265, CopyContainer.Mp4, CopyAudio.Pcm, ".mkv", CopyAudio.Pcm)]
    [InlineData(CopyVideo.DnxHr, CopyContainer.Mp4, CopyAudio.Opus, ".mov", CopyAudio.Pcm)]
    [InlineData(CopyVideo.DnxHr, CopyContainer.Mkv, CopyAudio.Aac, ".mov", CopyAudio.Aac)]
    [InlineData(CopyVideo.Av1, CopyContainer.Mkv, CopyAudio.Opus, ".mkv", CopyAudio.Opus)]
    public void TheFileTypeFitsTheCodecs(CopyVideo video, CopyContainer container, CopyAudio audio, string extension, CopyAudio used)
    {
        var options = new EncodingOptions { Video = video, Container = container, Audio = audio };
        Assert.Equal((extension, used), (options.Extension, options.RealAudio));
    }

    [Fact]
    public void TheDefaultsCropAndCleanAsBefore()
    {
        var options = new EncodingOptions();
        Assert.Equal((PlexVideo.Crop, PlexVideo.CalmNoise), (options.Crop, options.Denoise));
    }

    [Theory]
    [InlineData(LosslessVideo.Recommended, true, "utvideo")]
    [InlineData(LosslessVideo.Recommended, false, "ffv1")]
    [InlineData(LosslessVideo.Uncompressed, true, "rawvideo")]
    public void RecordingsAndMastersHaveTheirOwnBestCodec(LosslessVideo codec, bool recording, string expected) =>
        Assert.Equal(expected, After(EncodingOptions.Lossless(codec, recording), "-c:v"));

    private static string After(IReadOnlyList<string> arguments, string name) => arguments[arguments.ToList().IndexOf(name) + 1];
}
