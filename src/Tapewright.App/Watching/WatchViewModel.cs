using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>A device or socket to choose. One without an id or pin means that the app chooses.</summary>
public sealed record SourceItem(string Name, string? Id = null, int? Pin = null)
{
    public override string ToString() => Name;
}

/// <summary>One of the card's own picture controls. A change reaches the card at once.</summary>
/// <param name="card">The card.</param>
/// <param name="control">The control, as the driver described it.</param>
public sealed partial class CardControlItem(string card, CardControl control) : ObservableObject
{
    private int _value = control.Value;

    public string Name { get; } = control.Name;

    public bool IsUsual => _value == control.Default;

    public double Least { get; } = control.Least;

    public double Most { get; } = control.Most;

    public double Value
    {
        get => _value;
        set
        {
            int wanted = (int)Math.Round(value);
            if (wanted == _value)
            {
                return;
            }

            _value = wanted;
            OnPropertyChanged(string.Empty);
            _ = Task.Run(() => CaptureDevices.Set(card, control.Index, _value));
        }
    }

    public string Text => _value == control.Default ? $"{_value}, as usual" : $"{_value}, usually {control.Default}";

    public void Reset() => Value = control.Default;
}

/// <summary>The choices for watching. Each is kept at once.</summary>
/// <param name="settings">Where they are kept.</param>
public sealed partial class WatchViewModel(SettingsViewModel settings) : ObservableObject
{
    private static readonly SourceItem Automatic = new("Automatic"), AsItIs = new("As it is");

    private bool _filling;

    public static IReadOnlyList<string> Sizes { get; } = ["Fit", "Fill, cutting edges", "Original size", "Double size"];

    public static IReadOnlyList<string> CleanUps { get; } = ["No noise reduction", "Light noise reduction", "Strong noise reduction"];

    public WatchSettings Current => settings.Watch;

    public int Size
    {
        get => (int)Current.Size;
        set => Change(Current with { Size = (PictureSize)Math.Max(0, value) });
    }

    public int CleanUp
    {
        get => (int)Current.CleanUp;
        set => Change(Current with { CleanUp = (LiveCleanUp)Math.Max(0, value) });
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

    public bool ShowPerformance
    {
        get => Current.ShowPerformance;
        set => Change(Current with { ShowPerformance = value });
    }

    public bool PlayAtStart
    {
        get => Current.PlayAtStart;
        set => Change(Current with { PlayAtStart = value });
    }

    public bool OnTop
    {
        get => Current.OnTop;
        set => Change(Current with { OnTop = value });
    }

    public double Volume
    {
        get => Current.Volume;
        set
        {
            // Turning it up also ends the silence. The slider repeats its value at times, which means nothing.
            double wanted = Math.Clamp(value, 0, 100);
            if (wanted != Volume)
            {
                Change(Current with { Volume = wanted, IsMuted = Current.IsMuted && wanted < Volume });
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the tape can be heard, while watching and while recording.</summary>
    public bool IsSoundOn
    {
        get => !Current.IsMuted && Volume > 0;
        set
        {
            if (value != IsSoundOn)
            {
                Change(value ? Current with { IsMuted = false, Volume = Volume > 0 ? Volume : 100 } : Current with { IsMuted = true });
            }
        }
    }

    public string SoundText => IsSoundOn ? "Turn the sound off" : "Turn the sound on";

    /// <summary>Gets the volume as the speakers need it. Ears need large steps at the top and small ones at the bottom.</summary>
    public float Loudness => !IsSoundOn ? 0 : MathF.Pow((float)Volume / 100, 2);

    public double PictureDelay
    {
        get => Current.PictureDelay;
        set => Change(Current with { PictureDelay = Math.Clamp(Math.Round(value / 10) * 10, -200, 300) });
    }

    public string PictureDelayText => PictureDelay == 0 ? "A/V offset: none" : $"A/V offset: video {Math.Abs(PictureDelay):0} ms {(PictureDelay > 0 ? "later" : "earlier")}";

    public ObservableCollection<SourceItem> Videos { get; } = [Automatic];

    public ObservableCollection<SourceItem> Sounds { get; } = [Automatic];

    /// <summary>Gets the card's own picture controls.</summary>
    public ObservableCollection<CardControlItem> CardControls { get; } = [];

    public bool HasCardControls => CardControls.Count > 0;

    /// <summary>Gets a warning if recordings would differ from what the card usually sends.</summary>
    public string? CardWarning => CardControls.Where(c => !c.IsUsual).Select(c => c.Name).ToList() is { Count: > 0 } names
        ? $"Changed on the card: {string.Join(", ", names)}. This becomes part of every recording. Press Card to change it back." : null;

    public ObservableCollection<SourceItem> Sockets { get; } = [AsItIs];

    public SourceItem? Video
    {
        get => Videos.FirstOrDefault(v => v.Id == Current.Source.Video);
        set => Choose(value, s => s with { Video = value!.Id, Socket = null });
    }

    public SourceItem? Sound
    {
        get => Sounds.FirstOrDefault(v => v.Id == Current.Source.Sound);
        set => Choose(value, s => s with { Sound = value!.Id });
    }

    public SourceItem? Socket
    {
        get => Sockets.FirstOrDefault(v => v.Pin == Current.Source.Socket);
        set => Choose(value, s => s with { Socket = value!.Pin });
    }

    /// <summary>Gets or sets a value indicating whether the plain picture is shown beside the cleaned one.</summary>
    [ObservableProperty]
    public partial bool IsComparing { get; set; }

    /// <summary>Gets or sets where one ends and the other starts, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double CompareAt { get; set; } = 0.5;

    public bool CanCompare => CanCleanUp && Current.CleanUp != LiveCleanUp.Off;

    public bool CanCleanUp => !IsRecording && !OriginalLines;

    /// <summary>Gets or sets a value indicating whether the user wants the card to play.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayText))]
    public partial bool IsPlaying { get; set; }

    public string PlayText => IsPlaying ? "Stop" : "Play";

    /// <summary>Gets or sets a value indicating whether the picture comes from a recording in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeSource), nameof(CanCleanUp), nameof(CanCompare))]
    public partial bool IsRecording { get; set; }

    /// <summary>Gets a value indicating whether the choices that change what comes from the card can be used.</summary>
    public bool CanChangeSource => !IsRecording;

    /// <summary>Gets or sets what to say while there is no picture.</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = "The tape will appear here";

    /// <summary>Gets or sets how well it is going, for anyone who wants to know.</summary>
    [ObservableProperty]
    public partial string Performance { get; set; } = string.Empty;

    /// <summary>Gets what is being used, such as the card's name.</summary>
    public string UsedSource { get; private set; } = string.Empty;

    /// <summary>Gets the video device in use.</summary>
    internal string? UsedVideo { get; private set; }

    /// <summary>Looks which devices are connected.</summary>
    public async Task RefreshSourcesAsync()
    {
        (IReadOnlyList<CaptureDevice> videos, IReadOnlyList<CaptureDevice> sounds) = await Task.Run(() => (CaptureDevices.Video(), CaptureDevices.Sound()));
        _filling = true;
        Fill(Videos, videos, Current.Source.Video);
        Fill(Sounds, sounds, Current.Source.Sound);
        _filling = false;
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Reads the card's own picture controls.</summary>
    public async Task RefreshCardAsync()
    {
        CardControls.Clear();
        if (UsedVideo is { } card && await Task.Run(() => CaptureDevices.Ask(card)) is { } state)
        {
            CardControls.Clear();
            foreach (CardControl control in state.Controls)
            {
                var item = new CardControlItem(card, control);
                item.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CardWarning));
                CardControls.Add(item);
            }
        }

        OnPropertyChanged(nameof(HasCardControls));
        OnPropertyChanged(nameof(CardWarning));
    }

    [RelayCommand]
    private void ResetCard()
    {
        foreach (CardControlItem control in CardControls)
        {
            control.Reset();
        }
    }

    internal void Found(CaptureProfile profile, CardModes modes)
    {
        _filling = true;
        Sockets.Clear();
        string? now = modes.Sockets.FirstOrDefault(s => s.Pin == modes.CurrentPin)?.Name;
        Sockets.Add(now is null ? AsItIs : new SourceItem($"As it is ({NameOf(now)})"));
        foreach (CardSocket socket in modes.Sockets)
        {
            Sockets.Add(new SourceItem(NameOf(socket.Name), Pin: socket.Pin));
        }

        _filling = false;
        UsedVideo = profile.VideoDevice;
        UsedSource = $"{profile.VideoDevice}, {profile.Width} × {profile.Height}, {profile.PixelFormat}";
        OnPropertyChanged(string.Empty);
        _ = RefreshCardAsync();
    }

    private static string NameOf(string socket) => socket.Replace("Video Composite", "Composite", StringComparison.Ordinal);

    private static void Fill(ObservableCollection<SourceItem> items, IReadOnlyList<CaptureDevice> devices, string? chosen)
    {
        items.Clear();
        items.Add(Automatic);
        foreach (CaptureDevice device in devices)
        {
            items.Add(new SourceItem(device.Name, device.Id));
        }

        if (chosen is not null && !devices.Any(d => d.Id == chosen))
        {
            items.Add(new SourceItem($"{chosen} (not connected)", chosen));
        }
    }

    // A list reports "nothing chosen" while it is being filled.
    private void Choose(SourceItem? item, Func<SourceChoice, SourceChoice> change)
    {
        if (item is not null && !_filling)
        {
            Change(Current with { Source = change(Current.Source) });
        }
    }

    private void Change(WatchSettings changed)
    {
        if (changed != Current)
        {
            settings.Watch = changed;
            OnPropertyChanged(string.Empty);
        }
    }
}
