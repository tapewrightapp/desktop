using System.Diagnostics;
using System.Globalization;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>Starts the recorder as its own program, so a problem in the app cannot harm a tape.</summary>
internal static class RecorderLauncher
{
    public static FfmpegSetup Ffmpeg { get; } = new(Path.Combine(AppSettings.Cache, "ffmpeg"));

    /// <summary>Gets or sets a value indicating whether the recorder shares nothing with this program. Otherwise it holds on to the
    /// command line's output, and a script that reads that would wait until the recorder ends.</summary>
    public static bool IsApart { get; set; }

    /// <summary>Starts recording from the capture card.</summary>
    /// <param name="liveName">Where the app listens.</param>
    /// <param name="source">Which card to record from, or null for a simulated tape.</param>
    /// <param name="output">The new recording.</param>
    /// <param name="stopAtEnd">Whether to stop when the tape ends. A full disk or a silent card always stops it.</param>
    /// <param name="encoding">Which lossless codec to use.</param>
    /// <param name="maxMinutes">When to stop at the latest, or null for the usual limit.</param>
    /// <param name="simulatedSeconds">The length of a simulated tape.</param>
    public static Process StartRecording(
        string liveName, CaptureProfile? source, string output, bool stopAtEnd, Core.Conversion.EncodingOptions encoding, int? maxMinutes, int simulatedSeconds) =>
        Start([
            "--output", output, "--live", liveName, "--encoding", encoding.ToJson(),
#if DEBUG
            // Lets the whole flow be tried with an earlier recording in place of a VCR.
            .. Environment.GetEnvironmentVariable("TAPEWRIGHT_REPLAY") is { } earlier ? ["--replay", earlier, "--stop-after-blank-seconds", "10"] : (string[])[],
#endif
            .. source is null ? ["--simulate-seconds", simulatedSeconds.ToString(CultureInfo.InvariantCulture)]
                : (string[])["--video", source.VideoDevice, "--sound", source.AudioDevice, "--pixel-format", source.PixelFormat],
            .. source?.Socket is { } pin ? ["--socket", pin.ToString(CultureInfo.InvariantCulture)] : (string[])[],
            .. !stopAtEnd ? ["--stop-after-blank-seconds", "0"] : source is null ? ["--stop-after-blank-seconds", "10"] : (string[])[],
            .. maxMinutes is { } limit ? ["--max-minutes", limit.ToString(CultureInfo.InvariantCulture)] : stopAtEnd ? (string[])[] : ["--max-minutes", "0"],
        ]);

    /// <summary>Starts the recorder program with these arguments. Throws if that is not possible.</summary>
    public static Process Start(IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "tapewright-recorder.exe"), [.. arguments, "--ffmpeg", Ffmpeg.Find() ?? throw new InvalidOperationException("FFmpeg is missing. Set it up below first.")])
        {
            CreateNoWindow = true,
            UseShellExecute = IsApart,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        return Process.Start(start) ?? throw new InvalidOperationException("The recorder did not start.");
    }

    /// <summary>Starts recording a simulated tape to a temporary file. Throws if that is not possible.</summary>
    public static Process StartSimulation(string liveName, int seconds, TapeFaults faults)
    {
        string folder = Directory.CreateTempSubdirectory("tapewright-simulation-").FullName;
        Process recorder = Start(
        [
            "--output", Path.Combine(folder, "simulated tape.mkv"),
            "--live", liveName,
            "--simulate-seconds", seconds.ToString(CultureInfo.InvariantCulture),
            "--simulate-faults", faults.ToString(),
            "--stop-after-blank-seconds", "10",
        ]);
        recorder.EnableRaisingEvents = true;
        recorder.Exited += (_, _) => DeleteSimulation(folder);
        return recorder;
    }

    private static void DeleteSimulation(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
            // Windows clears temporary files eventually.
        }
    }
}
