using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Tapewright.Core;
using Tapewright.Recorder;

const long StopBelowFreeBytes = 5L << 30;

string? output = null, ffmpeg = "ffmpeg", liveName = null, recording = null, master = null;
TimeSpan? length = null, from = null, to = null, movie = null;
bool useNvidia = false;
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
            case "--master-of": recording = Path.GetFullPath(value); break;
            case "--plex-of": master = Path.GetFullPath(value); break;
            case "--from": from = TimeSpan.Parse(value, CultureInfo.InvariantCulture); break;
            case "--to": to = TimeSpan.Parse(value, CultureInfo.InvariantCulture); break;
            case "--movie-from": movie = TimeSpan.Parse(value, CultureInfo.InvariantCulture); break;
            case "--nvidia": useNvidia = bool.Parse(value); break;
            case "--length": length = TimeSpan.Parse(value, CultureInfo.InvariantCulture); break;
            default: throw new FormatException($"Unknown option {args[i]}");
        }
    }

    _ = output ?? throw new FormatException("--output is required");
    if (master is not null && !(from < to && (movie is null || (from < movie && movie < to))))
    {
        throw new FormatException("--plex-of needs --from and a later --to, with --movie-from between them if used");
    }
}
catch (FormatException problem)
{
    Console.Error.WriteLine(problem.Message);
    Console.Error.WriteLine(
        "Usage: tapewright-recorder --output tape.mkv [--ffmpeg path] [--stop-after-blank-seconds 180] " +
        "[--max-minutes 300] [--live name] [--simulate-seconds 10] " +
        "[--simulate-faults MissingFrames,RepeatedFrames,SoundGap,SoundDrift]\n" +
        "   or: tapewright-recorder --master-of tape.mkv --output master.mkv [--length 01:30:00] [--ffmpeg path]\n" +
        "   or: tapewright-recorder --plex-of master.mkv --output movie.mp4 --from 00:10:00 --to 01:40:00 [--movie-from 00:11:00] [--nvidia true] [--ffmpeg path]");
    return 2;
}

if (recording is not null || master is not null)
{
    return await ConvertAsync();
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

async Task<int> ConvertAsync()
{
    var shown = Stopwatch.StartNew();
    var total = Stopwatch.StartNew();
    try
    {
        using var awake = new SleepBlocker();
        var maker = new MasterMaker(ffmpeg);
        if (master is not null)
        {
            await maker.MakePlexCopyAsync(master, output, from!.Value, to!.Value, movie, useNvidia, Show);
            Console.WriteLine($"Plex copy made in {total.Elapsed:hh\\:mm\\:ss}");
            return 0;
        }

        Master made = await maker.MakeAsync(recording!, output, length, Show);
        Console.WriteLine($"Master matches the recording exactly: {made.Frames} frames, {made.Bytes / 1e9:0.0} GB, made in {total.Elapsed:hh\\:mm\\:ss}");
        return 0;
    }
    catch (Exception problem) when (problem is IOException or InvalidDataException or Win32Exception)
    {
        Console.Error.WriteLine(problem.Message);
        return 1;
    }
    void Show(string step, TimeSpan done)
    {
        if (shown.Elapsed.TotalSeconds >= 30)
        {
            shown.Restart();
            Console.WriteLine($"{step}: {done:hh\\:mm\\:ss}");
        }
    }
}
