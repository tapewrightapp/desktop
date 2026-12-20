namespace Tapewright.Core;

/// <summary>What to ask a capture card for. Nothing here alters the picture.</summary>
/// <param name="VideoDevice">DirectShow name of the video device.</param>
/// <param name="AudioDevice">DirectShow name of the audio device.</param>
/// <param name="Width">Frame width in pixels.</param>
/// <param name="Height">Frame height in pixels.</param>
/// <param name="FrameRate">Frame rate as ffmpeg expects it, for example "30000/1001".</param>
public sealed record CaptureProfile(
    string VideoDevice,
    string AudioDevice,
    int Width,
    int Height,
    string FrameRate)
{
    /// <summary>Gets how pixels arrive, as ffmpeg names it. "yuyv422" is what most cards have before any conversion.</summary>
    public string PixelFormat { get; init; } = "yuyv422";

    /// <summary>Gets the pin of the socket to use, such as S-Video, or null to leave the card as it is.</summary>
    public int? Socket { get; init; }

    /// <summary>I-O DATA GV-USB2 recording NTSC tapes.</summary>
    public static CaptureProfile GvUsb2Ntsc { get; } = new(
        "GV-USB2, Analog Capture",
        "GV-USB2, Analog WaveIn",
        720,
        480,
        "30000/1001");
}
