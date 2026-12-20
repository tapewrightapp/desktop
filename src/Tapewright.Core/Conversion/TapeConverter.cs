using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Tapewright.Core.Conversion;

/// <summary>Which viewing copies to make.</summary>
[Flags]
public enum ViewingCopies
{
    None = 0,

    /// <summary>The whole tape without its blank ends, with chapter marks for the previews and the movie.</summary>
    WholeTape = 1,

    /// <summary>Only the movie. Needs its length.</summary>
    MovieOnly = 2,
}

/// <summary>What to make from a recording.</summary>
/// <param name="Recording">The recording. It is only read, and may still be being made.</param>
/// <param name="Folder">
/// Where the finished files go. Copies and masters get folders of their own, so that Plex can be shown only
/// the copies.
/// </param>
/// <param name="Name">Their name, without an extension.</param>
public sealed record ConversionRequest(string Recording, string Folder, string Name)
{
    /// <summary>The folder with one folder for each movie, for Plex.</summary>
    public const string PlexFolder = "Plex";

    /// <summary>The folder with the lossless masters.</summary>
    public const string MastersFolder = "Masters";

    public ViewingCopies Copies { get; init; } = ViewingCopies.WholeTape;

    public Extras Extras { get; init; } = Extras.All;

    /// <summary>Gets the codecs and how they are tuned.</summary>
    public EncodingOptions Encoding { get; init; } = new();

    /// <summary>Gets how long the movie runs, for finding where it starts.</summary>
    public int? MovieMinutes { get; init; }

    /// <summary>Gets where the movie starts, if the user has said so.</summary>
    public TimeSpan? MovieStart { get; init; }

    /// <summary>Gets a value indicating whether finished copies may be replaced, to move where the movie starts. The master is never touched.</summary>
    public bool Replace { get; init; }

    /// <summary>Gets a value indicating whether an earlier attempt was cut short. What it finished is made again and replaced.</summary>
    public bool IsRetry { get; init; }

    /// <summary>Gets a value indicating whether an NVIDIA card may be used.</summary>
    public bool UseNvidia { get; init; } = true;

    /// <summary>Gets the tape's number in the library, for the app.</summary>
    public long? TapeId { get; init; }

    /// <summary>Gets a file to keep telling how far the work is.</summary>
    public string? StatusFile { get; init; }
}

/// <summary>
/// Makes the lossless master and the viewing copies of a tape, and checks them. Works while the tape is
/// still being recorded, or as fast as the computer can from a finished recording.
/// </summary>
/// <remarks>A file gets its final name only after it has passed every check. Nothing is ever replaced.</remarks>
/// <param name="ffmpegProgram">Where ffmpeg is.</param>
/// <param name="say">Told what happens.</param>
/// <param name="upscaler">Gets an upscaler for pictures of this width and height. It may throw if this computer cannot.</param>
public sealed class TapeConverter(string ffmpegProgram, Action<string>? say = null, Func<int, int, IUpscaler>? upscaler = null)
{
    // More of these at once is no faster, and older cards allow no more.
    private const int PiecesAtOnce = EncoderSeats.Most;

    // Places to start each piece early, so that cleaning up noise has settled before its first frame.
    private const int WarmUp = 10;

    // Half a minute of tape, about 200 MB.
    private const int PieceInMemory = 900;

    /// <summary>Makes everything that was asked for.</summary>
    /// <exception cref="InvalidDataException">A file failed its check, or ffmpeg reported a problem.</exception>
    public async Task ConvertAsync(ConversionRequest request, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        string master = Path.Combine(request.Folder, ConversionRequest.MastersFolder, request.Name + ".mkv");
        string plex = Path.Combine(request.Folder, ConversionRequest.PlexFolder, request.Name);
        string whole = Path.Combine(plex, request.Name
            + (request.Copies == (ViewingCopies.WholeTape | ViewingCopies.MovieOnly) ? " {edition-With Previews}" : string.Empty) + request.Encoding.Extension);
        string movie = Path.Combine(plex, request.Name + request.Encoding.Extension);
        string large = Path.Combine(plex, request.Name + " {edition-Upscaled}" + request.Encoding.Extension);
        if (request.Copies == ViewingCopies.None && !request.Extras.HasFlag(Extras.Master))
        {
            throw new InvalidDataException("There is nothing to make. Choose a master or a copy.");
        }

        if (request.Replace)
        {
            await MoveStartAsync(request, master, whole, movie, large, cancel);
            return;
        }

        // A file older than the recording cannot come from an earlier attempt, so it is never replaced.
        DateTime since = request.IsRetry ? File.GetCreationTimeUtc(request.Recording) : DateTime.MaxValue;
        if (new[] { master, whole, movie, large }.FirstOrDefault(f => File.Exists(f) && File.GetLastWriteTimeUtc(f) < since) is { } existing)
        {
            throw new IOException($"{existing} already exists. Nothing was changed.");
        }

        // The recorder may have been started only a moment ago.
        for (int i = 0; i < 60 && !File.Exists(request.Recording) && request.TapeId is not null; i++)
        {
            await Task.Delay(500, cancel);
        }

        if (!File.Exists(request.Recording))
        {
            throw new FileNotFoundException("The recording was not found.", request.Recording);
        }

        await using var progress = new ConversionProgress(request.Name, request.TapeId, request.StatusFile, say);
        await WorkAsync(request, progress, (job, _) => job.RunAsync(master, whole, movie, large), cancel);
    }

    // Finished copies are cut again if they hold the new start. Otherwise they are made again from the tape.
    private async Task MoveStartAsync(ConversionRequest request, string master, string whole, string movie, string large, CancellationToken cancel)
    {
        ConversionStatus? before = request.StatusFile is { } file ? ConversionStatus.Read(file) : null;
        TapeReport? report = before?.Report ?? TapeReport.Read(TapeReport.PathFor(master));
        if (request.MovieStart is not { } start || report is not { Contents: { } contents, Starts: { } byName })
        {
            throw new InvalidDataException("These copies were made before Tapewright could move the start of a movie. Convert the tape again instead.");
        }

        if (start < contents.Start || start >= contents.End)
        {
            throw new InvalidDataException($"The movie must start between {contents.Start:h\\:mm\\:ss} and {contents.End:h\\:mm\\:ss}.");
        }

        await using var progress = new ConversionProgress(request.Name, request.TapeId, request.StatusFile, say) { Report = report };
        foreach (string old in before?.Files ?? [])
        {
            progress.AddFile(old);
        }

        Dictionary<string, TimeSpan> starts = new[] { whole, movie, large }.Distinct()
            .Where(p => File.Exists(p) && byName.ContainsKey(Path.GetFileName(p))).ToDictionary(p => p, p => byName[Path.GetFileName(p)]);
        if (StartCorrection.Plan(request.Copies, start, starts, whole, movie, large) is { } targets)
        {
            await WorkAsync(
                request,
                progress,
                (_, work) => progress.Add("Move the start of the movie").RunAsync(async () =>
                {
                    var made = await new StartCorrection(new Ffmpeg(ffmpegProgram, progress.Log), work, cancel).ApplyAsync(targets, start, contents.End, starts);
                    string checks = report.Copies.Values.FirstOrDefault() ?? "not checked";
                    foreach (string path in made.Keys)
                    {
                        progress.AddFile(path);
                    }

                    progress.Report = report with
                    {
                        Contents = contents with { Movie = start },
                        Starts = byName.Concat(made.Select(m => KeyValuePair.Create(Path.GetFileName(m.Key), m.Value))).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Last().Value),
                        Copies = report.Copies.Concat(made.Keys.Select(Path.GetFileName).Where(n => !report.Copies.ContainsKey(n!)).Select(n => KeyValuePair.Create(n!, checks))).ToDictionary(),
                    };
                    if (File.Exists(TapeReport.PathFor(master)))
                    {
                        await File.WriteAllTextAsync(TapeReport.PathFor(master), progress.Report.ToJson(), cancel);
                    }

                    return $"movie from {start:h\\:mm\\:ss}, with every frame and all audio unchanged";
                }),
                cancel);
            return;
        }

        string source = new[] { request.Recording, master }.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("The copies do not have that part of the tape, and the recording and the master are gone.");
        progress.Log("The copies do not have that part of the tape, so they are being made again.");
        ConversionRequest again = request with
        {
            Recording = source,
            Extras = request.Extras & ~Extras.Master & ~(File.Exists(large) ? Extras.None : Extras.Upscale),
        };
        await WorkAsync(again, progress, (job, _) => job.RunAsync(master, whole, movie, large), cancel);
    }

    private async Task WorkAsync(ConversionRequest request, ConversionProgress progress, Func<Job, string, Task> run, CancellationToken cancel)
    {
        string work = Path.Combine(request.Folder, request.Name + ".making");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true); // Left by an attempt that was cut short.
        }

        Directory.CreateDirectory(work);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        progress.StopRequested += stop.Cancel;
        var job = new Job(ffmpegProgram, request, progress, work, upscaler, stop.Token);
        try
        {
            await run(job, work);
            progress.Finish(null);
        }
        catch (Exception problem)
        {
            await stop.CancelAsync();
            await job.EndAsync();
            progress.Finish(problem is OperationCanceledException ? "Stopped. Nothing unfinished was kept." : problem.Message);
            throw;
        }
        finally
        {
            await DeleteAsync(work);
        }
    }

    /// <summary>Plays a master from start to end, and compares it with the report made when it was new.</summary>
    /// <exception cref="InvalidDataException">The master has changed, is damaged, or has no report.</exception>
    public async Task CheckAgainAsync(string master, string? statusFile, long? tapeId = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(master);

        await using var progress = new ConversionProgress(Path.GetFileNameWithoutExtension(master) + " {check}", tapeId, statusFile, say);
        string work = Directory.CreateTempSubdirectory("tapewright-check-").FullName;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        progress.StopRequested += stop.Cancel;
        try
        {
            ConversionStep step = progress.Add("Compare every frame with the day it was made");
            TapeReport report = TapeReport.Read(TapeReport.PathFor(master))
                ?? throw new InvalidDataException("This master has no report to compare it with.");
            progress.Length = TimeSpan.FromSeconds(report.Frames / FrameGrid.FramesPerSecond);
            await step.RunAsync(async () =>
            {
                string pictures = Path.Combine(work, "pictures.txt"), sound = Path.Combine(work, "sound.txt");
                await new Ffmpeg(ffmpegProgram, progress.Log).RunAsync(
                    "Checking the master", ["-i", master, .. MasterFile.Hashes(pictures, sound)], step.Report, idle: CaptureCard.IsInUse, cancel: stop.Token);
                return TapeReport.FingerprintOf(pictures, sound) == report.Fingerprint
                    ? $"all {report.Frames:N0} frames and the sound are unchanged"
                    : throw new InvalidDataException("This master is not the same as when it was made. Make it again from the recording, or restore a backup.");
            });
            progress.Finish(null);
        }
        catch (Exception problem)
        {
            progress.Finish(problem is OperationCanceledException ? "Stopped." : problem.Message);
            throw;
        }
        finally
        {
            await DeleteAsync(work);
        }
    }

    // A program that was just stopped can hold on to its files for a moment.
    private static async Task DeleteAsync(string folder)
    {
        for (int i = 0; i < 20 && Directory.Exists(folder); i++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(250);
            }
        }
    }

    private static string Seconds(double time) => time.ToString("0.######", CultureInfo.InvariantCulture);

    private sealed class Job(string ffmpeg, ConversionRequest request, ConversionProgress progress, string work, Func<int, int, IUpscaler>? upscaler, CancellationToken cancel)
    {
        private const string SteadySound = "aresample=async=1000:first_pts=0";

        private readonly bool _live = GrowingFile.IsBeingWritten(request.Recording);
        private readonly bool _gentle = CaptureCard.IsInUse || GrowingFile.IsBeingWritten(request.Recording);
        private readonly Ffmpeg _ffmpeg = new(ffmpeg, progress.Log);
        private readonly Dictionary<string, string> _copies = [];
        private readonly Dictionary<string, TimeSpan> _starts = [];
        private TimeSpan _cutAt;
        private List<Task> _tasks = [];
        private Extras _extras = request.Extras;
        private bool _nvidia, _hasSvt;

        private EncodingOptions Encoding => request.Encoding;

        private string Copy => At("copy" + Encoding.Extension);

        // The part of the frame that a copy and the tape both have, for comparing them.
        private string Shared => Has(Extras.Crop) ? Encoding.Crop : PlexVideo.Crop;

        private static string Rate(Extras extras) => PlexVideo.Rate(extras);

        private IReadOnlyList<string> VideoCodec(int? threads = null) =>
            Encoding.VideoArguments(Encoding.Encoder(_nvidia, _hasSvt), Has(Extras.Film) ? 24 : 60, threads);

        private bool Has(Extras extra) => _extras.HasFlag(extra);

        public async Task RunAsync(string master, string whole, string movie, string large)
        {
            string timingLog = Path.ChangeExtension(request.Recording, ".frames.txt");
            progress.IsRecording = _live;
            if (_gentle && !_live)
            {
                progress.Log("A tape is being recorded, so this is going slowly on purpose.");
            }

            double[] times = !_live && File.Exists(timingLog) ? FrameGrid.ReadTimes(File.ReadLines(timingLog)) : [];
            if (times.Length > 0)
            {
                progress.Length = TimeSpan.FromSeconds(times[^1]);
            }

            bool copies = request.Copies != ViewingCopies.None;
            ConversionStep making = progress.Add(Has(Extras.Master) ? "Make the lossless master" : "Read the tape");
            ConversionStep? checking = Has(Extras.Master) ? progress.Add("Check every frame of the master") : null;
            bool first = times.Length > 0; // Otherwise the tape's length is not known yet.
            ConversionStep? telling = copies && first && Has(Extras.Film) ? progress.Add("Detect film or video (telecine)") : null;
            ConversionStep? picture = copies ? progress.Add("Make the viewing copy") : null;
            telling ??= copies && Has(Extras.Film) ? progress.Add("Detect film or video (telecine)") : null;
            ConversionStep? contents = copies ? progress.Add("Find previews and blank ends") : null;
            ConversionStep? finishing = copies ? progress.Add(Has(Extras.CheckTiming) ? "Check A/V sync" : "Join video and audio") : null;
            ConversionStep looking = progress.Add("Look for places worth checking");
            ConversionStep? upscaling = copies && Has(Extras.Upscale) && upscaler is not null ? progress.Add("Make the upscaled copy") : null;

            if (telling is not null && first)
            {
                await telling.RunAsync(() => TellFilmAsync(times[^1]));
            }

            // Only the pieces of a film copy share the reading, and they are what drives it.
            SharedReading? reading = copies && times.Length > 0 && Has(Extras.Film)
                ? new SharedReading(request.Recording, SharedReading.PiecesThatFit(
                    new FileInfo(request.Recording).Length / Math.Max(1, times[^1]) * PieceInMemory / FrameGrid.FramesPerSecond, PiecesAtOnce + 2))
                : null;
            _tasks =
            [
                checking is null
                    ? Task.WhenAll(making.RunAsync(() => ReadTapeAsync(reading, making)), copies ? MakeSoundAsync(null, null, cancel) : Task.CompletedTask)
                    : MakeCheckedMasterAsync(master, copies, reading, making, checking),
                picture is null ? Task.CompletedTask : picture.RunAsync(() => MakePictureAsync(times, reading, picture)),
                WatchRecordingAsync(),
            ];
            await WhenAllOrFirstProblem(_tasks);

            Fingerprints tape = new(await File.ReadAllBytesAsync(At("tape.gray"), cancel), MasterFile.Times(At("before.txt")));
            if (telling is not null && !first)
            {
                await telling.RunAsync(async () =>
                {
                    string result = await TellFilmAsync(tape.Times[^1]);
                    if (!Has(Extras.Film))
                    {
                        progress.Log("This is interlaced video, so the copy is being made again at 59.94 fps.");
                        await MakePictureAgainAsync(byTheClock: false, telling);
                    }

                    return result;
                });
            }

            byte[] sound = copies ? await File.ReadAllBytesAsync(At("tape.sound"), cancel) : [];
            TapeContents? found = null;
            if (copies)
            {
                found = await FindContentsAsync(tape, contents!);
                await FinishCopiesAsync(whole, movie, found, tape, sound, finishing!);
            }

            await looking.RunAsync(() => ReportAsync(master, tape, sound, found ?? TapeContents.Find(tape)));
            if (upscaling is not null)
            {
                await TryUpscaleAsync(large, found!, tape, sound, upscaling);
                await SaveReportAsync(master, progress.Report! with { Copies = _copies.ToDictionary(), Starts = _starts.ToDictionary() });
            }
        }

        // Camcorders and television have 59.94 different pictures a second, which the film way would spoil.
        private async Task<string> TellFilmAsync(double length)
        {
            double piece = Math.Min(10, length / FilmCheck.Places);
            using var seats = new SemaphoreSlim(_gentle ? 1 : 4);
            bool?[] places = await Task.WhenAll(Enumerable.Range(0, FilmCheck.Places).Select(async n =>
            {
                await seats.WaitAsync(cancel);
                try
                {
                    string name = At($"film{n}.txt");
                    await _ffmpeg.RunAsync(
                        "Telling film from video",
                        [
                            "-ss", Seconds(((n + 0.5) * length / FilmCheck.Places) - (piece / 2)), "-t", Seconds(piece), "-i", request.Recording, "-map", "0:v",
                            "-filter:v", FilmCheck.Filter(FilterPath.Escape(name)),
                            "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/90000", "-f", "null", "-",
                        ],
                        idle: _gentle,
                        cancel: cancel);
                    return FilmCheck.IsFilm(await File.ReadAllLinesAsync(name, cancel));
                }
                catch (Exception problem) when (problem is InvalidDataException or IOException)
                {
                    progress.Log(problem.Message);
                    return null; // The other places can still tell.
                }
                finally
                {
                    seats.Release();
                }
            }));
            if (!FilmCheck.IsVideo(places))
            {
                return "film, inverse telecine to 23.976 fps";
            }

            _extras &= ~Extras.Film;
            return "interlaced video, deinterlaced to 59.94 fps";
        }

        // Filters give ":" a meaning of its own.
        private async Task MakePictureAgainAsync(bool byTheClock, ConversionStep step)
        {
            File.Delete(At("picture.mkv"));
            await _ffmpeg.RunAsync(
                "Making the viewing copy again",
                [
                    "-i", request.Recording, "-map", "0:v", "-filter:v", PlexVideo.Picture(_extras, byTheClock, Encoding), "-fps_mode:v", "cfr", "-r", Rate(_extras),
                    .. VideoCodec(), At("picture.mkv"),
                ],
                step.Report,
                cancel: cancel);
        }

        private async Task SaveReportAsync(string master, TapeReport report)
        {
            progress.Report = report;
            if (Has(Extras.Master) || (request.Replace && File.Exists(TapeReport.PathFor(master))))
            {
                await File.WriteAllTextAsync(TapeReport.PathFor(master), report.ToJson(), cancel);
            }
        }

        private async Task<string> ReportAsync(string master, Fingerprints tape, byte[] sound, TapeContents? contents)
        {
            IReadOnlyList<Moment> moments = contents is null ? []
                : await Task.Run(() => TapeReport.Find(tape, MemoryMarshal.Cast<byte, short>(sound), contents), cancel);
            SoundTrack? track = null;
            if (contents is not null && File.Exists(At("sides.txt")))
            {
                string[] levels = await File.ReadAllLinesAsync(At("sides.txt"), cancel);
                (double start, double end) = (contents.Start.TotalSeconds, contents.End.TotalSeconds);
                (track, IReadOnlyList<Moment> changes) = SoundTracks.Find(SoundTracks.Read(levels), start, end);
                moments = [.. moments.Concat(SoundSides.Find(SoundSides.Read(levels), start, end)).Concat(changes).OrderBy(m => m.At)];
            }

            var report = new TapeReport(
                TapeReport.ThisVersion,
                DateTimeOffset.UtcNow,
                tape.Count,
                TapeReport.CountLost(tape.Times),
                moments,
                _copies.ToDictionary(),
                TapeReport.FingerprintOf(At("before.txt"), At("before-sound.txt"))) // A master has just been proved equal to this.
            {
                Contents = request.Copies == ViewingCopies.None ? null : contents,
                Starts = _starts.ToDictionary(),
                Sound = track,
                Crop = Has(Extras.Crop) ? new(Encoding.CropLeft, Encoding.CropTop, Encoding.Width, Encoding.Height) : null,
            };
            await SaveReportAsync(master, report);

            return moments.Count switch
            {
                0 => "nothing to look at",
                1 => "1 place",
                int many => $"{many} places",
            };
        }

        /// <summary>Waits until nothing is running any more, however it ended.</summary>
        public Task EndAsync() => EndedAsync(_tasks);

        private static async Task EndedAsync(IEnumerable<Task> tasks)
        {
            foreach (Task task in tasks)
            {
                await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        // Two steps read the master while it is being made. If making it freezes, all three start over,
        // because what they have read so far no longer belongs to the new file.
        private async Task MakeCheckedMasterAsync(string master, bool copies, SharedReading? reading, ConversionStep making, ConversionStep checking)
        {
            string made = At("master.mkv");
            for (int attempt = 1; ; attempt++)
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                Task makeMaster = making.RunAsync(() => MakeMasterAsync(made, attempt == 1 ? reading : null, making, stop.Token));
                Task makeSound = copies ? MakeSoundAsync(made, makeMaster, stop.Token) : Task.CompletedTask;
                Task checkMaster = CheckMasterAsync(made, master, makeMaster, makeSound, checking, stop.Token);
                try
                {
                    await WhenAllOrFirstProblem([makeMaster, checkMaster, makeSound]);
                    return;
                }
                catch (FrozenException) when (attempt < Ffmpeg.MostTries)
                {
                    progress.Log("ffmpeg stopped responding, so the master is being made again from the beginning.");
                }
                finally
                {
                    await stop.CancelAsync();
                    await EndedAsync([makeMaster, makeSound, checkMaster]);
                    _ = reading?.DiscardAsync(cancel);
                }

                File.Delete(made);
            }
        }

        private static async Task WhenAllOrFirstProblem(IEnumerable<Task> all)
        {
            List<Task> tasks = [.. all];
            while (tasks.Count > 0)
            {
                Task first = await Task.WhenAny(tasks);
                await first;
                tasks.Remove(first);
            }
        }

        private string At(string name) => Path.Combine(work, name);

        private async Task WatchRecordingAsync()
        {
            while (progress.IsRecording)
            {
                await Task.Delay(1000, cancel);
                progress.IsRecording = GrowingFile.IsBeingWritten(request.Recording);
            }

            if (_live)
            {
                progress.Log("The recording is complete.");
            }
        }

        // While recording, the tape itself sets the pace, so a few threads are plenty.
        private string[] Input() => _live ? ["-f", "matroska", "-i", "pipe:0"] : ["-i", request.Recording];

        private async Task<string> MakeMasterAsync(string made, SharedReading? reading, ConversionStep step, CancellationToken stop)
        {
            await _ffmpeg.RunAsync(
                "Making the master",
                [
                    .. reading is null ? Input() : ["-f", "matroska", "-i", "pipe:0"],
                    .. MasterFile.Output(made, _gentle ? "4" : null, Encoding),
                    .. MasterFile.Hashes(At("before.txt"), At("before-sound.txt")),
                ],
                done =>
                {
                    step.Report(done);
                    progress.Length = done > progress.Length ? done : progress.Length;
                },
                _live ? request.Recording : null,
                _gentle,
                tries: 1,
                feed: reading is null ? null : reading.FeedAllAsync,
                cancel: stop);
            return $"{new FileInfo(made).Length / 1e9:0.0} GB";
        }

        // Without a master, this only looks at the recording.
        private async Task<string> ReadTapeAsync(SharedReading? reading, ConversionStep step)
        {
            try
            {
                await _ffmpeg.RunAsync(
                    "Reading the tape",
                    [.. reading is null ? Input() : ["-f", "matroska", "-i", "pipe:0"], .. MasterFile.Hashes(At("before.txt"), At("before-sound.txt")), .. GrayOutput()],
                    done =>
                    {
                        step.Report(done);
                        progress.Length = done > progress.Length ? done : progress.Length;
                    },
                    _live ? request.Recording : null,
                    _gentle,
                    tries: reading is null ? Ffmpeg.MostTries : 1,
                    feed: reading is null ? null : reading.FeedAllAsync,
                    cancel: cancel);
            }
            catch (FrozenException) when (reading is not null)
            {
                _ = reading.DiscardAsync(cancel);
                return await ReadTapeAsync(null, step);
            }

            return $"{MasterFile.Times(At("before.txt")).Length:N0} frames";
        }

        private string[] GrayOutput() =>
            ["-map", "0:v", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/90000", "-filter:v", $"{Shared},{Fingerprints.Filter}", "-f", "rawvideo", At("tape.gray")];

        // ffmpeg 9.1 can freeze when one command makes pictures and several kinds of sound, so this is on its
        // own. Following the new master is quicker than reading the recording from the disk again.
        private async Task MakeSoundAsync(string? made, Task? makeMaster, CancellationToken stop)
        {
            if (made is not null && makeMaster is not null)
            {
                await WaitForAsync(made, makeMaster, stop);
            }

            await _ffmpeg.RunAsync(
                "Making the sound",
                [
                    .. made is null ? Input() : ["-f", "matroska", "-i", "pipe:0"],
                    "-map", "0:a", .. Encoding.AudioArguments(SteadySound), "-f", "matroska", At("sound.mka"),
                    "-map", "0:a", "-filter:a", $"{SteadySound},{SoundTracks.Filter(FilterPath.Escape(At("sides.txt")))}", "-ac", "1", "-ar", SyncRate, "-f", "s16le", At("tape.sound"),
                ],
                null,
                made ?? (_live ? request.Recording : null),
                _gentle,
                cancel: stop);
        }

        // Waits for a little of a new file, in case making it has to start again.
        private async Task WaitForAsync(string made, Task making, CancellationToken stop)
        {
            while (!making.IsCompleted && (!File.Exists(made) || new FileInfo(made).Length < 10_000_000))
            {
                await Task.Delay(250, stop);
            }
        }

        private static string SyncRate => SyncCheck.SoundRate.ToString(CultureInfo.InvariantCulture);

        private Task CheckMasterAsync(string made, string master, Task makeMaster, Task makeSound, ConversionStep step, CancellationToken stop) => step.RunAsync(async () =>
        {
            await WaitForAsync(made, makeMaster, stop);
            await _ffmpeg.RunAsync(
                "Checking the master",
                [
                    "-f", "matroska", "-i", "pipe:0", .. MasterFile.Hashes(At("after.txt"), At("after-sound.txt")),
                    .. GrayOutput(),
                ],
                step.Report,
                made,
                _gentle,
                cancel: stop);
            await makeMaster;
            long frames = MasterFile.Compare(At("before.txt"), At("after.txt"));
            if (MasterFile.Compare(At("before-sound.txt"), At("after-sound.txt")) != 1)
            {
                throw new InvalidDataException("The recording should have exactly one sound track.");
            }

            await makeSound; // It reads the same file.
            Directory.CreateDirectory(Path.GetDirectoryName(master)!);
            File.Move(made, master, request.IsRetry);
            progress.AddFile(master);
            return $"all {frames:N0} frames and the sound match the recording";
        });

        private async Task<string> MakePictureAsync(double[] times, SharedReading? reading, ConversionStep step)
        {
            int[] places = FrameGrid.Places(times);
            _hasSvt = Encoding.Video == CopyVideo.Av1 && await _ffmpeg.HasEncoderAsync("libsvtav1", cancel);
            _nvidia = request.UseNvidia && Encoding.Video != CopyVideo.DnxHr && await HasNvidiaAsync();
            if (places.Length == 0 || !Has(Extras.Film))
            {
                // Pieces are cut where film frames line up. Anything else is made whole, and so is a tape that is still playing.
                await EncodeInOneGoAsync(step);
                return Where();
            }

            try
            {
                await EncodeInPiecesAsync(times, places, reading, VideoCodec(_nvidia ? null : 3), step);
                return Where();
            }
            catch (Exception problem) when (problem is InvalidDataException or FrozenException && (_nvidia || reading is not null))
            {
                progress.Log($"That did not work, so it is being made again on the processor. {problem.Message}");
                _nvidia = false;
            }

            await EncodeInPiecesAsync(times, places, null, VideoCodec(3), step);
            return Where();
        }

        private string Where() => $"{EncodingOptions.NameOf(Encoding.Encoder(_nvidia, _hasSvt))}, made on the {(_nvidia ? "graphics card" : "processor")}";

        private async Task<bool> HasNvidiaAsync()
        {
            try
            {
                using IDisposable seat = await EncoderSeats.TakeAsync(cancel);
                await _ffmpeg.RunAsync(
                    "Trying the graphics card",
                    ["-f", "lavfi", "-i", "color=s=720x480:d=0.5", "-vf", $"format={Encoding.PixelFormat}", .. Encoding.VideoArguments(Encoding.Encoder(nvidia: true, hasSvt: false), 24), "-f", "null", "-"],
                    cancel: cancel);
                return true;
            }
            catch (Exception problem) when (problem is InvalidDataException or FrozenException)
            {
                return false;
            }
        }

        private async Task EncodeInOneGoAsync(ConversionStep step)
        {
            try
            {
                using IDisposable? seat = _nvidia ? await EncoderSeats.TakeAsync(cancel) : null;
                await _ffmpeg.RunAsync(
                    "Making the viewing copy",
                    [
                        .. Input(), "-map", "0:v", "-filter:v", PlexVideo.Picture(_extras, encoding: Encoding), "-fps_mode:v", "cfr", "-r", Rate(_extras),
                        .. VideoCodec(_live && !_nvidia ? 4 : null), "-f", "matroska", At("picture.mkv"),
                    ],
                    step.Report,
                    _live ? request.Recording : null,
                    _live,
                    cancel: cancel);
            }
            catch (Exception problem) when (_nvidia && (problem is InvalidDataException or FrozenException))
            {
                progress.Log($"The graphics card could not do it, so it is being made again on the processor. {problem.Message}");
                _nvidia = false;
                await EncodeInOneGoAsync(step);
            }
        }

        // Pieces start and end on whole groups of five recorded frames, which become four film frames, so
        // they join without a missing or extra frame.
        private async Task EncodeInPiecesAsync(
            double[] times, int[] places, SharedReading? reading, IReadOnlyList<string> encoder, ConversionStep step)
        {
            int last = places[^1] + 1, size = reading is null ? Math.Max(1800, last / (PiecesAtOnce * 6) / 5 * 5) : PieceInMemory;
            var pieces = new List<(int Place, int Skip, double From, double Length, int Frames)>();
            for (int wanted = 0; wanted == 0 || wanted < last - (size / 2); wanted += size)
            {
                int place = wanted, frame = 0;
                while (place > 0 && ((frame = Array.BinarySearch(places, place - WarmUp)) < 0 || times[frame] - times[frame - 1] > 0.045))
                {
                    place += 5; // Never start where a frame is missing.
                }

                pieces.Add((place, wanted == 0 ? 0 : WarmUp * 4 / 5, wanted == 0 ? 0 : times[frame] - 0.008, 0, 0));
            }

            for (int n = 0; n < pieces.Count; n++)
            {
                int end = n + 1 < pieces.Count ? pieces[n + 1].Place : last / 5 * 5;
                int frames = (end - pieces[n].Place) * 4 / 5;
                pieces[n] = pieces[n] with { Frames = frames, Length = ((frames + pieces[n].Skip) / 23.976) + 2 };
            }

            var done = new double[pieces.Count];
            using var turn = new SemaphoreSlim(PiecesAtOnce);
            using var slow = new SemaphoreSlim(1);
            string list = At("pieces.txt");
            await File.WriteAllLinesAsync(list, Enumerable.Range(0, pieces.Count).Select(n => $"file 'piece{n}.mkv'"), cancel);
            if (reading is null)
            {
                await Parallel.ForAsync(0, pieces.Count, new ParallelOptions { MaxDegreeOfParallelism = PiecesAtOnce, CancellationToken = cancel },
                    async (n, _) => await EncodeAsync(n, null));
            }
            else
            {
                await reading.RunAsync([.. pieces.Select(p => (p.From, p.From + p.Length))], EncodeAsync, cancel);
            }

            async Task EncodeAsync(int n, IReadOnlyList<byte[]>? data)
            {
                (_, int skip, double from, double length, int frames) = pieces[n];
                string[] input = (data is null, from > 0) switch
                {
                    (true, false) => ["-t", Seconds(length), "-threads", "2", "-i", request.Recording],
                    (true, true) => ["-ss", Seconds(from), "-t", Seconds(length), "-threads", "2", "-i", request.Recording],
                    (false, false) => ["-threads", "2", "-f", "matroska", "-i", "pipe:0"],
                    (false, true) => ["-copyts", "-threads", "2", "-f", "matroska", "-i", "pipe:0"],
                };
                string cut = data is null ? string.Empty : $"trim=start={Seconds(from)}:end={Seconds(from + length)},setpts=PTS-{Seconds(from)}/TB,";
                bool gentle = CaptureCard.IsInUse;
                SemaphoreSlim queue = gentle ? slow : turn; // One piece at a time while a tape is recording.
                await queue.WaitAsync(cancel);
                try
                {
                    using IDisposable? seat = _nvidia ? await EncoderSeats.TakeAsync(cancel) : null;
                    await _ffmpeg.RunAsync(
                        "Making the viewing copy",
                        [
                            .. input, "-map", "0:v", "-filter_threads", "1",
                            "-filter:v", $"{cut}{PlexVideo.Picture(_extras, encoding: Encoding)},trim=start_frame={skip},setpts=PTS-STARTPTS,tpad=stop=48:stop_mode=clone",
                            "-fps_mode:v", "cfr", "-r", Rate(_extras), "-frames:v", frames.ToString(CultureInfo.InvariantCulture),
                            .. encoder, At($"piece{n}.mkv"),
                        ],
                        time =>
                        {
                            done[n] = time.TotalSeconds;
                            step.Report(TimeSpan.FromSeconds(done.Sum()));
                        },
                        idle: gentle,
                        feed: data is null ? null : async (to, _, stop) =>
                        {
                            foreach (byte[] part in data)
                            {
                                await to.WriteAsync(part, stop);
                            }
                        },
                        cancel: cancel);
                }
                finally
                {
                    queue.Release();
                }
            }

            File.Delete(At("picture.mkv"));
            await _ffmpeg.RunAsync(
                "Joining the viewing copy",
                ["-f", "concat", "-i", list, "-map", "0:v", "-c", "copy", At("picture.mkv")],
                cancel: cancel);
            for (int n = 0; n < pieces.Count; n++)
            {
                File.Delete(At($"piece{n}.mkv"));
            }
        }

        private async Task<TapeContents> FindContentsAsync(Fingerprints tape, ConversionStep finding)
        {
            TapeContents contents = null!;
            await finding.RunAsync(() => Task.Run(() =>
            {
                contents = TapeContents.Find(tape, request.MovieMinutes)
                    ?? throw new InvalidDataException("There is no video on this recording. The master was kept.");
                contents = contents with { Movie = request.MovieStart ?? contents.Movie };
                if (!Has(Extras.TrimEnds))
                {
                    contents = contents with { Start = TimeSpan.Zero, End = TimeSpan.FromSeconds(tape.Times[^1]) };
                }

                return $"tape {contents.Start:h\\:mm\\:ss} to {contents.End:h\\:mm\\:ss}, "
                    + (contents.Movie is { } at ? $"movie from {at:h\\:mm\\:ss}" : request.MovieMinutes is null ? "length of the movie unknown" : "start of the movie not found");
            }));
            return contents;
        }

        private async Task FinishCopiesAsync(
            string whole, string movie, TapeContents contents, Fingerprints tape, byte[] sound, ConversionStep checking)
        {
            bool movieOnly = request.Copies.HasFlag(ViewingCopies.MovieOnly) && contents.Movie is not null;
            await checking.RunAsync(async () =>
            {
                var results = new List<string>();
                bool remade = false;
                foreach (string copy in new[] { movieOnly ? movie : null, request.Copies.HasFlag(ViewingCopies.WholeTape) || !movieOnly ? whole : null }.OfType<string>())
                {
                    bool onlyMovie = copy == movie && movieOnly;
                    TimeSpan from = onlyMovie ? contents.Movie!.Value : contents.Start;
                    string made = Copy;
                    SyncResult sync = await CutAndCheckAsync(made, from, contents, !onlyMovie, 0, tape, sound, checking);
                    if (!sync.IsGood && sync.IsSteady)
                    {
                        progress.Log($"The video is {sync.PictureMs:+0;-0} ms off all the way through, so the audio is being moved to match.");
                        sync = await CutAndCheckAsync(made, from, contents, !onlyMovie, -sync.PictureMs / 1000, tape, sound, checking);
                    }

                    if (!sync.IsGood && !remade && sync.Places > 0 && Has(Extras.Film))
                    {
                        progress.Log("Audio and video drift apart, so the copy is being made again strictly by the clock.");
                        remade = true;
                        await MakePictureAgainAsync(byTheClock: true, checking);
                        sync = await CutAndCheckAsync(made, from, contents, !onlyMovie, 0, tape, sound, checking);
                    }

                    if (!sync.IsGood && sync.Places > 0)
                    {
                        throw new InvalidDataException(
                            $"Audio and video do not stay in sync in {Path.GetFileName(copy)} ({Describe(sync)}), so it was not kept. The master is fine.");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    File.Move(made, copy, request.Replace || request.IsRetry);
                    _starts[Path.GetFileName(copy)] = _cutAt;
                    progress.AddFile(copy);
                    results.Add(sync.Places > 0 ? Describe(sync) : Has(Extras.CheckTiming) ? "too little movement to measure" : "not checked");
                    _copies[Path.GetFileName(copy)] = results[^1];
                }

                return string.Join("; ", results.Distinct());
            });
        }

        // The other files are finished by now, so a computer that cannot do this still gets them.
        private async Task TryUpscaleAsync(string large, TapeContents contents, Fingerprints tape, byte[] sound, ConversionStep step)
        {
            try
            {
                await step.RunAsync(async () =>
                {
                    bool onlyMovie = request.Copies == ViewingCopies.MovieOnly && contents.Movie is not null;
                    TimeSpan from = onlyMovie ? contents.Movie!.Value : contents.Start;
                    await UpscaleAsync(from, contents.End, step);
                    SyncResult sync = await CutAndCheckAsync(Copy, from, contents, !onlyMovie, 0, tape, sound, step, "large.mkv");
                    if (!sync.IsGood && sync.Places > 0)
                    {
                        throw new InvalidDataException($"Audio and video do not stay in sync ({Describe(sync)}), so it was not kept.");
                    }

                    File.Move(Copy, large, request.Replace || request.IsRetry);
                    progress.AddFile(large);
                    _starts[Path.GetFileName(large)] = _cutAt;
                    return _copies[Path.GetFileName(large)] = sync.Places > 0 ? Describe(sync) : Has(Extras.CheckTiming) ? "too little movement to measure" : "not checked";
                });
            }
            catch (Exception problem) when (problem is not OperationCanceledException)
            {
                progress.Log($"The upscaled copy could not be made. Every other file is finished. {problem.Message}");
            }
        }

        // One ffmpeg reads the tape, and another encodes what the upscaler makes of it.
        private async Task UpscaleAsync(TimeSpan from, TimeSpan to, ConversionStep step)
        {
            (int width, int height) = Has(Extras.Crop) ? (Encoding.Width, Encoding.Height) : (720, 480);
            string fill = string.Empty;
            if (Has(Extras.FillWidescreen))
            {
                int whole = height;
                height = width * 10 / 11 * 9 / 16 / 2 * 2; // Pixels on a tape are 10/11 as wide as they are high.
                fill = $",crop={width}:{height}:0:{(whole - height) / 2}";
            }

            using IUpscaler larger = await Task.Run(() => upscaler!(width, height), cancel);
            using IDisposable? seat = _nvidia ? await EncoderSeats.TakeAsync(cancel) : null;
            double rate = Has(Extras.Film) ? 24000 / 1001.0 : 60000 / 1001.0;
            long first = (long)((from.TotalSeconds - 4) * rate); // Nothing before this is kept.
            var start = new ProcessStartInfo(ffmpeg,
            [
                "-hide_banner", "-nostats", "-loglevel", "error", "-nostdin", "-t", Seconds(to.TotalSeconds + 1), "-i", request.Recording, "-map", "0:v",
                "-filter:v", PlexVideo.Picture(_extras, encoding: Encoding) + fill + ",scale=in_color_matrix=smpte170m:in_range=tv,format=rgb24",
                "-fps_mode:v", "cfr", "-r", Rate(_extras), "-f", "rawvideo", "pipe:1",
            ])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using Process reader = Process.Start(start) ?? throw new InvalidOperationException("ffmpeg did not start.");
            long made = 0;
            try
            {
                reader.PriorityClass = ProcessPriorityClass.BelowNormal;
                Task<string> problems = reader.StandardError.ReadToEndAsync(cancel);
                await _ffmpeg.RunAsync(
                    "Encoding the upscaled copy",
                    [
                        "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", $"{width * 2}x{height * 2}", "-r", Rate(_extras), "-i", "pipe:0",
                        "-filter:v", "scale=out_color_matrix=smpte170m:out_range=tv,format=" + Encoding.PixelFormat + ",setsar=10/11,setparams=range=tv:color_primaries=smpte170m:color_trc=smpte170m:colorspace=smpte170m",
                        .. VideoCodec(), "-f", "matroska", At("large.mkv"),
                    ],
                    step.Report,
                    tries: 1,
                    feed: FeedAsync,
                    cancel: cancel);
                await reader.WaitForExitAsync(cancel);
                if (reader.ExitCode != 0)
                {
                    throw new InvalidDataException($"The tape could not be read. {await problems}");
                }
            }
            finally
            {
                if (!reader.HasExited)
                {
                    reader.Kill();
                }
            }

            async Task FeedAsync(Stream encoder, Action<bool> waiting, CancellationToken stop)
            {
                waiting(true); // The upscaler sets the pace.
                byte[] next = new byte[width * height * 3], now = new byte[next.Length], result = new byte[next.Length * 4];
                Task<int> reading = ReadAsync(next);
                while (await reading == next.Length)
                {
                    (now, next) = (next, now);
                    reading = ReadAsync(next);
                    if (made >= first)
                    {
                        if (CaptureCard.IsInUse)
                        {
                            progress.Log("A tape is being recorded, so upscaling waits until it ends.");
                            while (CaptureCard.IsInUse)
                            {
                                await Task.Delay(2000, stop);
                            }
                        }

                        byte[] picture = now;
                        await Task.Run(() => larger.Upscale(picture, result), stop);
                    }

                    made++;
                    await encoder.WriteAsync(result, stop);
                }

                async Task<int> ReadAsync(byte[] into) => await reader.StandardOutput.BaseStream.ReadAtLeastAsync(into, into.Length, false, stop);
            }
        }

        // "hvc1" is the mark that Apple's players look for.
        private string[] Muxing() => Encoding.RealContainer == CopyContainer.Mkv ? []
            : ["-movflags", "+faststart", .. Encoding.Video == CopyVideo.H265 ? ["-tag:v", "hvc1"] : (string[])[]];

        private static string Describe(SyncResult sync) =>
            $"A/V sync within {Math.Max(Math.Abs(sync.EarliestMs), Math.Abs(sync.LatestMs)):0} ms at {sync.Places} places";

        // Cuts on a whole frame, so nothing is encoded twice, then plays the result from start to end.
        private async Task<SyncResult> CutAndCheckAsync(
            string made, TimeSpan from, TapeContents contents, bool chapters, double moveSound, Fingerprints tape, byte[] tapeSound, ConversionStep step, string picture = "picture.mkv")
        {
            foreach (string old in new[] { made, At("cut.txt"), At("copy.gray"), At("copy.sound"), At("copy.txt") })
            {
                File.Delete(old);
            }

            await _ffmpeg.RunAsync(
                "Finding a place to cut",
                ["-seek_timestamp", "1", "-ss", Seconds(from.TotalSeconds), "-copyts", "-i", At(picture), "-map", "0:v", "-c", "copy", "-frames:v", "1", "-enc_time_base:v", "1/1000", "-f", "framecrc", At("cut.txt")],
                cancel: cancel);
            string[] line = (await File.ReadAllLinesAsync(At("cut.txt"), cancel))[^1].Split(',');
            string scale = File.ReadLines(At("cut.txt")).First(l => l.StartsWith("#tb 0:", StringComparison.Ordinal))[6..];
            double start = long.Parse(line[2], CultureInfo.InvariantCulture)
                * double.Parse(scale.Split('/')[0], CultureInfo.InvariantCulture) / double.Parse(scale.Split('/')[1], CultureInfo.InvariantCulture);

            _cutAt = TimeSpan.FromSeconds(start);
            string[] marks = [];
            if (chapters && contents.Movie is { } movie && movie.TotalSeconds > start + 5)
            {
                await File.WriteAllTextAsync(At("chapters.txt"), PreviewChapters(TimeSpan.FromSeconds(start), movie, contents.End), cancel);
                marks = ["-f", "ffmetadata", "-i", At("chapters.txt"), "-map_chapters", "2"];
            }

            string length = Seconds(contents.End.TotalSeconds - start);
            await _ffmpeg.RunAsync(
                "Cutting the viewing copy",
                [
                    // Keeps the tape's own times and then moves them all together, so the copy starts exactly
                    // on its first whole frame. ffmpeg looks for that frame up to 0.13 s before it is told to.
                    "-copyts", "-seek_timestamp", "1", "-ss", Seconds(start + 0.14), "-t", length, "-i", At(picture),
                    .. moveSound == 0 ? (string[])[] : ["-itsoffset", Seconds(moveSound)],
                    "-seek_timestamp", "1", "-ss", Seconds(start), "-t", length, "-i", At("sound.mka"),
                    .. marks, "-map", "0:v", "-map", "1:a", "-c", "copy", "-copypriorss:a", "0",
                    "-output_ts_offset", Seconds(-start), .. Muxing(), made,
                ],
                cancel: cancel);
            if (!Has(Extras.CheckTiming))
            {
                return new SyncResult(0, 0, 0, 0, 0);
            }

            // Small pictures are compared, so both must show the same part of the frame.
            bool large = picture != "picture.mkv", filled = large && Has(Extras.FillWidescreen);
            string small = string.Join(',', new[]
            {
                filled ? $"pad=iw:{(Has(Extras.Crop) ? Encoding.Height * 2 : 960)}:0:(oh-ih)/2" : null,
                Has(Extras.Crop) ? null : large ? "crop=1400:948:20:0" : PlexVideo.Crop,
                Fingerprints.Filter,
            }.OfType<string>());
            await _ffmpeg.RunAsync(
                "Playing the viewing copy",
                [
                    "-i", made, "-map", "0:v", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/90000", "-filter:v", small, "-f", "rawvideo", At("copy.gray"),
                    "-map", "0:v", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/1000", "-filter:v", small, "-f", "framecrc", At("copy.txt"),
                    "-map", "0:a", "-filter:a", SteadySound, "-ac", "1", "-ar", SyncRate, "-f", "s16le", At("copy.sound"),
                ],
                step.Report,
                cancel: cancel);
            Fingerprints copy = new(await File.ReadAllBytesAsync(At("copy.gray"), cancel), MasterFile.Times(At("copy.txt")));
            byte[] copySound = await File.ReadAllBytesAsync(At("copy.sound"), cancel);
            if (filled)
            {
                (tape, copy) = (tape.WithoutRows(4), copy.WithoutRows(4));
            }

            SyncResult sync = await Task.Run(() => SyncCheck.Compare(tape, tapeSound, copy, copySound, TimeSpan.FromSeconds(start)), cancel);
            progress.Log(string.Create(
                CultureInfo.InvariantCulture,
                $"Cut at {start:0.000} s. {copy.Count} frames. Video {sync.PictureMs:+0;-0;0} ms ({sync.EarliestMs:+0;-0;0} to {sync.LatestMs:+0;-0;0}), audio {sync.SoundMs:+0.0;-0.0;0} ms, {sync.Places} places."));
            return sync;
        }
    }

    /// <summary>Describes two chapters, so the previews can be watched or skipped.</summary>
    internal static string PreviewChapters(TimeSpan from, TimeSpan movie, TimeSpan to)
    {
        static string Chapter(string title, TimeSpan start, TimeSpan end) => string.Create(
            CultureInfo.InvariantCulture,
            $"[CHAPTER]\nTIMEBASE=1/1000\nSTART={(long)start.TotalMilliseconds}\nEND={(long)end.TotalMilliseconds}\ntitle={title}\n");

        return ";FFMETADATA1\n" + Chapter("Previews", TimeSpan.Zero, movie - from) + Chapter("Movie", movie - from, to - from);
    }
}
