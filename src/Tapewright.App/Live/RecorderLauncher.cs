using System.Diagnostics;
using System.Globalization;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>Starts the recorder as its own program, so a problem in the app cannot harm a tape.</summary>
internal static class RecorderLauncher
{
    /// <summary>Starts recording from the capture card.</summary>
    public static Process StartRecording(string liveName, string output) =>
        Start(["--output", output, "--live", liveName]);

    /// <summary>Starts the recorder program with these arguments. Throws if that is not possible.</summary>
    public static Process Start(IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "tapewright-recorder.exe"), [.. arguments, "--ffmpeg", FindFfmpeg()])
        {
            CreateNoWindow = true,
            UseShellExecute = false,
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

    // A chosen copy wins, then the developer's copy inside the project, then whatever Windows can find.
    private static string FindFfmpeg()
    {
        if (Environment.GetEnvironmentVariable("TAPEWRIGHT_FFMPEG") is { Length: > 0 } chosen)
        {
            return chosen;
        }

        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string local = Path.Combine(folder.FullName, ".local");
            if (File.Exists(Path.Combine(folder.FullName, "Tapewright.slnx")) && Directory.Exists(local))
            {
                return Directory.EnumerateFiles(local, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault() ?? "ffmpeg";
            }
        }

        return "ffmpeg";
    }
}
