using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Shows the tape in a window of any size, whether or not it is being recorded.</summary>
public sealed partial class WatchWindow : Window
{
    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(3), NothingAfter = TimeSpan.FromSeconds(8);

    private readonly WatchViewModel _model;
    private readonly IReadOnlyList<string> _input;
    private readonly bool _isCard;
    private readonly DispatcherTimer _slow;
    private readonly SemaphoreSlim _changing = new(1);
    private Watcher? _watcher;
    private bool _originalLines, _closed;
    private WindowState _before;
    private long _moved = Stopwatch.GetTimestamp(), _startedAt, _measuredAt;
    private int _shownBefore;

    /// <param name="model">The user's choices.</param>
    /// <param name="input">What to watch when nothing is being recorded: the card, or a simulated tape.</param>
    /// <param name="isCard">Whether that is the real card.</param>
    public WatchWindow(WatchViewModel model, IReadOnlyList<string> input, bool isCard)
    {
        (_model, _input, _isCard) = (model, input, isCard);
        DataContext = model;
        InitializeComponent();
        Picture.Settings = model.Current;
        model.PropertyChanged += OnChoice;
        FullScreen.Click += (_, _) => ToggleFullScreen();
        Picture.DoubleTapped += (_, _) => ToggleFullScreen();
        Picture.PointerPressed += (_, e) =>
        {
            if (e.ClickCount == 1 && WindowState == WindowState.Normal && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(e);
            }
        };
        PointerMoved += (_, _) => ShowControls();
        PointerWheelChanged += (_, e) => model.Volume += e.Delta.Y * 5;
        KeyDown += OnKey;
        _slow = new DispatcherTimer(TimeSpan.FromSeconds(0.25), DispatcherPriority.Background, (_, _) => Look());
        _slow.Start();
        Closed += async (_, _) =>
        {
            _closed = true;
            _slow.Stop();
            model.PropertyChanged -= OnChoice;
            await StopAsync();
        };
    }

    /// <summary>Happens when the volume changes while a recording plays.</summary>
    internal event Action<float>? VolumeChanged;

    /// <summary>Starts taking pictures and sound from the card.</summary>
    internal async Task StartAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await EndAsync();
            if (_closed || _model.IsRecording)
            {
                Message.Text = "Waiting for the recording…";
                return;
            }

            _originalLines = _model.OriginalLines;
            Message.Text = "Starting…";
            _watcher = await Task.Run(() => new Watcher(_input, _isCard, _originalLines));
            _watcher.Sound.Volume = Loudness();
            (_shownBefore, _startedAt, _measuredAt) = (0, Stopwatch.GetTimestamp(), Stopwatch.GetTimestamp());
            Picture.Source = _watcher;
        }
        catch (Exception problem) when (problem is InvalidOperationException or Win32Exception or IOException)
        {
            Message.Text = problem.Message;
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Lets go of the card, so that something else can use it.</summary>
    internal async Task StopAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await EndAsync();
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Shows a picture from a recording in progress.</summary>
    internal void ShowRecording(byte[] pixels)
    {
        if (_watcher is null)
        {
            Picture.Show(pixels);
        }
    }

    private async Task EndAsync()
    {
        if (_watcher is { } watcher)
        {
            _watcher = null;
            Picture.Source = null;
            await Task.Run(async () => await watcher.DisposeAsync());
        }
    }

    private void Look()
    {
        Message.IsVisible = Picture.Shown == 0;
        bool idle = Stopwatch.GetElapsedTime(_moved) > HideAfter;
        if (idle && Controls.IsVisible && !Controls.IsPointerOver && !Controls.IsKeyboardFocusWithin)
        {
            Controls.IsVisible = false;
            Cursor = new Cursor(WindowState == WindowState.FullScreen ? StandardCursorType.None : StandardCursorType.Arrow);
        }

        double seconds = Stopwatch.GetElapsedTime(_measuredAt).TotalSeconds;
        if (seconds >= 2)
        {
            double rate = (Picture.Shown - _shownBefore) / seconds;
            (_shownBefore, _measuredAt) = (Picture.Shown, Stopwatch.GetTimestamp());
            _model.Details = _watcher is { } w && !double.IsNaN(w.Sound.Heard())
                ? $"{rate:0.0} pictures a second, {w.Pictures.Skipped} skipped, {w.Sound.Gaps} gaps in the sound, {w.Sound.Behind() * 1000:0} ms after the card, {(w.Pictures.Arrived - w.Sound.Heard()) * 1000:0} ms in hand, longest wait for the screen {Picture.LongestGap():0} ms"
                : $"{rate:0.0} pictures a second";
        }

        if (_watcher is { } watcher)
        {
            if (watcher.HasEnded || (watcher.Pictures.Arrived == 0 && Stopwatch.GetElapsedTime(_startedAt) > NothingAfter))
            {
                Picture.Source = null;
                Message.Text = "Nothing arrives from the capture card. Check that it is plugged in and that no other program is using it, then open this window again.";
            }
            else if (!watcher.Sound.HasDevice)
            {
                _model.Details += ". No speakers were found.";
            }
        }
    }

    private void OnChoice(object? sender, PropertyChangedEventArgs e)
    {
        Picture.Settings = _model.Current;
        if (_watcher is { } watcher)
        {
            watcher.Sound.Volume = Loudness();
            if (_originalLines != _model.OriginalLines)
            {
                _ = StartAsync();
            }
        }

        VolumeChanged?.Invoke(Loudness());
    }

    // Ears need large steps at the top and small ones at the bottom.
    internal float Loudness() => MathF.Pow((float)_model.Volume / 100, 2);

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.F or Key.F11: ToggleFullScreen(); break;
            case Key.Escape when WindowState == WindowState.FullScreen: ToggleFullScreen(); break;
            case Key.T: _model.OnTop = !_model.OnTop; break;
            case Key.M: _model.Volume = _model.Volume > 0 ? 0 : 100; break;
            default: return;
        }

        e.Handled = true;
    }

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _before;
        }
        else
        {
            (_before, WindowState) = (WindowState, WindowState.FullScreen);
        }

        FullScreen.Content = WindowState == WindowState.FullScreen ? "Leave full screen" : "Full screen";
    }

    private void ShowControls()
    {
        _moved = Stopwatch.GetTimestamp();
        Controls.IsVisible = true;
        Cursor = Cursor.Default;
    }
}
