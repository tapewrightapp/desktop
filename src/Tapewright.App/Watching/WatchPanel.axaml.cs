using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>The picture and everything that controls it, for the main window or one of its own.</summary>
public sealed partial class WatchPanel : UserControl
{
    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(3);

    private readonly DispatcherTimer _timer;
    private LiveSession? _session;
    private bool _isActive = true, _isDragging;
    private long _moved = Stopwatch.GetTimestamp(), _measuredAt = Stopwatch.GetTimestamp();
    private int _shownBefore;
    private TimeSpan _workBefore;
    private string _signal = string.Empty;
    private Task _asking = Task.CompletedTask;

    public WatchPanel()
    {
        InitializeComponent();
        Picture.DoubleTapped += (_, _) => FullScreenWanted?.Invoke();
        FullScreen.Click += (_, _) => FullScreenWanted?.Invoke();
        Theater.Click += (_, _) => TheaterWanted?.Invoke();
        PopOut.Click += (_, _) => PopOutWanted?.Invoke();
        BringBack.Click += (_, _) => PopOutWanted?.Invoke();
        PlayStop.Click += (_, _) => PlayOrStop();
        Mute.Click += (_, _) => Model.IsSoundOn = !Model.IsSoundOn;
        Source.Click += async (_, _) => await Model.RefreshSourcesAsync();
        Card.Click += async (_, _) => await Model.RefreshCardAsync();
        SavePicture.Click += async (_, _) => await SaveAsync();
        Picture.PointerPressed += (_, e) =>
        {
            Focus();
            if (!e.GetCurrentPoint(Picture).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (IsComparing)
            {
                _isDragging = true;
                Compare(e);
            }
            else if (e.ClickCount == 1)
            {
                Dragged?.Invoke(e);
            }
        };
        Picture.PointerReleased += (_, _) => _isDragging = false;
        PointerMoved += (_, e) =>
        {
            ShowControls();
            if (_isDragging && IsComparing)
            {
                Compare(e);
            }
        };
        PointerWheelChanged += (_, e) =>
        {
            Model.Volume += e.Delta.Y * 5;
            ShowControls();
        };
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(0.25), DispatcherPriority.Background, (_, _) => Look());
        _timer.Stop();
        SizeChanged += (_, _) => Dispatcher.UIThread.Post(Arrange);
    }

    internal event Action? FullScreenWanted, TheaterWanted, PopOutWanted;

    /// <summary>Happens when the user drags the picture.</summary>
    internal event Action<PointerPressedEventArgs>? Dragged;

    /// <summary>Gets or sets a value indicating whether this panel shows the picture, and not another one.</summary>
    internal bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            BringBack.IsVisible = !value;
            UseSource();
            ShowControls();
            Look();
        }
    }

    private WatchViewModel Model => (WatchViewModel)DataContext!;

    private bool IsComparing => Model.IsComparing && Model.CanCompare;

    /// <summary>Connects the panel.</summary>
    /// <param name="session">What plays.</param>
    /// <param name="model">The user's choices.</param>
    /// <param name="isOwnWindow">Whether the panel has a window to itself.</param>
    internal void Attach(LiveSession session, WatchViewModel model, bool isOwnWindow)
    {
        (_session, DataContext) = (session, model);
        Theater.IsVisible = !isOwnWindow;
        OnTop.IsVisible = isOwnWindow;
        Label(PopOut, isOwnWindow ? "PopInIcon" : "PopOutIcon", isOwnWindow ? "Back to main window" : "Pop out", "Pop out: moves the picture to a window of its own.");
        session.Changed += UseSource;
        model.PropertyChanged += OnChoice;
        UseSource();
        Arrange();
        _timer.Start();
    }

    internal void Detach()
    {
        _timer.Stop();
        _session!.Changed -= UseSource;
        Model.PropertyChanged -= OnChoice;
        Picture.Source = null;
    }

    /// <summary>Says whether the window is in full screen or theater mode.</summary>
    internal void ShowMode(bool isFullScreen, bool isTheater)
    {
        Label(FullScreen, isFullScreen ? "LeaveFullScreenIcon" : "FullScreenIcon", isFullScreen ? "Leave full screen" : "Full screen", "Full screen. F does the same, or double-click the picture. Esc leaves it.");
        Label(Theater, "TheaterIcon", isTheater ? "Leave theater" : "Theater", "Theater: hides everything but the picture, inside this window. T does the same.");
        Picture.HasBackground = isFullScreen || isTheater || !Theater.IsVisible;
        Picture.InvalidateVisual();
    }

    /// <summary>Shows a picture from a recording in progress.</summary>
    internal void ShowRecording(byte[] pixels)
    {
        if (_isActive && _session?.Watcher is null)
        {
            Picture.Show(pixels);
        }
    }

    /// <summary>Takes away the last picture.</summary>
    internal void Clear() => UseSource();

    /// <summary>Handles a key, and returns whether it meant something.</summary>
    internal bool Press(Key key)
    {
        switch (key)
        {
            case Key.F or Key.F11: FullScreenWanted?.Invoke(); break;
            case Key.T when Theater.IsVisible: TheaterWanted?.Invoke(); break;
            case Key.M: Model.IsSoundOn = !Model.IsSoundOn; break;
            case Key.S: _ = SaveAsync(); break;
            default: return false;
        }

        ShowControls();
        return true;
    }

    // The name is for screen readers, and for the tip while it says how to get back.
    private static void Label(Button button, string icon, string name, string tip)
    {
        button.Content = new PathIcon { Data = (Geometry)Application.Current!.FindResource(icon)! };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name.StartsWith("Leave", StringComparison.Ordinal) || name.StartsWith("Back", StringComparison.Ordinal) ? name : tip);
    }

    private async Task SaveAsync()
    {
        string text = "There is no frame to save.";
        try
        {
            if (await Picture.TakePngAsync() is { } png)
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Tapewright");
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, $"Tape {DateTime.Now:yyyy-MM-dd HH.mm.ss.fff}.png");
                await File.WriteAllBytesAsync(file, png);
                text = "Saved in the Tapewright folder in Pictures";
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            text = problem.Message;
        }

        (NoticeText.Text, Notice.IsVisible) = (text, true);
        await Task.Delay(3000);
        Notice.IsVisible = false;
    }

    private void PlayOrStop()
    {
        if (Model.IsPlaying)
        {
            _ = _session!.StopAsync();
        }
        else
        {
            _session!.Play();
        }
    }

    private void UseSource()
    {
        Picture.Source = _isActive ? _session?.Watcher : null;
        (_shownBefore, _workBefore, _measuredAt) = (0, default, Stopwatch.GetTimestamp());
    }

    private void OnChoice(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WatchViewModel.Performance))
        {
            Arrange();
        }
    }

    private void Arrange()
    {
        if (DataContext is not WatchViewModel model)
        {
            return;
        }

        if (Picture.Settings != model.Current)
        {
            Picture.Settings = model.Current;
        }

        double? at = IsComparing ? model.CompareAt : null;
        if (Picture.CompareAt != at)
        {
            Picture.CompareAt = at;
        }

        Tags.IsVisible = IsComparing && _isActive;
        Picture.Cursor = IsComparing ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
        Rect screen = Picture.Screen.Intersect(new Rect(Picture.Bounds.Size));
        Canvas.SetLeft(Before, screen.X + 12);
        Canvas.SetTop(Before, screen.Y + 12);
        Canvas.SetLeft(After, screen.Right - 62);
        Canvas.SetTop(After, screen.Y + 12);
        Readout.Margin = new Thickness(screen.X + 12, screen.Y + (Tags.IsVisible ? 50 : 12), 0, 0);
    }

    private void Compare(PointerEventArgs e)
    {
        Rect screen = Picture.Screen;
        if (screen.Width > 0)
        {
            Model.CompareAt = Math.Clamp((e.GetPosition(Picture).X - screen.X) / screen.Width, 0, 1);
        }
    }

    private void ShowControls()
    {
        _moved = Stopwatch.GetTimestamp();
        Controls.IsVisible = _isActive;
        Controls.Opacity = 1;
        if (!IsComparing)
        {
            Picture.Cursor = Cursor.Default;
        }
    }

    private void Look()
    {
        Placeholder.IsVisible = Picture.Shown == 0 || !_isActive;
        bool hasMenu = Source.Flyout?.IsOpen == true || PictureMenu.Flyout?.IsOpen == true || Card.Flyout?.IsOpen == true;
        bool isIdle = Stopwatch.GetElapsedTime(_moved) > HideAfter && Picture.Shown > 0 && !Controls.IsPointerOver && !Controls.IsKeyboardFocusWithin && !hasMenu;
        if (!isIdle && Controls.Opacity == 0)
        {
            ShowControls(); // The keyboard reached them.
        }
        else if (isIdle && Controls.Opacity > 0)
        {
            // Only out of sight, so that the keyboard and screen readers still find them.
            Controls.Opacity = 0;
            if (!IsComparing && Picture.HasBackground)
            {
                Picture.Cursor = new Cursor(StandardCursorType.None);
            }
        }

        double seconds = Stopwatch.GetElapsedTime(_measuredAt).TotalSeconds;
        if (_isActive && seconds >= 1)
        {
            Measure(seconds);
        }
    }

    private void Measure(double seconds)
    {
        int shown = Picture.Shown;
        double rate = Math.Max(0, shown - _shownBefore) / seconds, gap = Picture.LongestGap();
        (_shownBefore, _measuredAt) = (shown, Stopwatch.GetTimestamp());
        if (_session?.Watcher is not { } watcher)
        {
            Model.Performance = Model.IsRecording ? $"Recording. {rate:0.0} fps shown here.\nThe recording itself has every frame." : "Not playing";
            return;
        }

        TimeSpan work = watcher.Work;
        double load = _workBefore == default ? 0 : (work - _workBefore).TotalSeconds / seconds / Environment.ProcessorCount;
        _workBefore = work;
        if (Model.ShowPerformance && _asking.IsCompleted && !_session.Simulate && Model.UsedVideo is { } id)
        {
            _asking = AskCardAsync(id);
        }

        double behind = watcher.Sound.Behind();
        if (double.IsNaN(behind))
        {
            Model.Performance = "Starting";
            return;
        }

        Model.Performance = string.Join('\n', new[]
        {
            _session.Simulate ? "Simulated tape" : Model.UsedSource,
            _session.Simulate ? null : _signal,
            $"{rate:0.0} fps shown, {watcher.Pictures.Skipped} frames skipped here",
            $"{watcher.Repeated} frames dropped by the card",
            $"{behind * 1000:0} ms latency from card to screen and speakers",
            $"{watcher.Sound.Gaps} audio underruns, resampled by {watcher.Sound.Correction * 100:+0.00;-0.00;0.00}%",
            $"{gap:0} ms longest frame time",
            $"{load:P1} CPU for decoding and deinterlacing",
        }.Where(l => !string.IsNullOrEmpty(l)));
    }

    private async Task AskCardAsync(string id)
    {
        CardState? state = await Task.Run(() => CaptureDevices.Ask(id));
        _signal = state?.HasSignal switch
        {
            true => state.Standard switch { 1 => "Signal found, NTSC", { } other => $"Signal found, standard {other}", _ => "Signal found" },
            false => "No signal. Is the VCR on?",
            null => string.Empty,
        };
        await Task.Delay(3000);
    }
}
