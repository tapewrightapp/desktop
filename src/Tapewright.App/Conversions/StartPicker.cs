using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Tapewright.App.Conversions;

/// <summary>A picture from the tape.</summary>
public sealed partial class TapeFrame(TimeSpan at, string label) : ObservableObject
{
    public TimeSpan At { get; } = at;

    public string Label { get; } = label;

    /// <summary>Gets or sets the picture, once it has been read.</summary>
    [ObservableProperty]
    public partial Bitmap? Picture { get; set; }
}

/// <summary>Lets the user say where the movie starts, by looking at pictures from the tape.</summary>
public sealed partial class StartPicker : ObservableObject
{
    // Movies often fade in, so a place is easier to recognise a little later.
    private static readonly TimeSpan Recognisable = TimeSpan.FromSeconds(3);
    private static readonly int[] Around = [-4, -2, 0, 2, 4];

    private readonly TimeSpan _first;
    private readonly TimeSpan _last;
    private readonly Func<TimeSpan, Task<Bitmap?>> _read;
    private int _shown;

    /// <param name="at">Where the movie starts now.</param>
    /// <param name="first">Where the tape's picture starts.</param>
    /// <param name="last">Where it ends.</param>
    /// <param name="places">Likely places.</param>
    /// <param name="read">Reads the picture at a time, or returns null if it cannot.</param>
    public StartPicker(TimeSpan at, TimeSpan first, TimeSpan last, IReadOnlyList<TimeSpan> places, Func<TimeSpan, Task<Bitmap?>> read)
    {
        (_first, _last, _read) = (first, last, read);
        Places = [.. places.Select(p => new TapeFrame(p, Write(p)))];
        Text = Write(at);
        _ = ReadPlacesAsync();
    }

    /// <summary>Gets places that follow a blank gap.</summary>
    public IReadOnlyList<TapeFrame> Places { get; }

    public bool HasPlaces => Places.Count > 0;

    /// <summary>Gets the pictures just before and after the chosen time.</summary>
    public ObservableCollection<TapeFrame> Frames { get; } = [];

    /// <summary>Gets or sets the chosen time, as the user typed it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Time), nameof(IsValid), nameof(Problem))]
    public partial string Text { get; set; }

    /// <summary>Gets the chosen time, or null if it cannot be used.</summary>
    public TimeSpan? Time => Read(Text) is { } time && time >= _first && time < _last ? time : null;

    public bool IsValid => Time is not null;

    public string? Problem => IsValid ? null : $"Type a time between {Write(_first)} and {Write(_last)}.";

    internal static string Write(TimeSpan time) => time.ToString(@"h\:mm\:ss\.f", CultureInfo.InvariantCulture);

    /// <summary>Reads "1:02:03.5", "10:22" or "45".</summary>
    internal static TimeSpan? Read(string text)
    {
        double seconds = 0;
        string[] parts = text.Split(':');
        foreach (string part in parts)
        {
            if (parts.Length > 3 || !double.TryParse(part, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out double value))
            {
                return null;
            }

            seconds = (seconds * 60) + value;
        }

        return seconds < 86400 ? TimeSpan.FromSeconds(seconds) : null;
    }

    partial void OnTextChanged(string value) => _ = ShowAsync();

    [RelayCommand]
    private void Move(string seconds)
    {
        TimeSpan to = (Time ?? _first) + TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture));
        Text = Write(to < _first ? _first : to >= _last ? _last - TimeSpan.FromSeconds(1) : to);
    }

    [RelayCommand]
    private void Choose(TapeFrame place) => Text = place.Label;

    private async Task ShowAsync()
    {
        int turn = ++_shown;
        if (Time is not { } time)
        {
            return;
        }

        await Task.Delay(150); // While a button is pressed quickly, only the last time matters.
        if (turn != _shown)
        {
            return;
        }

        TapeFrame[] frames = [.. Around.Select(s => new TapeFrame(time + TimeSpan.FromSeconds(s), s == 0 ? "Start" : $"{s:+0;−0} s")).Where(f => f.At >= TimeSpan.Zero)];
        Bitmap?[] pictures = await Task.WhenAll(frames.Select(f => _read(f.At)));
        if (turn != _shown)
        {
            return;
        }

        Frames.Clear();
        foreach ((TapeFrame frame, Bitmap? picture) in frames.Zip(pictures))
        {
            frame.Picture = picture;
            Frames.Add(frame);
        }
    }

    private async Task ReadPlacesAsync()
    {
        foreach (TapeFrame place in Places)
        {
            place.Picture = await _read(place.At + Recognisable);
        }
    }
}
