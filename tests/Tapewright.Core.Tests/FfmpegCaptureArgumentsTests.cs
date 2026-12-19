namespace Tapewright.Core.Tests;

public class FfmpegCaptureArgumentsTests
{
    private static readonly List<string> Args = [.. FfmpegCaptureArguments.Build(
        FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc), "tape.mkv", "tape.frames.txt")];

    // Everything up to the .mkv describes the recording; what follows is only monitoring.
    private static readonly List<string> Recording = Args[..(Args.IndexOf("tape.mkv") + 1)];

    [Theory]
    [InlineData("-c:v", "utvideo")]
    [InlineData("-pix_fmt", "yuv422p")]
    [InlineData("-c:a", "pcm_s16le")]
    [InlineData("-fps_mode:v", "passthrough")]
    [InlineData("-video_size", "720x480")]
    [InlineData("-framerate", "30000/1001")]
    [InlineData("-i", "video=GV-USB2, Analog Capture:audio=GV-USB2, Analog WaveIn")]
    public void Uses_lossless_capture_settings(string option, string expected)
    {
        int index = Recording.IndexOf(option);

        Assert.True(index >= 0, $"{option} is missing");
        Assert.Equal(expected, Recording[index + 1]);
    }

    [Fact]
    public void Never_filters_the_recording() =>
        Assert.DoesNotContain(Recording, a => a.StartsWith("-vf") || a.StartsWith("-af") || a.StartsWith("-filter"));

    [Fact]
    public void Never_overwrites_a_recording()
    {
        Assert.Contains("-n", Args);
        Assert.DoesNotContain("-y", Args);
    }

    [Fact]
    public void Watching_live_leaves_the_recording_settings_alone()
    {
        List<string> live = [.. FfmpegCaptureArguments.Build(
            FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc),
            "tape.mkv", "tape.frames.txt", "tcp://picture", "tcp://sound")];

        Assert.Equal(Recording, live[..(live.IndexOf("tape.mkv") + 1)]);
        Assert.Contains("tcp://picture", live);
        Assert.Contains("tcp://sound", live);
    }

    [Theory]
    [InlineData("tape.avi")]
    [InlineData("tape")]
    [InlineData(" ")]
    public void Rejects_unsafe_output_paths(string path) =>
        Assert.Throws<ArgumentException>(() => FfmpegCaptureArguments.Build([], path, "log.txt"));
}
