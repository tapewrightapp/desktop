using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.App.Live;
using Tapewright.Core;
using Tapewright.Library;

namespace Tapewright.App;

/// <summary>Something to record: a tape from the library, one that is not in it, or the built-in test.</summary>
public sealed record TapeChoice(Tape? Tape, string Text, bool IsSimulation = false);

/// <summary>What the Record screen shows, taken from a recorder running separately.</summary>
public sealed partial class RecordingViewModel(string liveName, LibraryViewModel library, ConversionsViewModel conversions) : ObservableObject
{
    private readonly LiveReadings _readings = new();

    /// <summary>Gets the user's choices.</summary>
    public SettingsViewModel Settings => conversions.Settings;

    private bool StopsByItself => Settings.Current is { JustRecord: false, StopAtEnd: true };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Clock), nameof(HasProgress))]
    public partial TimeSpan Position { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(Status), nameof(Hint), nameof(CanStartNow), nameof(CanStopNow))]
    [NotifyPropertyChangedFor(nameof(CanChoose), nameof(NeedsName), nameof(HasProgress), nameof(ShowsHint))]
    public partial bool IsRecording { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(CanStartNow), nameof(CanStopNow))]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint), nameof(ShowsHint))]
    public partial string? Message { get; set; }

    /// <summary>Gets the tapes to choose from.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TapeChoice> Choices { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint), nameof(Subtitle), nameof(NeedsName))]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    public partial TapeChoice? Choice { get; set; }

    public bool CanChoose => !IsRecording;

    public bool CanStartNow => !IsBusy && !IsRecording;

    public bool CanStopNow => !IsBusy && IsRecording;

    /// <summary>Gets a value indicating whether there is a recording to show numbers of, running or just ended.</summary>
    public bool HasProgress => IsRecording || Position > TimeSpan.Zero;

    /// <summary>Gets a value indicating whether to say what to do next. A problem with the folder comes first.</summary>
    public bool ShowsHint => IsRecording || Message is not null || FolderProblem is null;

    /// <summary>Gets a value indicating whether nothing more important than a tip needs the room.</summary>
    public bool HasRoomForAdvice => FolderProblem is null && SoundAdvice is null;

    /// <summary>Gets a value indicating whether to help with finding the film, so the files get its name.</summary>
    public bool NeedsName => !IsRecording && Choice is { Tape: null, IsSimulation: false };

    /// <summary>Gets or sets a value indicating whether a recording has just ended and its files are being made.</summary>
    [ObservableProperty]
    public partial bool HasFinished { get; set; }

    public string Subtitle => Choice switch
    {
        null => "Add your tape in the Library to name the files",
        { IsSimulation: true } => "A test pattern with planted faults",
        { Tape: null } => "Files will be named by date and time",
        { Tape: { Recorded: not null } } => "Already recorded. This makes another take.",
        { Tape: { Minutes: { } minutes } } => $"About {minutes} minutes",
        _ => "Not recorded yet",
    };

    public bool IsTimeline
    {
        get => Is(Instrument.Timeline);
        set => Open(Instrument.Timeline, value);
    }

    public bool IsAudio
    {
        get => Is(Instrument.Audio);
        set => Open(Instrument.Audio, value);
    }

    public bool IsVideo
    {
        get => Is(Instrument.Video);
        set => Open(Instrument.Video, value);
    }

    public bool IsDiagnostics
    {
        get => Is(Instrument.Diagnostics);
        set => Open(Instrument.Diagnostics, value);
    }

    public string InstrumentHelp => Settings.Instrument switch
    {
        Instrument.Audio => "Loudness, waveform and frequencies. Point at anything for a plain explanation.",
        Instrument.Video => "Brightness and color of the live frame. Point at anything for a plain explanation.",
        Instrument.Diagnostics => "How well the recording is going. Point at anything for a plain explanation.",
        _ => "The whole tape at a glance",
    };

    [ObservableProperty]
    public partial string PictureState { get; set; } = "–";

    [ObservableProperty]
    public partial string MissingFrames { get; set; } = "–";

    [ObservableProperty]
    public partial bool HasMissingFrames { get; set; }

    [ObservableProperty]
    public partial string SoundSync { get; set; } = "–";

    [ObservableProperty]
    public partial bool HasSoundProblem { get; set; }

    /// <summary>Gets or sets which of the tape's sound tracks is playing, in words.</summary>
    [ObservableProperty]
    public partial string SoundTrackText { get; set; } = "–";

    /// <summary>Gets or sets what to do about the sound track, or null if nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoomForAdvice))]
    public partial string? SoundAdvice { get; set; }

    [ObservableProperty]
    public partial string SpaceLeft { get; set; } = "–";

    public IReadOnlyList<ReadingGroup> Diagnostics => _readings.Groups;

    public string Clock => Position.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);

    public string Status => IsRecording ? "Recording" : "Ready";

    public string ButtonText => IsBusy ? "One moment…" : IsRecording ? "Stop recording" : "Start recording";

    public string Hint => Message ?? (IsRecording
        ? (StopsByItself ? "You can walk away. Recording stops by itself when the tape ends" : "Recording goes on until you press Stop")
            + (Settings.Current.MakesFiles ? ", and your files will be ready soon after." : ".")
        : Choice?.IsSimulation == true ? "Records a simulated tape, then deletes it."
        : "Rewind the tape, press this, then press Play on the VCR.");

    private string? _card;

    /// <summary>Lets go of the card before a recording starts. Set by the window.</summary>
    internal Func<Task> LetGoOfCard { get; set; } = () => Task.CompletedTask;

    internal LiveClient Client { get; } = new(liveName);

    /// <summary>Shows the latest measurements. Call on the interface's thread.</summary>
    internal void Show(RecorderStatus status, double loudest, int darkest, int brightest, int skipped)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        if (IsRecording && status.Finished is not null && Choice?.IsSimulation != true)
        {
            Settings.Statistics?.RecordingFinished(status, _card);
        }

        HasFinished = status.Finished is not null && Choice?.IsSimulation != true && Settings.Current.MakesFiles;
        IsBusy = false;
        IsRecording = status.Finished is null;
        Message = status.Finished is null ? null
            : (status.Finished switch
            {
                "end of tape" => "The tape has ended, and the recording is complete.",
                "stopped by you" => "You stopped the recording. Everything up to here is saved.",
                string reason => $"The recording ended early: {reason}. Everything up to there is saved.",
            })
                + (HasFinished ? " Your files are being made now." : string.Empty);
        Position = status.Position;
        PictureState = status.Finished is not null ? "–" : status.PictureSeen ? "Receiving" : "Waiting for the tape";
        MissingFrames = status.MissingFrames.ToString(c);
        HasMissingFrames = status.MissingFrames != 0;
        double offset = Math.Abs(status.SoundMinusClockMs);
        SoundSync = status.SoundGaps > 0
            ? $"{status.SoundGaps} {(status.SoundGaps == 1 ? "gap" : "gaps")}"
            : $"Within {Math.Max(1, Math.Ceiling(offset)).ToString("0", c)} ms";
        HasSoundProblem = status.SoundGaps > 0 || offset > 40;
        ShowSpace(status.FreeBytes);
        _readings.Update(status, loudest, darkest, brightest, skipped);
    }

    private bool _hadStereo;
    private TimeSpan? _stereoLost;

    /// <summary>Shows which sound track plays, and what to do if a better one may be there.</summary>
    internal void ShowSound(SoundTrack track)
    {
        if (!IsRecording)
        {
            (_hadStereo, _stereoLost) = (false, null);
        }
        else if (track == SoundTrack.Stereo)
        {
            (_hadStereo, _stereoLost) = (true, null);
        }
        else if (track != SoundTrack.Unknown && _hadStereo)
        {
            _stereoLost ??= Position;
        }

        SoundTrackText = AudioReadings.NameOf(track);
        SoundAdvice = !Settings.Current.VcrAdvice || track is SoundTrack.Unknown or SoundTrack.Stereo ? null
            : _stereoLost is { } lost
                ? $"The sound changed from stereo to mono at about {lost:h\\:mm\\:ss}. Check the VCR's audio button and tracking. Its heads may need cleaning."
            : track == SoundTrack.Linear
                ? "This is the tape's mono sound track. If the box says Hi-Fi or Stereo, press the VCR's audio button until left and right are both on."
                : "Both sides sound the same. Unless the film is mono, press the VCR's audio button until left and right are both on.";
    }

    /// <summary>Gets or sets what is wrong with where files go, before a recording starts.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsHint), nameof(HasRoomForAdvice))]
    public partial string? FolderProblem { get; set; }

    /// <summary>Gets or sets the button that uses a disk with more room, if there is one.</summary>
    [ObservableProperty]
    public partial string? RoomierText { get; set; }

    [RelayCommand]
    private void UseRoomierFolder()
    {
        if (conversions.RoomierFolder(Choice?.Tape?.Minutes) is { } better)
        {
            Settings.Folder = better.Folder;
            Message = null;
            CheckSpace();
        }
    }

    partial void OnChoiceChanged(TapeChoice? value) => CheckSpace();

    /// <summary>Looks whether the chosen tape fits, so that nobody finds out after rewinding it.</summary>
    internal void CheckSpace()
    {
        if (IsRecording)
        {
            return;
        }

        int? minutes = Choice?.Tape?.Minutes;
        ShowSpace(conversions.FreeBytes);
        FolderProblem = Choice?.IsSimulation == true ? null : conversions.SpaceProblem(minutes);
        RoomierText = FolderProblem is not null && conversions.RoomierFolder(minutes) is { } better ? $"Save to {better.Folder} ({better.Free / 1e9:N0} GB free)" : null;
    }

    /// <summary>Makes this the tape to record, unless another one is being recorded.</summary>
    internal void Choose(Tape tape)
    {
        if (!IsRecording && !IsBusy)
        {
            RefreshChoices();
            Choice = Choices.FirstOrDefault(c => c.Tape?.Id == tape.Id) ?? Choice;
            Message = null;
            HasFinished = false;
        }
    }

    private void ShowSpace(long? bytes) => SpaceLeft = bytes is null ? "–"
        : $"About {(bytes.Value / conversions.BytesPerHour).ToString("0.#", CultureInfo.CurrentCulture)} hours";

    /// <summary>Lists the tapes again, keeping the choice. Tapes still to record come first.</summary>
    internal void RefreshChoices()
    {
        if (IsRecording)
        {
            return;
        }

        long? chosen = Choice?.Tape?.Id;
        bool simulation = Choice?.IsSimulation == true, first = Choices.Count == 0;
        Choices =
        [
            .. library.Recordable.OrderBy(t => t.Recorded is not null).Select(t => new TapeChoice(t, t.Year is { } year ? $"{t.Title} ({year})" : t.Title)),
            new(null, "A tape not in the library"),
            new(null, "Simulated tape", true),
        ];
        Choice = Choices.FirstOrDefault(c => chosen is not null && c.Tape?.Id == chosen)
            ?? Choices.FirstOrDefault(c => c.Tape is null && !first && chosen is null && c.IsSimulation == simulation)
            ?? Choices[0];
        CheckSpace();
    }

    [RelayCommand]
    private void ToggleDiagnostics()
    {
        if (IsDiagnostics)
        {
            IsTimeline = true;
        }
        else
        {
            IsDiagnostics = true;
        }
    }

    private bool Is(Instrument instrument) => Settings.Instrument == instrument;

    // The button that is left also reports, as no longer chosen. Only the new one counts.
    private void Open(Instrument instrument, bool isChosen)
    {
        if (!isChosen || Is(instrument))
        {
            return;
        }

        Settings.Instrument = instrument;
        OnPropertyChanged(nameof(IsTimeline));
        OnPropertyChanged(nameof(IsAudio));
        OnPropertyChanged(nameof(IsVideo));
        OnPropertyChanged(nameof(IsDiagnostics));
        OnPropertyChanged(nameof(InstrumentHelp));
    }

    private bool CanToggle() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanToggle), AllowConcurrentExecutions = true)]
    private async Task ToggleAsync()
    {
        IsBusy = true;
        try
        {
            if (IsRecording)
            {
                await Client.RequestStopAsync();
                return; // The recorder's last message changes the screen.
            }

            _readings.Clear();
            Message = null;
            HasFinished = false;
            await LetGoOfCard();
            if (Choice?.IsSimulation == true)
            {
                RecorderLauncher.StartSimulation(
                    liveName, 600, TapeFaults.MissingFrames | TapeFaults.RepeatedFrames | TapeFaults.SoundGap);
            }
            else
            {
                if (conversions.SpaceProblem(Choice?.Tape?.Minutes) is not null)
                {
                    IsBusy = false;
                    CheckSpace(); // Says why.
                    Settings.Statistics?.RecordingFailed("noSpace", _card);
                    return;
                }

                (CaptureProfile source, _) = await Watching.CaptureSources.FindAsync(Settings.Watch.Source);
                _card = source.VideoDevice;
                string name = conversions.FreeName(Choice?.Tape?.PlexName ?? $"Tape {DateTime.Now:yyyy-MM-dd HH.mm}");
                string recording = conversions.RecordingPath(name);
                Core.Conversion.EncodingOptions encoding = Settings.Encoding.For(RecorderLauncher.Ffmpeg.Current);
                _readings.Codec = EncodingViewModel.RecordingName(encoding);
                Directory.CreateDirectory(Path.GetDirectoryName(recording)!);
                using System.Diagnostics.Process recorder = RecorderLauncher.StartRecording(liveName, source, recording, StopsByItself, encoding);
                for (int i = 0; i < 40 && !File.Exists(recording) && !recorder.HasExited; i++)
                {
                    await Task.Delay(250);
                }

                if (!File.Exists(recording))
                {
                    IsBusy = false;
                    bool isTaken = recorder.HasExited && recorder.ExitCode == 3;
                    Settings.Statistics?.RecordingFailed(isTaken ? "alreadyRecording" : "nothingArrived", _card);
                    Message = isTaken
                        ? "Another recording is already using the capture card."
                        : "Nothing arrived from the capture card. Check that it is plugged in and that no other program is using it.";
                    return;
                }

                if (Settings.Current.MakesFiles)
                {
                    conversions.Start(recording, name, Choice?.Tape);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(15));
            if (IsBusy && !IsRecording)
            {
                IsBusy = false;
                Message = "The recorder did not start. FFmpeg may be missing.";
                Settings.Statistics?.RecordingFailed("didNotStart", _card);
            }
        }
        catch (Exception problem) when (problem is Win32Exception or IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException)
        {
            IsBusy = false;
            Message = problem.Message;
            Settings.Statistics?.RecordingFailed(problem.GetType().Name, _card);
        }
    }
}
