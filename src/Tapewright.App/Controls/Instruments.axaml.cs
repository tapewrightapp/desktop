using Avalonia.Controls;
using Avalonia.Input.Platform;
using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App.Controls;

/// <summary>The strip below the picture: the timeline for everyone, and measuring instruments for those who want them.</summary>
public sealed partial class Instruments : UserControl
{
    private static readonly int[] Spans = [10, 30, 120];

    private readonly AudioReadings _audio = new();
    private readonly VideoReadings _video = new();
    private SoundAnalyser? _sound;

    public Instruments()
    {
        InitializeComponent();
        AudioValues.ItemsSource = _audio.Groups;
        VideoValues.ItemsSource = _video.Groups;
        Span.SelectionChanged += (_, _) => Waveform.Seconds = Spans[Math.Max(0, Span.SelectedIndex)];
        Hold.IsCheckedChanged += (_, _) => Waveform.IsHeld = Spectrum.IsHeld = Hold.IsChecked == true;
        Restart.Click += (_, _) => _sound?.Reset();
        Parade.IsCheckedChanged += (_, _) => Monitor.IsParade = Parade.IsChecked == true;
        Copy.Click += async (_, _) =>
        {
            if (DataContext is RecordingViewModel model && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(Text(model.IsAudio ? _audio.Groups : model.IsVideo ? _video.Groups : model.Diagnostics));
            }
        };
    }

    internal TapeTimeline Tape => Timeline;

    internal FrameTimingGraph Jitter => Timing;

    internal void Show(SoundAnalyser sound, SoundReading reading)
    {
        _sound = sound;
        if (DataContext is RecordingViewModel { IsAudio: true })
        {
            _audio.Update(reading);
            Waveform.Show(sound);
            Spectrum.Show(sound);
        }
    }

    internal void Show(LivePicture picture, int dropped)
    {
        if (DataContext is RecordingViewModel { IsVideo: true })
        {
            _video.Update(picture, dropped);
            Monitor.Show(picture);
            Vector.Show(picture);
        }
    }

    private static string Text(IReadOnlyList<ReadingGroup> groups) =>
        string.Join("\n\n", groups.Select(g => g.Name + "\n" + string.Join('\n', g.Readings.Select(r => $"{r.Name}: {r.Value}"))));
}
