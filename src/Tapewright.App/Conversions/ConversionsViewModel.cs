using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.App.Library;
using Tapewright.App.Live;
using Tapewright.Core.Conversion;
using Tapewright.Library;

namespace Tapewright.App.Conversions;

/// <summary>A recording that nothing has been made from yet.</summary>
public sealed record RecordingItem(string Path, string Title, string Facts);

/// <summary>Every conversion, running or finished. Each is its own program that keeps a status file.</summary>
public sealed partial class ConversionsViewModel : ObservableObject
{
    // Measured on real tapes: 26 GB for the recording, 22 GB for the master and 1 GB for each copy.
    private const double RecordingBytesPerHour = 26e9, CopyBytesPerHour = 1e9;

    private readonly string _folder;
    private readonly LibraryViewModel _library;
    private readonly bool _isOpen;

    /// <param name="home">Where the app keeps its own files.</param>
    /// <param name="settings">The user's choices.</param>
    /// <param name="library">The tapes, which get marked as recorded once their files are finished.</param>
    public ConversionsViewModel(string home, SettingsViewModel settings, LibraryViewModel library)
    {
        _folder = Directory.CreateDirectory(Path.Combine(home, "conversions")).FullName;
        Settings = settings;
        string folder = Folder;
        settings.PropertyChanged += (_, _) =>
        {
            if (folder != Folder)
            {
                folder = Folder;
                FindRecordings();
            }
        };
        _library = library;
        Update();
        _isOpen = true;
        FindRecordings();
    }

    public ObservableCollection<JobItem> Jobs { get; } = [];

    /// <summary>Gets recordings in the folder that nothing has been made from yet.</summary>
    public ObservableCollection<RecordingItem> Recordings { get; } = [];

    public bool HasRecordings => Recordings.Count > 0;

    public bool IsEmpty => Jobs.Count == 0 && Recordings.Count == 0;

    /// <summary>Gets the name of the tab, with how far the work is.</summary>
    public string TabText => Jobs.FirstOrDefault(j => j.IsWorking) is { } job
        ? job.Status?.IsRecording == true ? "Conversions · live" : $"Conversions · {job.Percent:0}%"
        : "Conversions";

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>Gets the user's choices.</summary>
    public SettingsViewModel Settings { get; }

    public string Folder => Settings.Folder;

    /// <summary>Reads what every converter has written. Call twice a second.</summary>
    public void Update()
    {
        foreach (string path in Directory.EnumerateFiles(_folder, "*.json").Where(p => Jobs.All(j => j.Path != p)).Order())
        {
            Jobs.Insert(0, new JobItem(path) { Recording = RecordingOf(path) });
        }

        foreach (JobItem job in Jobs.Where(j => j.IsWorking).ToList())
        {
            if (ConversionStatus.Read(job.Path) is not { } status)
            {
                continue;
            }

            job.Show(status, DateTimeOffset.UtcNow);
            string seen = job.Path + ".seen", counted = job.Path + ".counted";
            if (!job.IsWorking && Settings.Statistics is not null && !File.Exists(seen) && !File.Exists(counted))
            {
                File.WriteAllText(counted, string.Empty); // So it counts once, however often the app starts.
                Settings.Statistics?.ConversionFinished(status, File.Exists(job.Path + ".args") ? File.ReadAllLines(job.Path + ".args") : []);
            }

            if (status.Finished && !Claim(seen))
            {
                // The window and the command line can both be waiting for it. The other one was first.
                if (_isOpen && status.TapeId is { } marked)
                {
                    _library.ReadAgain(marked);
                }
            }
            else if (status.Finished)
            {
                if (status.TapeId is { } tape && job.IsBackup)
                {
                    _library.MarkBackedUp(tape);
                }
                else if (status is { TapeId: { } made, Report: { } report })
                {
                    _library.MarkRecorded(made, report);
                }

                if (job.Master is not null && Settings.BackupFolder is not null)
                {
                    BackUp(job);
                }
            }
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(TabText));
    }

    // Makes a note that only one program can make, and only once. So undoing the mark by hand stays undone too.
    private static bool Claim(string note)
    {
        try
        {
            new FileStream(note, FileMode.CreateNew).Dispose();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Starts making files from a recording, which may still be being made.</summary>
    /// <param name="recording">The recording.</param>
    /// <param name="name">What to call the files. See <see cref="FreeName"/>.</param>
    /// <param name="tape">The tape, if it is in the library.</param>
    public void Start(string recording, string name, Tape? tape)
    {
        AppSettings choices = Settings.Current;
        ViewingCopies copies = (choices.WholeTape ? ViewingCopies.WholeTape : 0) | (choices.MovieOnly ? ViewingCopies.MovieOnly : 0);
        if (copies == ViewingCopies.None && !choices.Master)
        {
            Problem = "There is nothing to make. Turn on the master or a copy in Settings.";
            return;
        }

        string status = Path.Combine(_folder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        var arguments = new List<string>
        {
            "--convert", recording, "--output", Path.Combine(Folder, name),
            "--copies", copies.ToString(), "--extras", choices.Extras.ToString(), "--nvidia", choices.UseNvidia.ToString(), "--encoding", choices.Encoding.For(RecorderLauncher.Ffmpeg.Current).ToJson(), "--status", status,
        };
        if (tape?.Minutes is { } minutes)
        {
            arguments.AddRange(["--movie-minutes", minutes.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        }

        if (tape?.Id is { } id)
        {
            arguments.AddRange(["--tape-id", id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        }

        File.WriteAllLines(status + ".args", arguments);
        Launch(new JobItem(status) { Title = name.Split(" {")[0], Recording = recording }, arguments);
        FindRecordings();
    }

    /// <summary>Makes files from a recording that is already finished.</summary>
    public void Convert(string recording) => Convert(recording, _library.FindFor(Path.GetFileNameWithoutExtension(recording)), null);

    internal void Convert(string recording, Tape? tape, string? name)
    {
        Start(recording, FreeName(tape?.PlexName ?? name ?? Path.GetFileNameWithoutExtension(recording)), tape);
    }

    /// <summary>Lists Tapewright's recordings that nothing has been made from yet.</summary>
    [RelayCommand]
    internal void FindRecordings()
    {
        Recordings.Clear();
        var used = Jobs.Select(j => j.Recording).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            // The recorder always leaves its timing log beside a recording, which tells it from other videos.
            foreach (string path in new[] { Folder, Path.Combine(Folder, "Recordings") }.Where(Directory.Exists)
                .SelectMany(f => Directory.EnumerateFiles(f, "*.mkv")).Order(StringComparer.CurrentCultureIgnoreCase)
                .Where(p => !used.Contains(p) && File.Exists(Path.ChangeExtension(p, ".frames.txt")) && !GrowingFile.IsBeingWritten(p)))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                Tape? tape = _library.FindFor(name);
                Recordings.Add(new RecordingItem(
                    path,
                    name.Split(" {")[0],
                    $"{new FileInfo(path).Length / 1e9:0.#} GB, {(tape is null ? "not in your library" : $"matches {tape.Title} in your library")}"));
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Problem = $"{Folder} could not be read. {problem.Message}";
        }

        OnPropertyChanged(nameof(HasRecordings));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void ConvertFound(RecordingItem recording) => Convert(recording.Path);

    /// <summary>Deletes a recording whose master has passed every check. The user must press twice.</summary>
    [RelayCommand]
    private void DeleteRecording(JobItem job)
    {
        if (!job.IsDeleting)
        {
            job.IsDeleting = true;
            return;
        }

        job.IsDeleting = false;
        try
        {
            if (job.CanDeleteRecording)
            {
                File.Delete(job.Recording!);
                job.Recording = null;
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Problem = $"The recording could not be deleted. {problem.Message}";
        }
    }

    private static string? RecordingOf(string status)
    {
        string[] arguments = File.Exists(status + ".args") ? File.ReadAllLines(status + ".args") : [];
        int at = Array.IndexOf(arguments, "--convert");
        return at >= 0 && at + 1 < arguments.Length && File.Exists(arguments[at + 1]) ? arguments[at + 1] : null;
    }

    /// <summary>Returns a name that no recording, master or copy has yet.</summary>
    public string FreeName(string name)
    {
        string free = name;
        for (int take = 2; File.Exists(RecordingPath(free)) || File.Exists(Path.Combine(Folder, ConversionRequest.MastersFolder, free + ".mkv"))
            || Directory.Exists(Path.Combine(Folder, ConversionRequest.PlexFolder, free)); take++)
        {
            free = $"{name} - take {take}";
        }

        return free;
    }

    /// <summary>Gets how much room is left where files go, or null if that cannot be read.</summary>
    internal long? FreeBytes
    {
        get
        {
            try
            {
                return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Folder))!).AvailableFreeSpace;
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return null;
            }
        }
    }

    /// <summary>Gets how much room an hour of tape takes, with everything that will be made from it.</summary>
    internal double BytesPerHour
    {
        get
        {
            AppSettings choices = Settings.Current;
            return (RecordingBytesPerHour * EncodingOptions.RelativeSize(choices.Encoding.Recording, forRecording: true)) + (!choices.MakesFiles ? 0
                : (choices.Master ? RecordingBytesPerHour * EncodingOptions.RelativeSize(choices.Encoding.MasterVideo, forRecording: false) : 0)
                    + (choices.WholeTape || choices.MovieOnly ? CopyBytesPerHour * (choices.Upscale ? 6 : 2) : 0));
        }
    }

    // Previews add up to a quarter of an hour.
    private double Needed(int? minutes) => ((minutes ?? 120) + 15) / 60.0 * BytesPerHour;

    /// <summary>Returns what is wrong if a tape would not fit on the disk, or null.</summary>
    /// <param name="minutes">The length of the movie, if it is known.</param>
    public string? SpaceProblem(int? minutes)
    {
        double needed = Needed(minutes);
        return FreeBytes is not { } free ? $"{Folder} cannot be used. Is the disk connected?"
            : free > needed ? null
            : $"This tape needs about {needed / 1e9:0} GB in {Folder}, and {free / 1e9:0} GB is free. Make room, or choose another folder in Settings.";
    }

    /// <summary>Returns a folder on the disk with the most room, if the tape fits there and not where files go now.</summary>
    internal (string Folder, long Free)? RoomierFolder(int? minutes)
    {
        if (SpaceProblem(minutes) is null)
        {
            return null;
        }

        try
        {
            DriveInfo? best = DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }).MaxBy(d => d.AvailableFreeSpace);
            return best is not null && best.AvailableFreeSpace > Needed(minutes) ? (Path.Combine(best.Name, "Tapewright"), best.AvailableFreeSpace) : null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Returns where a new recording goes.</summary>
    public string RecordingPath(string name) => Path.Combine(Folder, "Recordings", name + ".mkv");

    [RelayCommand]
    private static void Stop(JobItem job) => File.WriteAllText(job.Path + ".stop", string.Empty);

    /// <summary>Plays a finished master again, to see whether it has changed since it was made.</summary>
    [RelayCommand]
    private void Check(JobItem job)
    {
        if (job.Master is { } master)
        {
            CheckMaster(master, job.Title);
        }
    }

    internal void CheckMaster(string master, string title)
    {
        string status = Path.Combine(_folder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        string[] arguments = ["--check", master, "--status", status];
        File.WriteAllLines(status + ".args", arguments);
        Launch(new JobItem(status) { Title = title + ", checked again" }, arguments);
    }

    /// <summary>Copies a finished master to the backup folder, and checks the copy.</summary>
    [RelayCommand]
    private void BackUp(JobItem job)
    {
        if (Settings.BackupFolder is not { } folder)
        {
            Problem = "Choose where backups go in Settings first.";
        }
        else if (job.Master is { } master)
        {
            string status = Path.Combine(_folder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            var arguments = new List<string> { "--backup", master, "--output", folder, "--status", status };
            if (job.Status?.TapeId is { } tape)
            {
                arguments.AddRange(["--tape-id", tape.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            }

            File.WriteAllLines(status + ".args", arguments);
            Launch(new JobItem(status) { Title = job.Title + ", backup" }, arguments);
        }
    }

    [RelayCommand]
    private void Retry(JobItem job)
    {
        // Whatever has this name already was made by the attempt that failed.
        string[] arguments = File.ReadAllLines(job.Path + ".args");
        if (arguments[0] == "--convert" && !arguments.Contains("--retry"))
        {
            arguments = [.. arguments, "--retry", "true"];
        }

        Clear(job);
        File.WriteAllLines(job.Path + ".args", arguments);
        Launch(new JobItem(job.Path) { Title = job.Title, Recording = RecordingOf(job.Path) }, arguments);
    }

    /// <summary>Shows pictures from the tape, so the user can say where the movie starts.</summary>
    [RelayCommand]
    private static void ChooseStart(JobItem job)
    {
        if (job.Status?.Report?.Contents is not { } contents || !job.CanMoveStart)
        {
            return;
        }

        (string path, TimeSpan start) = job.Tape is { } tape
            ? (tape, TimeSpan.Zero)
            : job.Copies.MinBy(c => c.Start);
        job.Pictures = new TapePictures(path, start);
        job.Picker = new StartPicker(contents.Movie ?? contents.Start, contents.Start, contents.End, contents.Places, job.Pictures.ReadAsync);
    }

    /// <summary>Opens or closes the comparison of a copy with the tape.</summary>
    [RelayCommand]
    private static void Compare(JobItem job)
    {
        if (job.Comparison is { } open)
        {
            open.Dispose();
            job.Comparison = null;
        }
        else if (job.Status?.Report?.Contents is { } contents && job.CanCompare)
        {
            job.Comparison = new CopyComparison(job.Tape!, [.. job.Copies.Select(c => new ComparedCopy(c.Path, c.Start))], contents.Movie ?? contents.Start, contents.End, job.Status.Report.Crop);
        }
    }

    [RelayCommand]
    private static void CloseStart(JobItem job)
    {
        job.Pictures?.Dispose();
        (job.Pictures, job.Picker) = (null, null);
    }

    /// <summary>Moves the start of the movie to where the user said.</summary>
    [RelayCommand]
    private void UseStart(JobItem job)
    {
        if (job.Picker?.Time is not { } time || job.Status is not { } status)
        {
            return;
        }

        CloseStart(job);
        job.Comparison?.Dispose();
        string[] arguments = WithStart(File.ReadAllLines(job.Path + ".args"), time);
        File.WriteAllLines(job.Path + ".args", arguments);
        (status with { Started = DateTimeOffset.UtcNow, Updated = DateTimeOffset.UtcNow, Steps = [], Log = [], Finished = false, Problem = null }).Write(job.Path);
        Jobs.Remove(job);
        Launch(new JobItem(job.Path) { Title = job.Title, Recording = job.Recording }, arguments);
    }

    /// <summary>Adds where the movie starts to a converter's arguments, in place of an earlier answer.</summary>
    internal static string[] WithStart(string[] arguments, TimeSpan start) =>
    [
        .. arguments.Chunk(2).Where(p => p[0] is not ("--movie-from" or "--replace")).SelectMany(p => p),
        "--movie-from", start.ToString("c", System.Globalization.CultureInfo.InvariantCulture), "--replace", "true",
    ];

    /// <summary>Takes a conversion off the list. The files it made stay.</summary>
    [RelayCommand]
    private void Clear(JobItem job)
    {
        CloseStart(job);
        job.Comparison?.Dispose();
        foreach (string end in new[] { string.Empty, ".args", ".seen", ".counted", ".stop" })
        {
            File.Delete(job.Path + end);
        }

        Jobs.Remove(job);
        FindRecordings();
    }

    private void Launch(JobItem job, IEnumerable<string> arguments)
    {
        Problem = null;
        Jobs.Insert(0, job);
        OnPropertyChanged(nameof(IsEmpty));
        try
        {
            RecorderLauncher.Start(arguments).Dispose();
        }
        catch (Exception problem) when (problem is Win32Exception or InvalidOperationException)
        {
            Jobs.Remove(job);
            Problem = $"The converter could not be started. {problem.Message}";
        }
    }
}
