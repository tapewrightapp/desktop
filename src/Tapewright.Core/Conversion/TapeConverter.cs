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

    /// <summary>Gets how long the movie runs, for finding where it starts.</summary>
    public int? MovieMinutes { get; init; }

    /// <summary>Gets where the movie starts, if the user has said so.</summary>
    public TimeSpan? MovieStart { get; init; }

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
public sealed class TapeConverter(string ffmpegProgram, Action<string>? say = null)
{
    // More of these at once is no faster, and older cards allow no more.
    private const int PiecesAtOnce = 8;

    // Places to start each piece early, so that cleaning up noise has settled before its first frame.
    private const int WarmUp = 10;

    /// <summary>Makes everything that was asked for.</summary>
    /// <exception cref="InvalidDataException">A file failed its check, or ffmpeg reported a problem.</exception>
    public async Task ConvertAsync(ConversionRequest request, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        string master = Path.Combine(request.Folder, ConversionRequest.MastersFolder, request.Name + ".mkv");
        string plex = Path.Combine(request.Folder, ConversionRequest.PlexFolder, request.Name);
        string whole = Path.Combine(plex, request.Name
            + (request.Copies == (ViewingCopies.WholeTape | ViewingCopies.MovieOnly) ? " {edition-With Previews}" : string.Empty) + ".mp4");
        string movie = Path.Combine(plex, request.Name + ".mp4");
        if (new[] { master, whole, movie }.FirstOrDefault(File.Exists) is { } existing)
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
        string work = Path.Combine(request.Folder, request.Name + ".making");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true); // Left by an attempt that was cut short.
        }

        Directory.CreateDirectory(work);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        progress.StopRequested += stop.Cancel;
        var job = new Job(ffmpegProgram, request, progress, work, stop.Token);
        try
        {
            await job.RunAsync(master, whole, movie);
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
            Directory.Delete(work, recursive: true);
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
            Directory.Delete(work, recursive: true);
        }
    }

    private static string Seconds(double time) => time.ToString("0.######", CultureInfo.InvariantCulture);

    private sealed class Job(string ffmpeg, ConversionRequest request, ConversionProgress progress, string work, CancellationToken cancel)
    {
        private const string SteadySound = "aresample=async=1000:first_pts=0";

        private readonly bool _live = GrowingFile.IsBeingWritten(request.Recording);
        private readonly bool _gentle = CaptureCard.IsInUse || GrowingFile.IsBeingWritten(request.Recording);
        private readonly Ffmpeg _ffmpeg = new(ffmpeg, progress.Log);
        private readonly Dictionary<string, string> _copies = [];
        private List<Task> _tasks = [];
        private bool _nvidia;

        public async Task RunAsync(string master, string whole, string movie)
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
            ConversionStep making = progress.Add("Make the lossless master");
            ConversionStep checking = progress.Add("Check every frame of the master");
            ConversionStep? picture = copies ? progress.Add("Make the viewing copy") : null;
            ConversionStep? contents = copies ? progress.Add("Find previews and blank ends") : null;
            ConversionStep? finishing = copies ? progress.Add("Check picture and sound together") : null;
            ConversionStep looking = progress.Add("Look for places worth checking");

            _tasks =
            [
                MakeCheckedMasterAsync(master, copies, making, checking),
                picture is null ? Task.CompletedTask : picture.RunAsync(() => MakePictureAsync(times, picture)),
                WatchRecordingAsync(),
            ];
            await WhenAllOrFirstProblem(_tasks);

            Fingerprints tape = new(await File.ReadAllBytesAsync(At("tape.gray"), cancel), MasterFile.Times(At("before.txt")));
            byte[] sound = copies ? await File.ReadAllBytesAsync(At("tape.sound"), cancel) : [];
            TapeContents? found = null;
            if (copies)
            {
                found = await FindContentsAsync(tape, contents!);
                await FinishCopiesAsync(whole, movie, found, tape, sound, finishing!);
            }

            await looking.RunAsync(() => ReportAsync(master, tape, sound, found ?? TapeContents.Find(tape)));
        }

        private async Task<string> ReportAsync(string master, Fingerprints tape, byte[] sound, TapeContents? contents)
        {
            IReadOnlyList<Moment> moments = contents is null ? []
                : await Task.Run(() => TapeReport.Find(tape, MemoryMarshal.Cast<byte, short>(sound), contents), cancel);
            var report = new TapeReport(
                TapeReport.ThisVersion,
                DateTimeOffset.UtcNow,
                tape.Count,
                TapeReport.CountLost(tape.Times),
                moments,
                _copies,
                TapeReport.FingerprintOf(At("after.txt"), At("after-sound.txt")));
            progress.Report = report;
            await File.WriteAllTextAsync(TapeReport.PathFor(master), report.ToJson(), cancel);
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
        private async Task MakeCheckedMasterAsync(string master, bool copies, ConversionStep making, ConversionStep checking)
        {
            string made = At("master.mkv");
            for (int attempt = 1; ; attempt++)
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                Task makeMaster = making.RunAsync(() => MakeMasterAsync(made, making, stop.Token));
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

        private async Task<string> MakeMasterAsync(string made, ConversionStep step, CancellationToken stop)
        {
            await _ffmpeg.RunAsync(
                "Making the master",
                [
                    .. Input(),
                    .. MasterFile.Output(made, _gentle ? "4" : null),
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
                cancel: stop);
            return $"{new FileInfo(made).Length / 1e9:0.0} GB";
        }

        // ffmpeg 9.1 can freeze when one command makes pictures and several kinds of sound, so this is on its
        // own. Following the new master is quicker than reading the recording from the disk again.
        private async Task MakeSoundAsync(string made, Task makeMaster, CancellationToken stop)
        {
            await WaitForAsync(made, makeMaster, stop);
            await _ffmpeg.RunAsync(
                "Making the sound",
                [
                    "-f", "matroska", "-i", "pipe:0",
                    "-map", "0:a", "-filter:a", SteadySound, "-c:a", "aac", "-b:a", "192k", "-f", "matroska", At("sound.mka"),
                    "-map", "0:a", "-filter:a", SteadySound, "-ac", "1", "-ar", SyncRate, "-f", "s16le", At("tape.sound"),
                ],
                null,
                made,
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
                    "-map", "0:v", "-fps_mode:v", "passthrough", "-filter:v", $"{PlexVideo.Crop},{Fingerprints.Filter}", "-f", "rawvideo", At("tape.gray"),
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
            File.Move(made, master);
            progress.AddFile(master);
            return $"all {frames:N0} frames and the sound match the recording";
        });

        private async Task<string> MakePictureAsync(double[] times, ConversionStep step)
        {
            int[] places = FrameGrid.Places(times);
            _nvidia = request.UseNvidia && places.Length > 0 && await HasNvidiaAsync();
            if (places.Length == 0)
            {
                await EncodeInOneGoAsync(PlexVideo.Film, step);
                return "made on the processor";
            }

            if (_nvidia)
            {
                try
                {
                    await EncodeInPiecesAsync(times, places, PlexVideo.Nvidia(), step);
                    return "made on the graphics card";
                }
                catch (Exception problem) when (problem is InvalidDataException or FrozenException)
                {
                    progress.Log($"The graphics card could not do it, so the processor will. {problem.Message}");
                }
            }

            await EncodeInPiecesAsync(times, places, PlexVideo.Processor(3), step);
            return "made on the processor";
        }

        private async Task<bool> HasNvidiaAsync()
        {
            try
            {
                await _ffmpeg.RunAsync(
                    "Trying the graphics card",
                    ["-f", "lavfi", "-i", "color=s=720x480:d=0.5", .. PlexVideo.Nvidia(), "-f", "null", "-"],
                    cancel: cancel);
                return true;
            }
            catch (Exception problem) when (problem is InvalidDataException or FrozenException)
            {
                return false;
            }
        }

        private Task EncodeInOneGoAsync(string filter, ConversionStep step) => _ffmpeg.RunAsync(
            "Making the viewing copy",
            [
                .. Input(), "-map", "0:v", "-filter:v", filter, "-fps_mode:v", "cfr", "-r", PlexVideo.Rate,
                .. PlexVideo.Processor(_live ? 4 : null), "-f", "matroska", At("picture.mkv"),
            ],
            step.Report,
            _live ? request.Recording : null,
            _live,
            cancel: cancel);

        // Pieces start and end on whole groups of five recorded frames, which become four film frames, so
        // they join without a missing or extra frame.
        private async Task EncodeInPiecesAsync(double[] times, int[] places, IReadOnlyList<string> encoder, ConversionStep step)
        {
            int last = places[^1] + 1, size = Math.Max(1800, last / (PiecesAtOnce * 6) / 5 * 5);
            var starts = new List<(int Frame, int Place)>();
            for (int wanted = 0; wanted == 0 || wanted < last - (size / 2); wanted += size)
            {
                int place = wanted, frame = 0;
                while (place > 0 && ((frame = Array.BinarySearch(places, place - WarmUp)) < 0 || times[frame] - times[frame - 1] > 0.045))
                {
                    place += 5; // Never start where a frame is missing.
                }

                starts.Add((frame, place));
            }

            using var turn = new SemaphoreSlim(1);
            var done = new double[starts.Count];
            string list = At("pieces.txt");
            await File.WriteAllLinesAsync(list, Enumerable.Range(0, starts.Count).Select(n => $"file 'piece{n}.mkv'"), cancel);
            await Parallel.ForAsync(0, starts.Count, new ParallelOptions { MaxDegreeOfParallelism = PiecesAtOnce, CancellationToken = cancel }, async (n, stop) =>
            {
                (int frame, int place) = starts[n];
                int end = n + 1 < starts.Count ? starts[n + 1].Place : last / 5 * 5, skip = n == 0 ? 0 : WarmUp * 4 / 5;
                int frames = (end - place) * 4 / 5;
                string piece = At($"piece{n}.mkv");
                bool gentle = CaptureCard.IsInUse;
                if (gentle)
                {
                    await turn.WaitAsync(stop); // One piece at a time while a tape is recording.
                }

                File.Delete(piece);
                await _ffmpeg.RunAsync(
                    "Making the viewing copy",
                    [
                        .. n == 0 ? (string[])[] : ["-ss", Seconds(times[frame] - 0.008)],
                        "-t", Seconds(((frames + skip) / 23.976) + 2), "-threads", "2", "-i", request.Recording,
                        "-map", "0:v", "-filter_threads", "1",
                        "-filter:v", $"{PlexVideo.Film},trim=start_frame={skip},setpts=PTS-STARTPTS,tpad=stop=48:stop_mode=clone",
                        "-fps_mode:v", "cfr", "-r", PlexVideo.Rate, "-frames:v", frames.ToString(CultureInfo.InvariantCulture),
                        .. encoder, piece,
                    ],
                    time =>
                    {
                        done[n] = time.TotalSeconds;
                        step.Report(TimeSpan.FromSeconds(done.Sum()));
                    },
                    idle: gentle,
                    cancel: stop);
                if (gentle)
                {
                    turn.Release();
                }
            });

            File.Delete(At("picture.mkv"));
            await _ffmpeg.RunAsync(
                "Joining the viewing copy",
                ["-f", "concat", "-i", list, "-map", "0:v", "-c", "copy", At("picture.mkv")],
                cancel: cancel);
            for (int n = 0; n < starts.Count; n++)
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
                    ?? throw new InvalidDataException("There is no picture on this recording. The master was kept.");
                contents = contents with { Movie = request.MovieStart ?? contents.Movie };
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
                    string made = At("copy.mp4");
                    SyncResult sync = await CutAndCheckAsync(made, from, contents, !onlyMovie, 0, tape, sound, checking);
                    if (!sync.IsGood && sync.IsSteady)
                    {
                        progress.Log($"The picture is {sync.PictureMs:+0;-0} ms off all the way through, so the sound is being moved to match.");
                        sync = await CutAndCheckAsync(made, from, contents, !onlyMovie, -sync.PictureMs / 1000, tape, sound, checking);
                    }

                    if (!sync.IsGood && !remade && sync.Places > 0)
                    {
                        progress.Log("Picture and sound drift apart, so the copy is being made again strictly by the clock.");
                        File.Delete(At("picture.mkv"));
                        remade = true;
                        await _ffmpeg.RunAsync(
                            "Making the viewing copy again",
                            [
                                "-i", request.Recording, "-map", "0:v", "-filter:v", PlexVideo.ByTheClock, "-fps_mode:v", "cfr", "-r", PlexVideo.Rate,
                                .. _nvidia ? PlexVideo.Nvidia() : PlexVideo.Processor(), At("picture.mkv"),
                            ],
                            checking.Report,
                            cancel: cancel);
                        sync = await CutAndCheckAsync(made, from, contents, !onlyMovie, 0, tape, sound, checking);
                    }

                    if (!sync.IsGood && sync.Places > 0)
                    {
                        throw new InvalidDataException(
                            $"Picture and sound do not stay together in {Path.GetFileName(copy)} ({Describe(sync)}), so it was not kept. The master is fine.");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                    File.Move(made, copy);
                    progress.AddFile(copy);
                    results.Add(sync.Places > 0 ? Describe(sync) : "too little movement to measure");
                    _copies[Path.GetFileName(copy)] = results[^1];
                }

                return string.Join("; ", results.Distinct());
            });
        }

        private static string Describe(SyncResult sync) =>
            $"picture within {Math.Max(Math.Abs(sync.EarliestMs), Math.Abs(sync.LatestMs)):0} ms of the sound at {sync.Places} places";

        // Cuts on a whole frame, so nothing is encoded twice, then plays the result from start to end.
        private async Task<SyncResult> CutAndCheckAsync(
            string made, TimeSpan from, TapeContents contents, bool chapters, double moveSound, Fingerprints tape, byte[] tapeSound, ConversionStep step)
        {
            foreach (string old in new[] { made, At("cut.txt"), At("copy.gray"), At("copy.sound"), At("copy.txt") })
            {
                File.Delete(old);
            }

            await _ffmpeg.RunAsync(
                "Finding a place to cut",
                ["-seek_timestamp", "1", "-ss", Seconds(from.TotalSeconds), "-copyts", "-i", At("picture.mkv"), "-map", "0:v", "-c", "copy", "-frames:v", "1", "-enc_time_base:v", "1/1000", "-f", "framecrc", At("cut.txt")],
                cancel: cancel);
            string[] line = (await File.ReadAllLinesAsync(At("cut.txt"), cancel))[^1].Split(',');
            string scale = File.ReadLines(At("cut.txt")).First(l => l.StartsWith("#tb 0:", StringComparison.Ordinal))[6..];
            double start = long.Parse(line[2], CultureInfo.InvariantCulture)
                * double.Parse(scale.Split('/')[0], CultureInfo.InvariantCulture) / double.Parse(scale.Split('/')[1], CultureInfo.InvariantCulture);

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
                    "-copyts", "-seek_timestamp", "1", "-ss", Seconds(start + 0.14), "-t", length, "-i", At("picture.mkv"),
                    .. moveSound == 0 ? (string[])[] : ["-itsoffset", Seconds(moveSound)],
                    "-seek_timestamp", "1", "-ss", Seconds(start), "-t", length, "-i", At("sound.mka"),
                    .. marks, "-map", "0:v", "-map", "1:a", "-c", "copy", "-copypriorss:a", "0",
                    "-output_ts_offset", Seconds(-start), "-movflags", "+faststart", made,
                ],
                cancel: cancel);

            await _ffmpeg.RunAsync(
                "Playing the viewing copy",
                [
                    "-i", made, "-map", "0:v", "-fps_mode:v", "passthrough", "-filter:v", $"{Fingerprints.Filter}", "-f", "rawvideo", At("copy.gray"),
                    "-map", "0:v", "-fps_mode:v", "passthrough", "-enc_time_base:v", "1/1000", "-filter:v", Fingerprints.Filter, "-f", "framecrc", At("copy.txt"),
                    "-map", "0:a", "-filter:a", SteadySound, "-ac", "1", "-ar", SyncRate, "-f", "s16le", At("copy.sound"),
                ],
                step.Report,
                cancel: cancel);
            Fingerprints copy = new(await File.ReadAllBytesAsync(At("copy.gray"), cancel), MasterFile.Times(At("copy.txt")));
            byte[] copySound = await File.ReadAllBytesAsync(At("copy.sound"), cancel);
            SyncResult sync = await Task.Run(() => SyncCheck.Compare(tape, tapeSound, copy, copySound, TimeSpan.FromSeconds(start)), cancel);
            progress.Log(string.Create(
                CultureInfo.InvariantCulture,
                $"Cut at {start:0.000} s. {copy.Count} frames. Picture {sync.PictureMs:+0;-0;0} ms ({sync.EarliestMs:+0;-0;0} to {sync.LatestMs:+0;-0;0}), sound {sync.SoundMs:+0.0;-0.0;0} ms, {sync.Places} places."));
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
