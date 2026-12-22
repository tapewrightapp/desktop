using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Tapewright.Core;
using Tapewright.Core.Conversion;
using Tapewright.Recorder;

const long StopBelowFreeBytes = 5L << 30;
TimeSpan longestWait = TimeSpan.FromSeconds(15);

string? replay = null;
string? output = null, ffmpeg = "ffmpeg", liveName = null, recording = null, master = null, backup = null, status = null;
TimeSpan? movieStart = null;
int? movieMinutes = null;
long? tapeId = null;
var copies = ViewingCopies.WholeTape;
var extras = Extras.All;
var encoding = new EncodingOptions();
bool useNvidia = true, replace = false, retry = false;
var faults = TapeFaults.None;
CaptureProfile source = CaptureProfile.GvUsb2Ntsc;
int flatSeconds = 180, maxMinutes = 300, simulateSeconds = 0;

if (args is ["--set-control", string changed, string which, string setting])
{
    return CaptureDevices.Set(changed, int.Parse(which, CultureInfo.InvariantCulture), int.Parse(setting, CultureInfo.InvariantCulture)) ? 0 : 1;
}

if (args is ["--devices"])
{
    foreach (CaptureDevice device in CaptureDevices.Video())
    {
        Console.WriteLine($"Video: {device.Id}");
        if (CaptureDevices.Ask(device.Id) is { } state)
        {
            Console.WriteLine($"  signal {state.HasSignal}, VCR mode {state.IsVcrMode}, standard {state.Standard}, lines {state.Lines}");
            foreach (CardControl control in state.Controls)
            {
                Console.WriteLine($"  {control.Name}: {control.Value} (usually {control.Default}, {control.Least} to {control.Most})");
            }
        }
    }

    foreach (CaptureDevice device in CaptureDevices.Sound())
    {
        Console.WriteLine($"Sound: {device.Id}");
    }

    return 0;
}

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
            case "--replay": replay = Path.GetFullPath(value); break;
            case "--simulate-faults":
                faults = Enum.TryParse(value, ignoreCase: true, out TapeFaults parsed)
                    ? parsed
                    : throw new FormatException($"Unknown fault in {value}");
                break;
            case "--video": source = source with { VideoDevice = value }; break;
            case "--sound": source = source with { AudioDevice = value }; break;
            case "--pixel-format": source = source with { PixelFormat = value }; break;
            case "--socket": source = source with { Socket = int.Parse(value, CultureInfo.InvariantCulture) }; break;
            case "--live": liveName = value; break;
            case "--convert": recording = Path.GetFullPath(value); break;
            case "--check": master = Path.GetFullPath(value); break;
            case "--backup": backup = Path.GetFullPath(value); break;
            case "--copies": copies = Enum.Parse<ViewingCopies>(value, ignoreCase: true); break;
            case "--extras": extras = Enum.Parse<Extras>(value, ignoreCase: true); break;
            case "--encoding": encoding = EncodingOptions.FromJson(value); break;
            case "--movie-minutes": movieMinutes = int.Parse(value, CultureInfo.InvariantCulture); break;
            case "--movie-from": movieStart = TimeSpan.Parse(value, CultureInfo.InvariantCulture); break;
            case "--retry": retry = bool.Parse(value); break;
            case "--replace": replace = bool.Parse(value); break;
            case "--nvidia": useNvidia = bool.Parse(value); break;
            case "--tape-id": tapeId = long.Parse(value, CultureInfo.InvariantCulture); break;
            case "--status": status = Path.GetFullPath(value); break;
            default: throw new FormatException($"Unknown option {args[i]}");
        }
    }

    output ??= master ?? throw new FormatException("--output is required");
}
catch (Exception problem) when (problem is FormatException or ArgumentException)
{
    Console.Error.WriteLine(problem.Message);
    Console.Error.WriteLine(
        "Usage: tapewright-recorder --output tape.mkv [--ffmpeg path] [--stop-after-blank-seconds 180] " +
        "[--max-minutes 300] [--live name] [--simulate-seconds 10] [--replay tape.mkv] " +
        "[--simulate-faults MissingFrames,RepeatedFrames,SoundGap,SoundDrift] [--video name] [--sound name] [--pixel-format yuyv422] [--socket pin]\n" +
        "   or: tapewright-recorder --convert tape.mkv --output \"folder/The Movie (1994)\" [--copies WholeTape,MovieOnly] " +
        "[--movie-minutes 88] [--movie-from 00:11:00 [--replace true]] [--extras All|None|Master,TrimEnds,CheckTiming,CleanUp,Crop,Film,Upscale] [--nvidia false] [--encoding json] [--status file.json] [--ffmpeg path]\n" +
        "   or: tapewright-recorder --check master.mkv [--status file.json] [--ffmpeg path]\n" +
        "   or: tapewright-recorder --backup master.mkv --output folder [--status file.json]");
    return 2;
}

if (master is not null)
{
    return await RunAsync((converter, cancel) => converter.CheckAgainAsync(master, status, tapeId, cancel));
}

if (backup is not null)
{
    return await RunAsync((_, cancel) => new MasterBackup(line => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {line}")).RunAsync(backup, output, status, tapeId, cancel));
}

if (recording is not null)
{
    return await RunAsync((converter, cancel) => converter.ConvertAsync(
        new ConversionRequest(recording, Path.GetDirectoryName(output)!, Path.GetFileName(output)!)
        {
            Copies = copies,
            Extras = extras,
            Encoding = encoding,
            MovieMinutes = movieMinutes,
            MovieStart = movieStart,
            Replace = replace,
            IsRetry = retry,
            UseNvidia = useNvidia,
            TapeId = tapeId,
            StatusFile = status,
        },
        cancel));
}

string timingLog = Path.ChangeExtension(output, ".frames.txt");
if (File.Exists(output) || File.Exists(timingLog))
{
    Console.Error.WriteLine("That recording already exists. Nothing was changed.");
    return 2;
}

bool isSimulated = simulateSeconds > 0 || replay is not null;

// Two recorders sharing the card would spoil both recordings.
using IDisposable? card = isSimulated ? null : CaptureCard.Take();
if (!isSimulated && card is null)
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
IReadOnlyList<string> input = replay is not null ? SimulatedTape.Replay(replay) : simulateSeconds > 0
    ? SimulatedTape.Input(simulateSeconds, faults)
    : FfmpegCaptureArguments.CardInput(source);
bool stopping = false;
string stopReason = "the recording ended unexpectedly";
using var recorder = new Process { StartInfo = start };
await using LiveView? live = liveName is null ? null : new LiveView(liveName, () => Stop("stopped by you"));
string? cardSettings = isSimulated ? null : CaptureDevices.Ask(source.VideoDevice)?.Describe();
if (cardSettings is not null)
{
    Console.WriteLine($"Card: {cardSettings}");
}

foreach (string argument in FfmpegCaptureArguments.Build(
    input, output, timingLog, live?.PictureAddress, live?.SoundAddress, cardSettings, encoding.Recording))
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

var tape = new EndOfTapeDetector(flatSeconds > 0 ? TimeSpan.FromSeconds(flatSeconds) : TimeSpan.MaxValue);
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

// A card that is unplugged can leave ffmpeg waiting for ever, and then this loop would wait too.
long lastPicture = Stopwatch.GetTimestamp();
using var watchdog = new Timer(_ =>
{
    TimeSpan waited = Stopwatch.GetElapsedTime(Volatile.Read(ref lastPicture));
    if (waited > longestWait)
    {
        Stop("the capture card stopped sending pictures");
        if (waited > longestWait * 2)
        {
            recorder.Kill(); // What was recorded so far still plays.
        }
    }
});
watchdog.Change(1000, 1000);
for (int n = 0; pictures.ReadAtLeast(picture, picture.Length, throwOnEndOfStream: false) == picture.Length; n++)
{
    Volatile.Write(ref lastPicture, Stopwatch.GetTimestamp());
    TimeSpan time = TimeSpan.FromSeconds((double)n / MonitorPicture.PerSecond);
    if (tape.Update(time, MonitorPicture.IsFlat(picture)))
    {
        Stop("end of tape");
    }
    else if (maxMinutes > 0 && time.TotalMinutes >= maxMinutes)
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

await watchdog.DisposeAsync();
recorder.WaitForExit();
foreach (string line in log.ReadNew())
{
    timing.Add(line);
}

timing.Finish();
live?.Publish(Status(stopReason));
try
{
    // The app reads this to tell a whole tape from a part of one.
    File.WriteAllText(Path.ChangeExtension(output, ".end.txt"), stopReason switch
    {
        "end of tape" => "tape",
        "stopped by you" => "you",
        "time limit reached" => "limit",
        "disk almost full" => "disk",
        "the capture card stopped sending pictures" => "card",
        _ => "unexpected",
    });
}
catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Could not note how the recording ended. {problem.Message}");
}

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

async Task<int> RunAsync(Func<TapeConverter, CancellationToken, Task> work)
{
    ChildPrograms.EndWithThisOne();
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cancel.Cancel();
    };
    try
    {
        using var awake = new SleepBlocker();
        var converter = new TapeConverter(ffmpeg, line => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {line}"), Upscaler.IsIncluded ? (w, h) => new Upscaler(w, h) : null);
        await work(converter, cancel.Token);
        return 0;
    }
    catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or OperationCanceledException)
    {
        Console.Error.WriteLine(problem.Message);
        return 1;
    }
}
