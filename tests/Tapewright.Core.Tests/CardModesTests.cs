namespace Tapewright.Core.Tests;

public class CardModesTests
{
    private const string GvUsb2 = """
        [in#0 @ 1] DirectShow video device options (from video devices)
        [in#0 @ 1]  Pin "Video Capture" (alternative pin name "0")
        [in#0 @ 1]   pixel_format=yuyv422  min s=720x480 fps=29.97 max s=720x480 fps=60.0002
        [in#0 @ 1] Crossbar Switching Information for GV-USB2, Analog Capture:
        [in#0 @ 1]   Crossbar Output pin 0: "Video Decoder" related output pin: 1 current input pin: 1 compatible input pins: 0 1
        [in#0 @ 1]   Crossbar Output pin 1: "Audio Decoder" related output pin: 0 current input pin: 2 compatible input pins: 2
        [in#0 @ 1]   Crossbar Input pin 0 - "Video Composite" related input pin: 2
        [in#0 @ 1]   Crossbar Input pin 1 - "S-Video" related input pin: 2
        [in#0 @ 1]   Crossbar Input pin 2 - "Audio Line" related input pin: 0
        """;

    [Fact]
    public void ReadsTheCardAndItsSockets()
    {
        CardModes modes = CardModes.Parse(GvUsb2);
        Assert.Equal("yuyv422", modes.PixelFormat);
        Assert.Equal(1, modes.CurrentPin);
        Assert.Equal([new CardSocket(0, "Video Composite"), new CardSocket(1, "S-Video")], modes.Sockets);
    }

    [Theory]
    [InlineData("pixel_format=nv12  min s=1920x1080 fps=30 max s=1920x1080 fps=60", null)]
    [InlineData("pixel_format=yuyv422  min s=720x576 fps=25 max s=720x576 fps=25", null)]
    [InlineData("pixel_format=nv12 min s=160x120 fps=1 max s=1920x1080 fps=60\npixel_format=uyvy422 min s=720x480 fps=29.97 max s=720x480 fps=29.97", "uyvy422")]
    public void PicksTheBestFormatThatFitsATape(string text, string? format) => Assert.Equal(format, CardModes.Parse(text).PixelFormat);

    [Fact]
    public void NotesTheCardsSettingsInTheRecording()
    {
        var state = new CardState { Controls = [new CardControl(0, "Brightness", 140, 128, 0, 255), new CardControl(1, "Contrast", 105, 105, 0, 255)] };
        Assert.Equal("Brightness 140 (usually 128), Contrast 105", state.Describe());
        Assert.Null(new CardState().Describe());
        List<string> arguments = [.. FfmpegCaptureArguments.Build(["-i", "x"], "tape.mkv", "tape.txt", cardSettings: "Contrast 105")];
        Assert.Equal("CAPTURE_SETTINGS=Contrast 105", arguments[arguments.IndexOf("tape.mkv") - 1]);
    }

    [Fact]
    public void AsksForTheChosenSocket()
    {
        string plain = string.Join(' ', FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc));
        string chosen = string.Join(' ', FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc with { Socket = 0, PixelFormat = "uyvy422" }));
        Assert.DoesNotContain("crossbar", plain, StringComparison.Ordinal);
        Assert.Contains("-pixel_format uyvy422 -crossbar_video_input_pin_number 0", chosen, StringComparison.Ordinal);
    }
}
