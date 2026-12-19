using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Tapewright.Core;
using Tapewright.Recorder;

const long StopBelowFreeBytes = 5L << 30;

string? output = null, ffmpeg = "ffmpeg";
int flatSeconds = 180, maxMinutes = 300, simulateSeconds = 0;

try
{
    for (int i = 0; i < args.Length; i += 2)
    {
        string value = i + 1 < args.Length ? args[i + 1] : throw new FormatException($"{args[i]} needs a value");
        switch (args[i])
        {
            case "--output": output = Path.GetFullPath(value); break;
            case "--ffmpeg": ffmpeg = Path.GetFileName(value) == value ? value : Path.GetFullPath(value); break;
            case "--stop-after-blank-seconds": flatSeconds = int.Parse(value, CultureInfo.InvariantCulture); break;
            case "--max-minutes": maxMinutes = int.Parse(value, CultureInfo.InvariantCulture); break;
            case "--simulate-seconds": simulateSeconds = int.Parse(value, CultureInfo.InvariantCulture); break;
            default: throw new FormatException($"Unknown option {args[i]}");
        }
    }

    _ = output ?? throw new FormatException("--output is required");
}
catch (FormatException problem)
{
    Console.Error.WriteLine(problem.Message);
    Console.Error.WriteLine(
        "Usage: tapewright-recorder --output tape.mkv [--ffmpeg path] [--stop-after-blank-seconds 180] " +
        "[--max-minutes 300] [--simulate-seconds 10]");
    return 2;
}

string timingLog = Path.ChangeExtension(output, ".frames.txt");
if (File.Exists(output) || File.Exists(timingLog))
{
    Console.Error.WriteLine("That recording already exists. Nothing was changed.");
    return 2;
}

var drive = new DriveInfo(Path.GetPathRoot(output)!);
var start = new ProcessStartInfo(ffmpeg)
{
    RedirectStandardInput = true,
    RedirectStandardOutput = true,
    UseShellExecute = false,
};
IReadOnlyList<string> input = simulateSeconds > 0
    ? FfmpegCaptureArguments.SimulatedInput(simulateSeconds)
    : FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc);
foreach (string argument in FfmpegCaptureArguments.Build(input, output, timingLog))
{
    start.ArgumentList.Add(argument);
}

using var awake = new SleepBlocker();
using var recorder = new Process { StartInfo = start };
try
{
    recorder.Start();
}
catch (Win32Exception problem)
{
    Console.Error.WriteLine($"Could not start ffmpeg ({ffmpeg}): {problem.Message}");
    return 1;
}

recorder.PriorityClass = ProcessPriorityClass.High;

bool stopping = false;
string stopReason = "ffmpeg stopped by itself";
void Stop(string reason)
{
    if (stopping)
    {
        return;
    }

    stopping = true;
    stopReason = reason;
    try
    {
        recorder.StandardInput.Write('q'); // Lets ffmpeg finish the file properly.
        recorder.StandardInput.Flush();
    }
    catch (IOException)
    {
        // ffmpeg has already exited.
    }
}

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Stop("stopped by you");
};

Console.WriteLine("Recording. Press Play on the VCR. Ctrl+C stops early.");

// This loop must keep reading: a full pipe would hold up the recording itself.
var tape = new EndOfTapeDetector(TimeSpan.FromSeconds(flatSeconds));
byte[] picture = new byte[MonitorPicture.Bytes];
Stream pictures = recorder.StandardOutput.BaseStream;
for (int n = 0; pictures.ReadAtLeast(picture, picture.Length, throwOnEndOfStream: false) == picture.Length; n++)
{
    TimeSpan time = TimeSpan.FromSeconds((double)n / MonitorPicture.PerSecond);
    if (tape.Update(time, MonitorPicture.IsFlat(picture)))
    {
        Stop("end of tape");
    }
    else if (time.TotalMinutes >= maxMinutes)
    {
        Stop("time limit reached");
    }
    else if (n % 20 == 0 && drive.AvailableFreeSpace < StopBelowFreeBytes)
    {
        Stop("disk almost full");
    }

    if (n % (60 * MonitorPicture.PerSecond) == 0)
    {
        Console.WriteLine($"{time:hh\\:mm\\:ss}  {(tape.PictureSeen ? "picture seen" : "waiting for a picture")}");
    }
}

recorder.WaitForExit();

if (!File.Exists(timingLog))
{
    Console.Error.WriteLine($"Nothing was recorded (ffmpeg exit code {recorder.ExitCode}).");
    return 1;
}

TimingReport report = TimingReport.Parse(File.ReadLines(timingLog));
Console.WriteLine($"Finished: {stopReason}");
Console.WriteLine($"Frames: {report.Frames} over {report.Duration:hh\\:mm\\:ss\\.fff}");
Console.WriteLine($"Last picture: {tape.LastPicture:hh\\:mm\\:ss}");
Console.WriteLine($"Sound minus clock: {report.AudioMinusClock.TotalMilliseconds:+0;-0;0} ms");
Console.WriteLine($"Timing faults: {report.Faults.Count}");
foreach (TimingFault fault in report.Faults)
{
    Console.WriteLine($"  {fault.At:hh\\:mm\\:ss}  {fault.MissingFrames:+0;-0} missing");
}

return recorder.ExitCode == 0 && report.Frames > 0 ? 0 : 1;
