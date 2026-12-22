using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapewright.Core.Conversion;

namespace Tapewright.App.Conversions;

/// <summary>What a converter was asked to do.</summary>
public enum JobKind
{
    Conversion,
    Check,
    Backup,
}

/// <summary>The files being made for one tape.</summary>
public sealed partial class JobItem(string path) : ObservableObject
{
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(20);

    /// <summary>Gets the status file the converter writes.</summary>
    public string Path { get; } = path;

    /// <summary>Gets what it was asked to do.</summary>
    public JobKind Kind { get; } = File.Exists(path + ".args") ? File.ReadLines(path + ".args").FirstOrDefault() switch
    {
        "--check" => JobKind.Check,
        "--backup" => JobKind.Backup,
        _ => JobKind.Conversion,
    } : JobKind.Conversion;

    /// <summary>Gets what it was asked to do, as a heading.</summary>
    public string KindText => Kind switch
    {
        JobKind.Check => "Master checked again",
        JobKind.Backup => "Backup of the master",
        _ => "Master and copies",
    };

    /// <summary>Gets the file it was given: the recording for a conversion, the master for a check or backup.</summary>
    internal string? Source => File.Exists(Path + ".args") && File.ReadAllLines(Path + ".args") is [_, string source, ..] ? source : null;

    public ObservableCollection<StepItem> Steps { get; } = [];

    public ObservableCollection<string> Files { get; } = [];

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets one line saying how it is going.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = "Starting…";

    [ObservableProperty]
    public partial string Log { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry), nameof(CanClear))]
    public partial bool IsWorking { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    public partial bool HasProblem { get; set; }

    [ObservableProperty]
    public partial bool HasFiles { get; set; }

    /// <summary>Gets or sets what the checks found, once they are done.</summary>
    [ObservableProperty]
    public partial ReportItem? Report { get; set; }

    /// <summary>Gets or sets the pictures for choosing where the movie starts, while the user does that.</summary>
    [ObservableProperty]
    public partial StartPicker? Picker { get; set; }

    /// <summary>Gets or sets the comparison with the tape, while the user looks at it.</summary>
    [ObservableProperty]
    public partial CopyComparison? Comparison { get; set; }

    /// <summary>Gets the recording or master, whichever still exists.</summary>
    internal string? Tape => new[] { Recording, Master }.FirstOrDefault(File.Exists);

    /// <summary>Gets a value indicating whether a copy can be compared with the tape.</summary>
    public bool CanCompare => !IsWorking && Status?.Report?.Contents is not null && Tape is not null && Copies.Any();

    /// <summary>Gets the copy to watch: the upscaled one if it was made, because it looks best on a large screen.</summary>
    internal string? ToWatch => Copies.Select(c => c.Path).OrderByDescending(p => p.Contains("{edition-Upscaled}", StringComparison.Ordinal)).FirstOrDefault();

    /// <summary>Gets a value indicating whether there is a finished copy to watch.</summary>
    public bool CanWatch => !IsWorking && ToWatch is not null;

    /// <summary>Gets or sets what reads the pictures for <see cref="Picker"/>.</summary>
    internal TapePictures? Pictures { get; set; }

    /// <summary>Gets a value indicating whether the user can say where the movie starts.</summary>
    public bool CanMoveStart => !IsWorking && Status?.Report is { Contents: not null, Starts.Count: > 0 } && File.Exists(Path + ".args") && Copies.Any();

    /// <summary>Gets where the movie starts, in words.</summary>
    public string StartText => Status?.Report?.Contents?.Movie is { } movie ? $"The movie starts at {movie.ToString(@"h\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)}." : "Tapewright does not know where the movie starts.";

    /// <summary>Gets the viewing copies that still exist, with where on the tape each starts.</summary>
    internal IEnumerable<(string Path, TimeSpan Start)> Copies => (Status?.Files ?? [])
        .Where(f => Status?.Report?.Starts?.ContainsKey(System.IO.Path.GetFileName(f)) == true && File.Exists(f))
        .Select(f => (f, Status!.Report!.Starts![System.IO.Path.GetFileName(f)]));

    /// <summary>Gets the finished master, if this job made one.</summary>
    public string? Master => Status?.Report is null ? null : Status.Files.FirstOrDefault(f => f.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase));

    /// <summary>Gets or sets the recording this came from, while it still exists.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDeleteRecording), nameof(DeleteText))]
    public partial string? Recording { get; set; }

    /// <summary>Gets or sets a value indicating whether the user has pressed the delete button once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteText))]
    public partial bool IsDeleting { get; set; }

    /// <summary>Gets a value indicating whether a checked master holds everything the recording does.</summary>
    public bool CanDeleteRecording => Status?.Finished == true && Master is { } master && File.Exists(master) && File.Exists(Recording);

    public string DeleteText => !IsDeleting ? "Delete the recording"
        : $"Press again to delete {(File.Exists(Recording) ? new FileInfo(Recording).Length / 1e9 : 0).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture)} GB for good";

    public bool CanCheck => !IsWorking && Master is not null;

    public bool CanRetry => HasProblem && !IsWorking && File.Exists(Path + ".args");

    public bool CanClear => !IsWorking;

    public DateTimeOffset Started { get; private set; } = DateTimeOffset.UtcNow;

    public ConversionStatus? Status { get; private set; }

    /// <summary>Gets a value indicating whether this copies a master somewhere else.</summary>
    public bool IsBackup => Status?.Title.EndsWith(MasterBackup.Mark, StringComparison.Ordinal) == true;

    /// <summary>Gets how far everything is, from 0 to 100.</summary>
    public double Percent => Steps.Count == 0 ? 0 : Steps.Average(s => s.Percent);

    internal void Show(ConversionStatus status, DateTimeOffset now)
    {
        Status = status;
        Title = status.Title.Split(" {")[0] + (status.Title.EndsWith("{check}", StringComparison.Ordinal) ? ", checked again"
            : IsBackup ? ", backup" : string.Empty);
        Started = status.Started;
        bool vanished = !status.Finished && status.Problem is null && now - status.Updated > Silence;
        HasProblem = status.Problem is not null || vanished;
        IsWorking = !status.Finished && !HasProblem;

        for (int i = 0; i < status.Steps.Count; i++)
        {
            if (Steps.Count <= i)
            {
                Steps.Add(new StepItem(status.Steps[i].Name));
            }

            Steps[i].Show(status.Steps[i], status.Length, status.IsRecording);
        }

        foreach (string file in status.Files.Skip(Files.Count))
        {
            Files.Add(System.IO.Path.GetFileName(file));
        }

        HasFiles = Files.Count > 0;
        if (status.Report is { } report && (Report is null || status.Finished))
        {
            Report = new ReportItem(report);
        }

        OnPropertyChanged(nameof(CanMoveStart));
        OnPropertyChanged(nameof(CanCompare));
        OnPropertyChanged(nameof(CanWatch));
        OnPropertyChanged(nameof(StartText));
        OnPropertyChanged(nameof(CanCheck));
        OnPropertyChanged(nameof(CanDeleteRecording));
        Summary = vanished ? "Stopped unexpectedly. Your recording is safe, and you can try again."
            : status.Problem ?? (status.Finished ? $"Finished in {Length(status.Updated - status.Started)}"
            : status.IsRecording ? "Being made while the tape records"
            : TimeLeft(status));
        string log = string.Join('\n', status.Log);
        if (log.Length != Log.Length)
        {
            Log = log;
        }

        OnPropertyChanged(nameof(Percent));
    }

    /// <summary>Writes a length of time the way people say it.</summary>
    internal static string Length(TimeSpan time) => time.TotalSeconds < 90
        ? (int)time.TotalSeconds <= 1 ? "1 second" : $"{(int)time.TotalSeconds} seconds"
        : $"{Math.Round(time.TotalMinutes):0} minutes";

    private static string TimeLeft(ConversionStatus status)
    {
        double[] left = [.. status.Steps.Where(s => s.State == StepState.Working && s.Speed > 0 && s.Elapsed.TotalSeconds > 5)
            .Select(s => (status.Length - s.Done).TotalSeconds / s.Speed)];
        return left.Length == 0 ? "Working…" : $"About {Length(TimeSpan.FromSeconds(Math.Max(1, left.Max())))} left";
    }
}
