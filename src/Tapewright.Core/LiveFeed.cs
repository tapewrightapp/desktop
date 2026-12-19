namespace Tapewright.Core;

/// <summary>What the recorder and the app must agree on to share a live view.</summary>
/// <remarks>
/// Each feed is a named pipe that only the same Windows user can open. The recorder sends copies and
/// never waits for the app.
/// </remarks>
public static class LiveFeed
{
    /// <summary>The name the app looks for unless told otherwise.</summary>
    public const string DefaultName = "tapewright";

    /// <summary>Width of the live picture, in pixels.</summary>
    public const int Width = 720;

    /// <summary>Height of the live picture, in pixels.</summary>
    public const int Height = 480;

    /// <summary>Bytes in one picture: blue, green, red and an unused byte for each pixel.</summary>
    public const int PictureBytes = Width * Height * 4;

    /// <summary>Sound samples a second, for each channel.</summary>
    public const int SampleRate = 48000;

    /// <summary>Bytes in one block of sound: 20 ms of 16-bit stereo.</summary>
    public const int SoundBytes = SampleRate / 50 * 2 * 2;

    /// <summary>Asks the recorder to stop, as a line sent to <see cref="Control"/>.</summary>
    public const string StopCommand = "stop";

    /// <summary>Pipe carrying one JSON <see cref="RecorderStatus"/> a line.</summary>
    public static string Status(string name) => $"{name}-status";

    /// <summary>Pipe carrying pictures of <see cref="PictureBytes"/> each.</summary>
    public static string Picture(string name) => $"{name}-picture";

    /// <summary>Pipe carrying blocks of <see cref="SoundBytes"/> each.</summary>
    public static string Sound(string name) => $"{name}-sound";

    /// <summary>Pipe the recorder listens to for commands.</summary>
    public static string Control(string name) => $"{name}-control";
}
