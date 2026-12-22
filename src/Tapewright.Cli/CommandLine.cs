using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Tapewright.App;
using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.App.Live;
using Tapewright.App.Watching;
using Tapewright.Core;
using Tapewright.Core.Conversion;
using Tapewright.Library;

namespace Tapewright.Cli;

/// <summary>Does what the command line asks.</summary>
internal sealed class CommandLine : IDisposable
{
    private const int Fine = 0, Failed = 1, Mistake = 2, Busy = 3;

    private static readonly string[] GoodEndings = ["end of tape", "stopped by you", "time limit reached"];

    private readonly Options _options;
    private readonly Screen _screen;
    private readonly string _home, _live;
    private readonly CancellationToken _stop;
    private readonly SettingsViewModel _settings;
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private LibraryViewModel? _library;

    private CommandLine(Options options, Screen screen, CancellationToken stop)
    {
        (_options, _screen, _stop) = (options, screen, stop);
        _home = options.Text("--home") ?? AppSettings.Home;
        _live = options.Text("--live") ?? LiveFeed.DefaultName;
        if (options.Text("--home") is null)
        {
            App.App.BringAlong(AppSettings.Cache, AppSettings.Home);
        }

        _settings = new SettingsViewModel(Path.Combine(_home, "settings.json"));
    }

    private LibraryViewModel Library => _library ??= new LibraryViewModel(
        _options.Text("--library") ?? Path.Combine(_home, "library.db"), Path.Combine(AppContext.BaseDirectory, "movies.db"))
    {
        Settings = _settings,
    };

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter errors, bool isLive, CancellationToken stop)
    {
        RecorderLauncher.IsApart = true;
        var screen = new Screen(args.Contains("--json"), output, errors, isLive);
        try
        {
            Options options = Options.Parse(args);
            if (options.Command == "help" || options.Has("--help"))
            {
                output.WriteLine(Help.Text);
                return Fine;
            }

            using var line = new CommandLine(options, screen, stop);
            return await line.RunAsync();
        }
        catch (UsageException problem)
        {
            screen.Complain(problem.Message);
            screen.Complain("\"tapewright-cli help\" lists everything.");
            return Mistake;
        }
        catch (RecordingProblem problem)
        {
            screen.Complain(problem.Message);
            screen.Complain(problem.Reason switch
            {
                RecordingProblem.NoSpace => "Use --folder to save somewhere else this time, or --max-minutes if the tape is short.",
                RecordingProblem.AlreadyRecording => "\"tapewright-cli status\" shows how far it is.",
                _ => "\"tapewright-cli devices\" lists what is connected.",
            });
            screen.Result(new { problem = problem.Message, reason = problem.Reason });
            return problem.Reason == RecordingProblem.AlreadyRecording ? Busy : Failed;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception or TimeoutException or SqliteException)
        {
            screen.Complain(problem.Message);
            screen.Result(new { problem = problem.Message });
            return Failed;
        }
    }

    public void Dispose()
    {
        _library?.Dispose();
        _http.Dispose();
    }

    /// <summary>Finds a tape by its number or title. A year after the title tells films with the same title apart.</summary>
    internal static Tape Find(IReadOnlyList<Tape> tapes, string wanted)
    {
        if (long.TryParse(wanted, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && tapes.FirstOrDefault(t => t.Id == id) is { } numbered)
        {
            return numbered;
        }

        (string title, int? year) = FilmCatalogue.SplitYear(wanted);
        Tape[] found = [.. tapes.Where(t => Same(t, wanted.Trim()) || (Same(t, title) && (year is null || t.Year == year)))];
        if (found.Length == 0)
        {
            found = [.. tapes.Where(t => t.Title.Contains(title, StringComparison.CurrentCultureIgnoreCase) && (year is null || t.Year == year))];
        }

        return found.Length switch
        {
            1 => found[0],
            0 => throw new UsageException($"No tape in your library matches \"{wanted}\". \"tapewright-cli add\" adds one, and --name records without one."),
            _ => throw new UsageException($"More than one tape matches \"{wanted}\". Use its number: {string.Join(", ", found.Take(10).Select(t => $"{t.Id} for {Name(t)}"))}."),
        };

        static bool Same(Tape tape, string title) => tape.Title.Equals(title, StringComparison.CurrentCultureIgnoreCase);
    }

    private static string Name(Tape tape) => tape.Year is { } year ? $"{tape.Title} ({year})" : tape.Title;

    private static string Time(TimeSpan time) => time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);

    private static string Describe(RecorderStatus s) =>
        $"{Time(s.Position)}  {(s.PictureSeen ? "recording" : "waiting for the tape")}, {s.MissingFrames} missing frames, {s.SoundGaps} sound gaps, {s.FreeBytes / 1e9:0} GB free";

    private static string Describe(JobItem job) => job.IsWorking ? $"{job.Percent:0}%, {job.Summary}" : job.Summary;

    private static string Existing(string file) => File.Exists(file) ? Path.GetFullPath(file) : throw new UsageException($"There is no file {file}.");

    private Task<int> RunAsync() => _options.Command switch
    {
        "record" => RecordAsync(),
        "stop" => StopAsync(),
        "status" => StatusAsync(),
        "convert" => ConvertAsync(),
        "check" => CheckAsync(),
        "tapes" => Task.FromResult(ListTapes()),
        "recordings" => Task.FromResult(ListRecordings()),
        "add" => Task.FromResult(AddTape()),
        "devices" => DevicesAsync(),
        "setup" => SetUpAsync(),
        _ => Task.FromResult(ShowVersion()),
    };

    private async Task<int> RecordAsync()
    {
        int simulated = _options.Number("--simulate", 1) ?? 0;
        int? maxMinutes = _options.Number("--max-minutes", 1), socket = _options.Number("--socket", 0);
        UseFolder();
        _settings.UseOnce(now => now with
        {
            MakeFiles = now.MakeFiles && !_options.Has("--record-only"),
            Watch = now.Watch with
            {
                Source = now.Watch.Source with
                {
                    Video = _options.Text("--video") ?? now.Watch.Source.Video,
                    Sound = _options.Text("--sound") ?? now.Watch.Source.Sound,
                    Socket = socket ?? now.Watch.Source.Socket,
                },
            },
        });
        Tape? tape = ChosenTape();
        string? name = ChosenName();
        if (LiveClient.IsRunning(_live))
        {
            throw new RecordingProblem(RecordingProblem.AlreadyRecording, null, "A recording is already running.");
        }

        if (!await FindFfmpegAsync())
        {
            return Failed;
        }

        var conversions = new ConversionsViewModel(_home, _settings, Library);
        JobItem[] before = [.. conversions.Jobs];
        bool stopsByItself = !_options.Has("--until-stopped") && _settings.Current.StopAtEnd;
        NewRecording recording = await NewRecording.StartAsync(conversions, tape, name, _live, stopsByItself, maxMinutes, simulated);
        using Process recorder = recording.Recorder;
        JobItem? job = conversions.Jobs.Except(before).FirstOrDefault();
        _screen.Say($"Recording to {recording.Path}");
        if (conversions.Problem is { } problem)
        {
            _screen.Complain(problem);
        }

        if (_options.Has("--detach"))
        {
            _screen.Say("It goes on by itself. Press Play on the VCR. \"tapewright-cli stop\" stops it.");
            _screen.Result(new { recording = recording.Path, isRecording = true });
            return Fine;
        }

        _screen.Say($"Press Play on the VCR. {(stopsByItself ? "Recording stops by itself when the tape ends." : "Recording goes on until you stop it.")} Ctrl+C stops it now.");
        RecorderStatus? last = await FollowAsync(recorder, _stop);
        await recorder.WaitForExitAsync(CancellationToken.None);
        bool isComplete = recorder.ExitCode == 0 && GoodEndings.Contains(last?.Finished);
        _screen.Say($"{(isComplete ? "Finished" : "The recording ended early")}: {last?.Finished ?? "the recorder stopped unexpectedly"}.");
        if (last is not null)
        {
            _screen.Say($"{Time(last.Position)} recorded, {last.Frames.ToString("N0", CultureInfo.CurrentCulture)} frames. {last.MissingFrames} missing frames, {last.SoundGaps} gaps in the sound.");
        }

        // Ctrl+C was for the recording. What there is still becomes files.
        bool isMade = job is null || _options.Has("--no-wait") || await FinishAsync(conversions, job, _stop.IsCancellationRequested ? CancellationToken.None : _stop);
        _screen.Result(new
        {
            recording = recording.Path,
            isComplete,
            ended = last?.Finished,
            length = last?.Position,
            frames = last?.Frames,
            missingFrames = last?.MissingFrames,
            soundGaps = last?.SoundGaps,
            files = job?.Status?.Files ?? [],
            filesFinished = job is null ? (bool?)null : job.Status?.Finished == true,
            problem = conversions.Problem ?? job?.Status?.Problem,
        });
        return isComplete && isMade && conversions.Problem is null ? Fine : Failed;
    }

    /// <summary>Shows a recording until it ends. Returns the last that was heard of it, if anything.</summary>
    private async Task<RecorderStatus?> FollowAsync(Process? recorder, CancellationToken stop)
    {
        RecorderStatus? last = null;
        await using var client = new LiveClient(_live);
        client.StatusReceived += s => Volatile.Write(ref last, s);
        client.StartStatus();
        bool isAsked = false;
        for (int quiet = 0; Volatile.Read(ref last)?.Finished is null && quiet < 8;)
        {
            if (stop.IsCancellationRequested && !isAsked)
            {
                _screen.Say("Stopping...");
                try
                {
                    await client.RequestStopAsync();
                    isAsked = true;
                }
                catch (Exception problem) when (problem is IOException or TimeoutException)
                {
                    // It is busy with someone else, or has just ended. Ask again.
                }
            }

            await Task.Delay(250, CancellationToken.None);
            quiet = recorder?.HasExited ?? !LiveClient.IsRunning(_live) ? quiet + 1 : 0; // Its last words may still be on their way.
            if (Volatile.Read(ref last) is { Finished: null } now)
            {
                _screen.Progress(Describe(now));
            }
        }

        return Volatile.Read(ref last);
    }

    private async Task<int> StopAsync()
    {
        if (!LiveClient.IsRunning(_live))
        {
            _screen.Complain("Nothing is being recorded.");
            _screen.Result(new { wasRecording = false });
            return Failed;
        }

        RecorderStatus? last = await FollowAsync(null, new CancellationToken(true));
        _screen.Say($"Stopped{(last is null ? string.Empty : $" at {Time(last.Position)}")}. Everything up to there is saved.");
        _screen.Result(new { wasRecording = true, length = last?.Position, frames = last?.Frames, missingFrames = last?.MissingFrames });
        return Fine;
    }

    private async Task<int> StatusAsync()
    {
        RecorderStatus? now = null;
        bool isRecording = LiveClient.IsRunning(_live);
        if (isRecording)
        {
            await using var client = new LiveClient(_live);
            client.StatusReceived += s => Volatile.Write(ref now, s);
            client.StartStatus();
            for (int i = 0; i < 30 && Volatile.Read(ref now) is null; i++)
            {
                await Task.Delay(100, CancellationToken.None);
            }
        }

        _screen.Say(now is not null ? Describe(now) : isRecording ? "Recording." : "Nothing is being recorded.");

        // Only reads, so that the window still hears about work that ends.
        string folder = Path.Combine(_home, "conversions");
        var jobs = new List<JobItem>();
        foreach (string path in Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.json").Order() : Enumerable.Empty<string>())
        {
            if (ConversionStatus.Read(path) is { } status)
            {
                var job = new JobItem(path);
                job.Show(status, DateTimeOffset.UtcNow);
                jobs.Add(job);
                _screen.Say($"{job.Title}: {Describe(job)}");
            }
        }

        _screen.Result(new
        {
            isRecording,
            recording = now is null ? null : new { length = now.Position, now.PictureSeen, now.Frames, now.MissingFrames, now.SoundGaps, now.FileBytes, now.FreeBytes },
            conversions = jobs.Select(j => new
            {
                j.Title,
                j.IsWorking,
                percent = Math.Round(j.Percent),
                j.Status!.Finished,
                j.Status.Files,
                problem = j.HasProblem ? j.Summary : null,
            }),
        });
        return Fine;
    }

    private async Task<int> ConvertAsync()
    {
        string recording = Existing(_options.Word!);
        UseFolder();
        Tape? tape = ChosenTape();
        string? name = ChosenName();
        if (!await FindFfmpegAsync())
        {
            return Failed;
        }

        tape ??= name is null ? Library.FindFor(Path.GetFileNameWithoutExtension(recording)) : null;
        return await WorkAsync(conversions => conversions.Convert(recording, tape, name));
    }

    private async Task<int> CheckAsync()
    {
        string master = Existing(_options.Word!);
        return await FindFfmpegAsync()
            ? await WorkAsync(conversions => conversions.CheckMaster(master, Path.GetFileNameWithoutExtension(master).Split(" {")[0]))
            : Failed;
    }

    private async Task<int> WorkAsync(Action<ConversionsViewModel> start)
    {
        var conversions = new ConversionsViewModel(_home, _settings, Library);
        JobItem[] before = [.. conversions.Jobs];
        start(conversions);
        JobItem job = conversions.Jobs.Except(before).FirstOrDefault() ?? throw new InvalidOperationException(conversions.Problem ?? "It could not be started.");
        bool isFine = true;
        if (_options.Has("--no-wait"))
        {
            _screen.Say("It goes on by itself. \"tapewright-cli status\" shows how far it is.");
        }
        else
        {
            isFine = await FinishAsync(conversions, job, _stop);
        }

        _screen.Result(new { finished = job.Status?.Finished == true, files = job.Status?.Files ?? [], problem = job.HasProblem ? job.Summary : null });
        return isFine ? Fine : Failed;
    }

    /// <summary>Waits until the files are made, and backed up if the user has that on. Returns whether all went well.</summary>
    private async Task<bool> FinishAsync(ConversionsViewModel conversions, JobItem job, CancellationToken stop)
    {
        for (JobItem? now = job; now is not null;)
        {
            long began = Stopwatch.GetTimestamp();
            while (now.IsWorking)
            {
                if (stop.IsCancellationRequested)
                {
                    _screen.Say("The files go on being made. \"tapewright-cli status\" shows how far they are.");
                    return false;
                }

                if (now.Status is null && Stopwatch.GetElapsedTime(began) > TimeSpan.FromMinutes(1))
                {
                    _screen.Complain("The converter did not start.");
                    return false;
                }

                await Task.Delay(500, CancellationToken.None);
                conversions.Update();
                _screen.Progress($"{now.Title}: {Describe(now)}");
            }

            if (now.HasProblem)
            {
                _screen.Complain(now.Summary);
                return false;
            }

            _screen.Say($"{now.Title}: {now.Summary}");
            foreach (string line in now.Status!.Files.Concat(now.Report?.Findings.Split('\n') ?? []))
            {
                _screen.Say($"  {line}");
            }

            now = now == job && _settings.BackupFolder is not null ? conversions.Jobs.FirstOrDefault(j => j.IsWorking && j.Title == $"{job.Title}, backup") : null;
        }

        return true;
    }

    private int ListTapes()
    {
        _ = new ConversionsViewModel(_home, _settings, Library); // Marks tapes whose files were finished while nothing was open.
        foreach (TapeItem item in Library.Everything)
        {
            _screen.Say($"{item.Tape.Id,5}  {Name(item.Tape)}  {item.State}");
        }

        if (Library.Everything.Count == 0)
        {
            _screen.Say("There are no tapes in your library yet. \"tapewright-cli add\" adds one.");
        }

        _screen.Result(Library.Everything.Select(t => t.Tape));
        return Fine;
    }

    private int ListRecordings()
    {
        var recordings = new ConversionsViewModel(_home, _settings, Library);
        foreach (RecordingEntry entry in recordings.Entries)
        {
            _screen.Say(entry.Title);
            _screen.Say($"    {entry.Facts}");
            _screen.Say($"    {entry.FilmText}, {entry.WholeText.ToLowerInvariant()}{(entry.Made.Any() ? $", {entry.Made.Count()} files made" : string.Empty)}");
            _screen.Say($"    {entry.Path}");
        }

        if (recordings.Entries.Count == 0)
        {
            _screen.Say($"There are no recordings in {recordings.Folder} yet.");
        }

        _screen.Result(recordings.Entries.Select(e => new
        {
            e.Path,
            e.Title,
            e.Recorded,
            Seconds = e.Length?.TotalSeconds,
            TapeId = e.Film?.Id,
            e.IsWhole,
            RecordingExists = e.Exists,
            e.IsBeingRecorded,
            Files = e.Made,
        }));
        return Fine;
    }

    private int AddTape()
    {
        Tape tape = Library.Add(_options.Word!);
        _screen.Say($"Added {Name(tape)} as number {tape.Id}.{(FilmCatalogue.SplitYear(_options.Word!).Year is null ? " Add the year next time if you meant another film." : string.Empty)}");
        _screen.Result(tape);
        return Fine;
    }

    private async Task<int> DevicesAsync()
    {
        (IReadOnlyList<CaptureDevice> videos, IReadOnlyList<CaptureDevice> sounds) = (CaptureDevices.Video(), CaptureDevices.Sound());
        var cards = new List<object>();
        foreach (CaptureDevice video in videos)
        {
            bool? hasSignal = CaptureDevices.Ask(video.Id)?.HasSignal;
            _screen.Say($"Video   {video.Name}{hasSignal switch { true => ", signal found", false => ", no signal", null => string.Empty }}");
            _screen.Say($"        --video \"{video.Id}\"");
            cards.Add(new { video.Id, video.Name, hasSignal });
        }

        foreach (CaptureDevice sound in sounds)
        {
            _screen.Say($"Sound   {sound.Name}");
            _screen.Say($"        --sound \"{sound.Id}\"");
        }

        // Asking for the sockets opens the card, which must be left alone while it is in use.
        IReadOnlyList<CardSocket> sockets = [];
        if (!CaptureCard.IsSpokenFor && !CaptureCard.IsWatched && RecorderLauncher.Ffmpeg.Find() is not null)
        {
            try
            {
                sockets = (await CaptureSources.FindAsync(_settings.Watch.Source)).Modes.Sockets;
            }
            catch (InvalidOperationException problem)
            {
                _screen.Say(problem.Message);
            }
        }

        foreach (CardSocket socket in sockets)
        {
            _screen.Say($"Socket  {socket.Name}  --socket {socket.Pin}");
        }

        _screen.Result(new { video = cards, sound = sounds.Select(s => new { s.Id, s.Name }), sockets = sockets.Select(s => new { s.Pin, s.Name }) });
        return Fine;
    }

    private async Task<int> SetUpAsync()
    {
        SetupViewModel setup = NewSetup();
        await setup.StartAsync();
        if (setup.IsNeeded && _options.Has("--download"))
        {
            _screen.Say($"Downloading FFmpeg from GitHub ({FfmpegPackage.Recommended.Megabytes} MB)...");
            await setup.DownloadCommand.ExecuteAsync(null);
        }

        _screen.Say(setup.IsNeeded ? setup.Text : setup.InUse);
        _screen.Result(new { isReady = !setup.IsNeeded, program = RecorderLauncher.Ffmpeg.Find() });
        return setup.IsNeeded ? Failed : Fine;
    }

    private int ShowVersion()
    {
        _screen.Say($"Tapewright {AppInfo.Version}");
        _screen.Result(new { version = AppInfo.Version });
        return Fine;
    }

    private SetupViewModel NewSetup() => new(RecorderLauncher.Ffmpeg, _http, FfmpegPackage.Recommended);

    private async Task<bool> FindFfmpegAsync()
    {
        SetupViewModel setup = NewSetup();
        await setup.StartAsync();
        if (setup.IsNeeded)
        {
            _screen.Complain($"{setup.Text} \"tapewright-cli setup --download\" does that.");
            _screen.Result(new { problem = setup.Text });
        }

        return !setup.IsNeeded;
    }

    private void UseFolder()
    {
        if (_options.Text("--folder") is { } folder)
        {
            _settings.UseOnce(now => now with { Folder = Path.GetFullPath(folder) });
        }
    }

    private Tape? ChosenTape() => _options.Text("--tape") is { } wanted ? Find([.. Library.Everything.Select(t => t.Tape)], wanted) : null;

    // Leaves out what a file name cannot have, the same way as for a tape.
    private string? ChosenName() => _options.Text("--name") is not { } name ? null
        : new Tape(0, name).PlexName is { Length: > 0 } clean ? clean
        : throw new UsageException($"\"{name}\" cannot be the name of a file.");
}
