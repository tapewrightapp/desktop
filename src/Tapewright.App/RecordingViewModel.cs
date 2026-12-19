using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.App.Demo;

namespace Tapewright.App;

/// <summary>Invented values for the mock-up. The recorder will supply real ones.</summary>
public sealed partial class RecordingViewModel : ObservableObject
{
    public IReadOnlyList<(TimeSpan At, int Frames)> Problems { get; } =
        [(new(0, 12, 31), 2), (new(0, 38, 5), 1)];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Clock), nameof(MissingFrames))]
    public partial TimeSpan Position { get; set; } = new(0, 47, 12);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(Status), nameof(Hint))]
    public partial bool IsRecording { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the tape's sound plays. The mock-up is silent.</summary>
    [ObservableProperty]
    public partial bool IsListening { get; set; }

    [ObservableProperty]
    public partial bool IsDiagnostics { get; set; }

    public IReadOnlyList<ReadingGroup> Diagnostics => Readings.Groups;

    internal DemoReadings Readings { get; } = new();

    public int MissingCount => Problems.Where(p => p.At <= Position).Sum(p => p.Frames);

    public string Clock => Position.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);

    public string MissingFrames => MissingCount.ToString(CultureInfo.CurrentCulture);

    public string Status => IsRecording ? "Recording" : "Stopped";

    public string ButtonText => IsRecording ? "Stop recording" : "Start recording";

    public string Hint => IsRecording
        ? "You can walk away. Recording stops by itself when the tape ends."
        : "Start recording, then press Play on the VCR.";

    [RelayCommand]
    private void ToggleDiagnostics() => IsDiagnostics = !IsDiagnostics;

    [RelayCommand]
    private void Toggle() => IsRecording = !IsRecording;
}
