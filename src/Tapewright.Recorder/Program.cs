using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Tapewright.Core;
using Tapewright.Recorder;

const long StopBelowFreeBytes = 5L << 30;

string? output = null, ffmpeg = "ffmpeg", liveName = null;
var faults = TapeFaults.None;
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
            case "--simulate-faults":
                faults = Enum.TryParse(value, ignoreCase: true, out TapeFaults parsed)
                    ? parsed
                    : throw new FormatException($"Unknown fault in {value}");
                break;
            case "--live": liveName = value; break;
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
        "[--max-minutes 300] [--live name] [--simulate-seconds 10] " +
        "[--simulate-faults MissingFrames,RepeatedFrames,SoundGap,SoundDrift]");
    return 2;
}

string timingLog = Path.ChangeExtension(output, ".frames.txt");
if (File.Exists(output) || File.Exists(timingLog))
{
    Console.Error.WriteLine("That recording already exists. Nothing was changed.");
    return 2;
}

// Two recorders sharing the card would spoil both recordings.
using var card = new Mutex(false, @"Local\Tapewright.CaptureCard");
if (simulateSeconds == 0 && !TakeCard(card))
{
    Console.Error.WriteLine("Another Tapewright recording is using the capture card.");
    return 3;
}

var drive = new DriveInfo(Path.GetPathRoot(output)!);
var start = new ProcessStartInfo(ffmpeg)
{
    RedirectStandardInput = true,
    RedirectStandardOutput = true,
    UseShellExecute = false,
};
IReadOnlyList<string> input = simulateSeconds > 0
    ? SimulatedTape.Input(simulateSeconds, faults)
    : FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc);
bool stopping = false;
string stopReason = "ffmpeg stopped by itself";
using var recorder = new Process { StartInfo = start };
await using LiveView? live = liveName is null ? null : new LiveView(liveName, () => Stop("stopped by you"));
foreach (string argument in FfmpegCaptureArguments.Build(
    input, output, timingLog, live?.PictureAddress, live?.SoundAddress))
{
    start.ArgumentList.Add(argument);
}

using var awake = new SleepBlocker();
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
    catch (Exception problem) when (problem is IOException or InvalidOperationException)
    {
        // ffmpeg has already exited, or never started.
    }
}

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Stop("stopped by you");
};

var tape = new EndOfTapeDetector(TimeSpan.FromSeconds(flatSeconds));
var timing = new TimingMonitor();
using var log = new LogFollower(timingLog);

RecorderStatus Status(string? finished) => RecorderStatus.From(
    timing,
    tape.PictureSeen,
    new FileInfo(output) is { Exists: true } file ? file.Length : 0,
    drive.AvailableFreeSpace,
    finished);

Console.WriteLine("Recording. Press Play on the VCR. Ctrl+C stops early.");

// This loop must keep reading: a full pipe would hold up the recording itself.
byte[] picture = new byte[MonitorPicture.Bytes];
Stream pictures = recorder.StandardOutput.BaseStream;
int faultsShown = 0, gapsShown = 0;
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

    foreach (string line in log.ReadNew())
    {
        timing.Add(line);
    }

    for (; faultsShown < timing.Faults.Count; faultsShown++)
    {
        Console.WriteLine($"{timing.Faults[faultsShown].At:hh\\:mm\\:ss}  {timing.Faults[faultsShown].MissingFrames:+0;-0} missing");
    }

    for (; gapsShown < timing.SoundGaps.Count; gapsShown++)
    {
        SoundGap gap = timing.SoundGaps[gapsShown];
        Console.WriteLine($"{gap.At:hh\\:mm\\:ss}  {gap.Length.TotalMilliseconds:0} ms of sound missing");
    }

    live?.Publish(Status(null));

    if (n % (60 * MonitorPicture.PerSecond) == 0)
    {
        Console.WriteLine($"{time:hh\\:mm\\:ss}  {(!tape.PictureSeen ? "waiting for a picture" : tape.IsBlank ? "blank since the last picture" : "recording")}");
    }
}

recorder.WaitForExit();
foreach (string line in log.ReadNew())
{
    timing.Add(line);
}

timing.Finish();
live?.Publish(Status(stopReason));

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
Console.WriteLine($"Repeated frames: {report.Repeated}");
Console.WriteLine($"Timing faults: {report.Faults.Count}");
foreach (TimingFault fault in report.Faults)
{
    Console.WriteLine($"  {fault.At:hh\\:mm\\:ss}  {fault.MissingFrames:+0;-0} missing");
}

Console.WriteLine($"Sound gaps: {report.SoundGaps.Count}");
foreach (SoundGap gap in report.SoundGaps)
{
    Console.WriteLine($"  {gap.At:hh\\:mm\\:ss}  {gap.Length.TotalMilliseconds:0} ms");
}

return recorder.ExitCode == 0 && report.Frames > 0 ? 0 : 1;

static bool TakeCard(Mutex card)
{
    try
    {
        return card.WaitOne(0);
    }
    catch (AbandonedMutexException)
    {
        return true; // The last recorder crashed, so the card is free.
    }
}
