namespace Tapewright.Core.Tests;

public class FfmpegCaptureArgumentsTests
{
    private static readonly IReadOnlyList<string> Args =
        FfmpegCaptureArguments.Build(CaptureProfile.GvUsb2Ntsc, "tape.mkv");

    [Theory]
    [InlineData("-c:v", "utvideo")]
    [InlineData("-pix_fmt", "yuv422p")]
    [InlineData("-c:a", "pcm_s16le")]
    [InlineData("-fps_mode", "passthrough")]
    [InlineData("-video_size", "720x480")]
    [InlineData("-framerate", "30000/1001")]
    [InlineData("-i", "video=GV-USB2, Analog Capture:audio=GV-USB2, Analog WaveIn")]
    public void Uses_lossless_capture_settings(string option, string expected)
    {
        int index = Args.ToList().IndexOf(option);

        Assert.True(index >= 0, $"{option} is missing");
        Assert.Equal(expected, Args[index + 1]);
    }

    [Theory]
    [InlineData("-vf")]
    [InlineData("-af")]
    [InlineData("-filter_complex")]
    public void Never_filters_the_recording(string option) => Assert.DoesNotContain(option, Args);

    [Fact]
    public void Never_overwrites_a_recording()
    {
        Assert.Contains("-n", Args);
        Assert.DoesNotContain("-y", Args);
    }

    [Fact]
    public void Writes_to_the_requested_file() => Assert.Equal("tape.mkv", Args[^1]);

    [Theory]
    [InlineData("tape.avi")]
    [InlineData("tape")]
    [InlineData(" ")]
    public void Rejects_unsafe_output_paths(string path) =>
        Assert.Throws<ArgumentException>(() => FfmpegCaptureArguments.Build(CaptureProfile.GvUsb2Ntsc, path));
}
