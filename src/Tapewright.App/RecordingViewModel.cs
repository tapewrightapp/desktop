using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App;

/// <summary>What the Record screen shows, taken from a recorder running separately.</summary>
public sealed partial class RecordingViewModel(string liveName) : ObservableObject
{
    // Measured on real tapes, for estimating how much more will fit.
    private const double BytesPerHour = 25.8e9;

    private readonly LiveReadings _readings = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Clock))]
    public partial TimeSpan Position { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(Status), nameof(Hint))]
    public partial bool IsRecording { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    public partial string? Message { get; set; }

    /// <summary>Gets or sets a value indicating whether the tape's sound also plays.</summary>
    [ObservableProperty]
    public partial bool IsListening { get; set; }

    [ObservableProperty]
    public partial bool IsDiagnostics { get; set; }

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

    [ObservableProperty]
    public partial string SpaceLeft { get; set; } = "–";

    public IReadOnlyList<ReadingGroup> Diagnostics => _readings.Groups;

    public string Clock => Position.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);

    public string Status => IsRecording ? "Recording" : "Ready";

    public string ButtonText => IsBusy ? "One moment…" : IsRecording ? "Stop recording" : "Start recording";

    public string Hint => Message ?? (IsRecording
        ? "You can walk away. Recording stops by itself when the tape ends."
        : "Records a simulated tape for now, then deletes it.");

    internal LiveClient Client { get; } = new(liveName);

    /// <summary>Shows the latest measurements. Call on the interface's thread.</summary>
    internal void Show(RecorderStatus status, double loudest, int darkest, int brightest, int skipped)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        IsBusy = false;
        IsRecording = status.Finished is null;
        Message = status.Finished is null ? null : $"Finished: {status.Finished}.";
        Position = status.Position;
        PictureState = status.PictureSeen ? "Receiving" : "Waiting for the tape";
        MissingFrames = status.MissingFrames.ToString(c);
        HasMissingFrames = status.MissingFrames != 0;
        double offset = Math.Abs(status.SoundMinusClockMs);
        SoundSync = status.SoundGaps > 0
            ? $"{status.SoundGaps} {(status.SoundGaps == 1 ? "gap" : "gaps")}"
            : $"Within {Math.Max(1, Math.Ceiling(offset)).ToString("0", c)} ms";
        HasSoundProblem = status.SoundGaps > 0 || offset > 40;
        SpaceLeft = $"About {(status.FreeBytes / BytesPerHour).ToString("0", c)} hours";
        _readings.Update(status, loudest, darkest, brightest, skipped);
    }

    [RelayCommand]
    private void ToggleDiagnostics() => IsDiagnostics = !IsDiagnostics;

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
            RecorderLauncher.StartSimulation(
                liveName, 600, TapeFaults.MissingFrames | TapeFaults.RepeatedFrames | TapeFaults.SoundGap);
            await Task.Delay(TimeSpan.FromSeconds(15));
            if (IsBusy && !IsRecording)
            {
                IsBusy = false;
                Message = "The recorder did not start. FFmpeg may be missing.";
            }
        }
        catch (Exception problem) when (problem is Win32Exception or IOException or TimeoutException or InvalidOperationException)
        {
            IsBusy = false;
            Message = problem.Message;
        }
    }
}
