using CommunityToolkit.Mvvm.ComponentModel;

namespace Tapewright.App.Watching;

/// <summary>The choices in the Watch window. Each is kept at once.</summary>
/// <param name="settings">Where they are kept.</param>
public sealed partial class WatchViewModel(SettingsViewModel settings) : ObservableObject
{
    public static IReadOnlyList<string> Sizes { get; } = ["Fit the window", "Fill the window", "Original size", "Double size"];

    public WatchSettings Current => settings.Watch;

    public int Size
    {
        get => (int)Current.Size;
        set => Change(Current with { Size = (PictureSize)Math.Max(0, value) });
    }

    public bool HideEdges
    {
        get => Current.HideEdges;
        set => Change(Current with { HideEdges = value });
    }

    public bool OriginalLines
    {
        get => Current.OriginalLines;
        set => Change(Current with { OriginalLines = value });
    }

    public bool ScanLines
    {
        get => Current.ScanLines;
        set => Change(Current with { ScanLines = value });
    }

    public bool OnTop
    {
        get => Current.OnTop;
        set => Change(Current with { OnTop = value });
    }

    public double Volume
    {
        get => Current.Volume;
        set => Change(Current with { Volume = Math.Clamp(value, 0, 100) });
    }

    public double PictureDelay
    {
        get => Current.PictureDelay;
        set => Change(Current with { PictureDelay = Math.Clamp(Math.Round(value / 10) * 10, -200, 300) });
    }

    public string PictureDelayText => PictureDelay == 0 ? "Sound and picture together" : $"Picture {Math.Abs(PictureDelay):0} ms {(PictureDelay > 0 ? "later" : "earlier")}";

    /// <summary>Gets or sets a value indicating whether the picture comes from a recording in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeSource), nameof(SourceText))]
    public partial bool IsRecording { get; set; }

    /// <summary>Gets a value indicating whether the choices that change what comes from the card can be used.</summary>
    public bool CanChangeSource => !IsRecording;

    public string SourceText => IsRecording ? "Recording" : "Watching only. Nothing is saved.";

    /// <summary>Gets or sets how well it is going, for anyone who wants to know.</summary>
    [ObservableProperty]
    public partial string Details { get; set; } = string.Empty;

    private void Change(WatchSettings changed)
    {
        settings.Watch = changed;
        OnPropertyChanged(string.Empty);
    }
}
