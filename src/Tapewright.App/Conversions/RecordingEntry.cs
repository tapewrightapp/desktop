using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapewright.Library;

namespace Tapewright.App.Conversions;

/// <summary>A choice in the list of films for a recording.</summary>
/// <param name="Tape">The tape, or null for none.</param>
/// <param name="Text">What the list shows.</param>
public sealed record FilmChoice(Tape? Tape, string Text)
{
    public override string ToString() => Text;
}

/// <summary>One recording, with everything made from it. Its recording may have been deleted once the master was checked.</summary>
/// <param name="path">The recording, which is also how it is known when it no longer exists.</param>
public sealed partial class RecordingEntry(string path) : ObservableObject
{
    /// <summary>Gets the recording.</summary>
    public string Path { get; private set; } = path;

    /// <summary>Gets the conversions, checks and backups of this recording, newest first.</summary>
    public ObservableCollection<JobItem> Jobs { get; } = [];

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    /// <summary>Gets when, how long and how big, in one line.</summary>
    [ObservableProperty]
    public partial string Facts { get; private set; } = string.Empty;

    /// <summary>Gets the tape it is of, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilm), nameof(FilmText), nameof(WholeTip))]
    public partial Tape? Film { get; private set; }

    /// <summary>Gets a value indicating whether it holds the whole tape, rather than a part of it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WholeText))]
    public partial bool IsWhole { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(CanConvert), nameof(CanWatch), nameof(IsFinished))]
    public partial bool IsBeingRecorded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(CanConvert), nameof(CanWatch), nameof(CanShowFolder))]
    public partial bool Exists { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsEditing { get; set; }

    /// <summary>Gets or sets the new name the user is typing.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    /// <summary>Gets or sets the film chosen in the list.</summary>
    [ObservableProperty]
    public partial FilmChoice? Choice { get; set; }

    /// <summary>Gets the films to choose from.</summary>
    public ObservableCollection<FilmChoice> Choices { get; } = [];

    private bool _isReading;

    /// <summary>Called when the user says whether it is the whole tape.</summary>
    internal Action<RecordingEntry, bool>? WholeChosen { get; set; }

    /// <summary>Called when the user chooses a film.</summary>
    internal Action<RecordingEntry, Tape?>? FilmChosen { get; set; }

    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public bool HasFilm => Film is not null;

    public string FilmText => Film is null ? "Not linked to a film in your library" : $"{Film.Title}{(Film.Year is { } year ? $" ({year})" : string.Empty)}";

    public string WholeText => IsWhole ? "The whole tape" : "Part of the tape";

    public string WholeTip => Film is null
        ? "Only matters for a tape in your library: a whole tape marks it as recorded."
        : "Only a whole tape marks the film as recorded in your library.";

    public bool IsFinished => !IsBeingRecorded;

    /// <summary>Gets a value indicating whether files are being made, or have been, from this recording.</summary>
    public bool IsConverted => Jobs.Any(j => j.Kind == JobKind.Conversion);

    /// <summary>Gets a value indicating whether the name and film can still change. Files made from it carry both.</summary>
    public bool CanEdit => Exists && !IsBeingRecorded && !IsConverted && !IsEditing;

    public bool CanConvert => Exists && !IsBeingRecorded && !IsConverted;

    /// <summary>Gets the file to watch: a copy if there is one, as every player can play those, else the master or recording.</summary>
    internal string? ToWatch => Jobs.Select(j => j.ToWatch).OfType<string>().FirstOrDefault() ?? Lossless;

    /// <summary>Gets the lossless master, or the recording, whichever still exists.</summary>
    internal string? Lossless => Jobs.Select(j => j.Master).OfType<string>().FirstOrDefault(File.Exists) ?? (Exists ? Path : null);

    public bool CanWatch => !IsBeingRecorded && ToWatch is not null;

    public bool CanOpenLossless => !IsBeingRecorded && Lossless is not null;

    public string WatchTip => Jobs.Any(j => j.ToWatch is not null)
        ? "Plays the finished copy."
        : "Plays the lossless file. VLC and mpv can play it, while some players cannot.";

    public bool CanShowFolder => Exists || Jobs.Any(j => j.HasFiles);

    /// <summary>Gets how long it is, if the timing log says.</summary>
    public TimeSpan? Length { get; private set; }

    /// <summary>Gets the files made from it that still exist.</summary>
    public IEnumerable<string> Made => Jobs.Where(j => j.Kind == JobKind.Conversion).SelectMany(j => j.Status?.Files ?? []).Where(File.Exists);

    /// <summary>Gets when it was recorded, for ordering.</summary>
    public DateTime Recorded { get; private set; }

    /// <summary>Reads the recording and the notes again.</summary>
    internal void Refresh(RecordingNote note, Tape? film, bool isBeingRecorded, IEnumerable<Tape> tapes)
    {
        _isReading = true;
        try
        {
            Read(note, film, isBeingRecorded, tapes);
        }
        finally
        {
            _isReading = false;
        }
    }

    partial void OnIsWholeChanged(bool value)
    {
        if (!_isReading)
        {
            WholeChosen?.Invoke(this, value);
        }
    }

    partial void OnChoiceChanged(FilmChoice? value)
    {
        if (!_isReading && value is not null && value.Tape?.Id != Film?.Id)
        {
            FilmChosen?.Invoke(this, value.Tape);
        }
    }

    private void Read(RecordingNote note, Tape? film, bool isBeingRecorded, IEnumerable<Tape> tapes)
    {
        Exists = File.Exists(Path) && RecordingFile.IsRecording(Path);
        IsBeingRecorded = Exists && isBeingRecorded;
        Film = film;
        Title = Name.Split(" {")[0];
        RecordingEnd end = RecordingFile.EndOf(Path);
        TimeSpan? length = Length = RecordingFile.LengthOf(Path);
        // A tape that played to its end is whole. Otherwise the film's running time tells, if it is known.
        IsWhole = note.Whole ?? (end == RecordingEnd.Tape || (film?.Minutes is { } minutes && length is { } recorded
            ? recorded.TotalMinutes >= minutes * 0.95
            : end == RecordingEnd.Unknown));
        Recorded = Exists ? File.GetCreationTime(Path) : Jobs.Select(j => j.Started.LocalDateTime).DefaultIfEmpty(DateTime.Now).Min();
        var facts = new List<string> { Recorded.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture) };
        if (length is { } time)
        {
            facts.Add(time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture));
        }

        if (Exists)
        {
            facts.Add($"{new FileInfo(Path).Length / 1e9:0.#} GB");
        }

        facts.Add(IsBeingRecorded ? "Being recorded" : !Exists ? "The recording was deleted. The master holds the same."
            : end switch
            {
                RecordingEnd.Tape => "Stopped at the end of the tape",
                RecordingEnd.You => "Stopped by you",
                RecordingEnd.Limit => "Stopped at the time limit",
                RecordingEnd.Disk => "Stopped because the disk was nearly full",
                RecordingEnd.Card => "Stopped when the card sent no more pictures",
                RecordingEnd.Unexpected => "Ended unexpectedly",
                _ => string.Empty,
            });
        Facts = string.Join(" · ", facts.Where(f => f.Length > 0));
        if (CanEdit || Choices.Count > 0)
        {
            FilmChoice[] choices = [new FilmChoice(null, "No film"), .. tapes.Select(t => new FilmChoice(t, $"{t.Title}{(t.Year is { } y ? $" ({y})" : string.Empty)}"))];
            if (!choices.Select(c => c.Text).SequenceEqual(Choices.Select(c => c.Text)))
            {
                Choices.Clear();
                foreach (FilmChoice choice in choices)
                {
                    Choices.Add(choice);
                }
            }

            Choice = Choices.FirstOrDefault(c => c.Tape?.Id == film?.Id);
        }

        Changed();
    }

    /// <summary>Puts the conversions of this recording in its list.</summary>
    internal void Show(IReadOnlyList<JobItem> jobs)
    {
        foreach (JobItem gone in Jobs.Except(jobs).ToList())
        {
            Jobs.Remove(gone);
        }

        foreach (JobItem job in jobs.Except(Jobs).OrderBy(j => j.Started))
        {
            Jobs.Insert(0, job);
        }

        Changed();
    }

    internal void Renamed(string path)
    {
        Path = path;
        OnPropertyChanged(nameof(Path));
        OnPropertyChanged(nameof(Name));
    }

    internal void Changed()
    {
        OnPropertyChanged(nameof(IsConverted));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanConvert));
        OnPropertyChanged(nameof(CanWatch));
        OnPropertyChanged(nameof(CanOpenLossless));
        OnPropertyChanged(nameof(WatchTip));
        OnPropertyChanged(nameof(CanShowFolder));
    }
}
