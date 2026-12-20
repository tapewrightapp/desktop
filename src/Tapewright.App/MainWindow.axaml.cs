using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Tapewright.App.Controls;
using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.App.Live;
using Tapewright.App.Watching;
using Tapewright.Core;

namespace Tapewright.App;

public sealed partial class MainWindow : Window
{
    private readonly LivePicture[] _pictures = [new(), new()];
    private readonly SoundPlayer _player = new();
    private Task _showing = Task.CompletedTask;
    private int _next;
    private int _skipped;
    private double _left, _right, _loudest;
    private LivePicture? _latest;
    private readonly byte[] _sample = new byte[LiveFeed.PictureBytes];
    private readonly WatchViewModel _watching;
    private readonly LiveSession _session;
    private WatchWindow? _watch;
    private WindowState _before;
    private GridLength _sideWidth;
    private bool _isTheater, _isHearing, _isClosing, _isClosed;

    public MainWindow(LibraryViewModel library, ConversionsViewModel conversions, SetupViewModel setup)
    {
        InitializeComponent();
        Library.DataContext = library;
        Conversions.DataContext = conversions;
        Setup.DataContext = setup;
        Settings.DataContext = conversions.Settings;
        ChooseFfmpeg.Click += async (_, _) =>
        {
            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose ffmpeg.exe, version 5.1 or later",
                FileTypeFilter = [new FilePickerFileType("FFmpeg") { Patterns = ["ffmpeg.exe"] }],
            });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } program)
            {
                setup.Choose(program);
            }
        };
        RecordTab.IsCheckedChanged += (_, _) =>
        {
            if (RecordTab.IsChecked == true)
            {
                Model.RefreshChoices();
            }
        };
        var conversionTimer = new DispatcherTimer(TimeSpan.FromSeconds(0.5), DispatcherPriority.Background, (_, _) =>
        {
            conversions.Update();
            ConversionsTab.Content = conversions.TabText;
        });
        _watching = new WatchViewModel(conversions.Settings);
        CardWarning.DataContext = _watching;
        _session = new LiveSession(_watching);
        _sideWidth = Desk.ColumnDefinitions[2].Width;
        Live.Attach(_session, _watching, isOwnWindow: false);
        SetMode(isFullScreen: false, isTheater: false);
        Live.FullScreenWanted += () => SetMode(WindowState != WindowState.FullScreen, _isTheater);
        Live.TheaterWanted += () => SetMode(isFullScreen: false, !_isTheater);
        Live.PopOutWanted += PopOut;
        _session.Changed += () =>
        {
            if (_session.Watcher is null)
            {
                Picture.Clear();
            }
        };
        _watching.PropertyChanged += (_, _) => _player.Volume = _watching.Loudness;
        _player.Volume = _watching.Loudness;
        KeyDown += OnKey;
        var sampleTimer = new DispatcherTimer(TimeSpan.FromSeconds(1 / 20.0), DispatcherPriority.Background, (_, _) => Sample());
        Opened += (_, _) =>
        {
            Model.LetGoOfCard = _session.LetGoAsync;
            Model.Client.StatusReceived += s => Dispatcher.UIThread.Post(() => ShowStatus(s));
            Model.Client.PictureReceived += ReceivePicture;
            Model.Client.SoundReceived += ReceiveSound;
            Model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Model.IsListening))
                {
                    Listen(Model.IsListening);
                }
                else if (e.PropertyName == nameof(Model.Choice))
                {
                    _session.Simulate = Model.Choice?.IsSimulation == true;
                }
                else if (e.PropertyName == nameof(Model.IsBusy) && !Model.IsBusy)
                {
                    Dispatcher.UIThread.Post(() => WatchAgain()); // Once the rest of the change is known.
                }
            };
            Model.Client.Start();
            Model.RefreshChoices();
            conversionTimer.Start();
            _session.Simulate = Model.Choice?.IsSimulation == true;
            if (_watching.PlayAtStart)
            {
                _session.Play();
            }
            else
            {
                _watching.Message = "Press Play to see the tape";
            }
        };
        Closing += async (_, e) =>
        {
            if (_isClosed)
            {
                return;
            }

            // The card must be let go of properly, or it can refuse to open again. That takes a moment.
            e.Cancel = true;
            if (_isClosing)
            {
                return;
            }

            _isClosing = true;
            Hide();
            conversionTimer.Stop();
            sampleTimer.Stop();
            _watch?.Close();
            Live.Detach();
            await _session.DisposeAsync();
            await Model.Client.DisposeAsync();
            _player.Dispose();
            _isClosed = true;
            Close();
        };
    }

    private RecordingViewModel Model => (RecordingViewModel)DataContext!;

    /// <summary>Moves the picture to a window of its own, or back.</summary>
    private void PopOut()
    {
        if (_watch is not null)
        {
            _watch.Close();
            return;
        }

        SetMode(isFullScreen: false, isTheater: false);
        Live.IsActive = false;
        _watch = new WatchWindow(_session, _watching);
        _watch.Closed += (_, _) =>
        {
            _watch = null;
            Live.IsActive = true;
        };
        _watch.Show();
    }

    // Full screen and theater mode both leave only the picture. Full screen also uses the whole screen.
    private void SetMode(bool isFullScreen, bool isTheater)
    {
        if (isFullScreen && WindowState != WindowState.FullScreen)
        {
            (_before, WindowState) = (WindowState, WindowState.FullScreen);
        }
        else if (!isFullScreen && WindowState == WindowState.FullScreen)
        {
            WindowState = _before;
        }

        _isTheater = isTheater;
        bool only = isFullScreen || isTheater;
        ColumnDefinition side = Desk.ColumnDefinitions[2];
        if (only && Side.IsVisible)
        {
            _sideWidth = side.Width;
        }

        Top.IsVisible = !isFullScreen;
        Root.RowDefinitions[0].Height = new GridLength(isFullScreen ? 0 : 56);
        Side.IsVisible = Splitter.IsVisible = Bottom.IsVisible = Picture.IsVisible = !only;
        side.MinWidth = only ? 0 : 300;
        side.Width = only ? new GridLength(0) : _sideWidth;
        Desk.Margin = only ? default : new Thickness(24, 4, 32, 22);
        Live.Margin = only ? default : new Thickness(14, 14, Stage.MeterSpace, 14);
        Live.ShowMode(isFullScreen, isTheater);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (RecordTab.IsChecked != true || e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        bool isFull = WindowState == WindowState.FullScreen;
        if (e.Key == Key.Escape && (isFull || _isTheater))
        {
            SetMode(isFullScreen: false, isTheater: _isTheater && isFull);
            e.Handled = true;
        }
        else if (Live.IsActive && (Live.IsKeyboardFocusWithin || e.Key == Key.F11))
        {
            e.Handled = Live.Press(e.Key);
        }
    }

    // Feeds the meters and the light around the picture while only watching.
    private void Sample()
    {
        if (_session.Watcher is not { } watcher || RecordTab.IsChecked != true || !Side.IsVisible)
        {
            return;
        }

        if (_showing.IsCompleted && watcher.TrySample(_sample))
        {
            (_left, _right) = watcher.Levels();
            LivePicture picture = _pictures[_next++ % 2];
            _showing = SampleAsync();

            async Task SampleAsync()
            {
                await Task.Run(() => picture.Load(_sample));
                Picture.Show(picture, Level(_left), Level(_right));
                Scope.Show(picture);
            }
        }
    }

    // Goes on showing the tape once a recording has ended, or could not start.
    private void WatchAgain()
    {
        if (!Model.IsRecording && !Model.IsBusy && _watching.IsRecording)
        {
            _isHearing = false;
            Live.Clear();
            Model.IsListening = false;
            _session.GoOn();
        }
    }

    private void Listen(bool on)
    {
        if (!on)
        {
            _player.Stop();
        }
        else if (!_player.Start())
        {
            Model.IsListening = false;
            Model.Message = "No speakers or headphones were found.";
        }
    }

    // Runs on a background thread. A busy window skips pictures instead of falling behind.
    private void ReceivePicture(byte[] pixels)
    {
        if (!_showing.IsCompleted)
        {
            Interlocked.Increment(ref _skipped);
            return;
        }

        LivePicture picture = _pictures[_next++ % 2];
        picture.Load(pixels);
        _showing = Dispatcher.UIThread.InvokeAsync(() =>
        {
            _latest = picture;
            Picture.Show(picture, Level(_left), Level(_right));
            Scope.Show(picture);
            Live.ShowRecording(picture.Pixels);
            _watch?.ShowRecording(picture.Pixels);
        }).GetTask();
    }

    // Runs on a background thread.
    private void ReceiveSound(byte[] block)
    {
        int left = 0, right = 0;
        ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(block);
        for (int i = 0; i < samples.Length; i += 2)
        {
            left = Math.Max(left, Math.Abs((int)samples[i]));
            right = Math.Max(right, Math.Abs((int)samples[i + 1]));
        }

        _left = left / 32768.0;
        _right = right / 32768.0;
        _loudest = Math.Max(_loudest, Math.Max(_left, _right));
        _player.Play(block);
    }

    private void ShowStatus(RecorderStatus status)
    {
        if (status.Position < Model.Position)
        {
            // A new recording.
            Timeline.Clear();
            Timing.Clear();
            _loudest = 0;
            _skipped = 0;
        }

        if (status.Finished is null && !_isHearing)
        {
            // Goes on with the sound if it was on. The switch beside the picture still works.
            _isHearing = true;
            _watching.IsRecording = true;
            Model.IsListening |= _watching.IsPlaying && _watching.Volume > 0;
        }

        Model.Show(status, _loudest, _latest?.Darkest ?? 0, _latest?.Brightest ?? 0, _skipped);
        Timing.Show(status.JitterMs);
        Timeline.Problems = status.Problems;
        if (_latest is not null && status.Finished is null)
        {
            Timeline.Add(status.Position, _latest, Level(Math.Max(_left, _right)));
        }

        if (status.Finished is not null)
        {
            Picture.Clear();
            WatchAgain();
        }
    }

    // Ears hear loudness in decibels. The meter covers the top 60.
    private static double Level(double peak) => peak <= 0 ? 0 : Math.Clamp(1 + (20 * Math.Log10(peak) / 60), 0, 1);
}
