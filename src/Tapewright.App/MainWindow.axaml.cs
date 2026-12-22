using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    private const string PressPlay = "Press Play on the VCR, then Play below to watch";

    private readonly LivePicture[] _pictures = [new(), new()];
    private readonly SoundPlayer _player = new();
    private Task _showing = Task.CompletedTask;
    private int _next;
    private int _skipped;
    private readonly SoundAnalyser _recorded = new();
    private double _peak = SoundReading.Floor, _loudest = SoundReading.Floor;
    private int _dropped;
    private LivePicture? _latest;
    private readonly byte[] _sample = new byte[LiveFeed.PictureBytes];
    private readonly WatchViewModel _watching;
    private readonly LiveSession _session;
    private WatchWindow? _watch;
    private WindowState _before;
    private GridLength _sideWidth;
    private bool _isTheater, _isHearing, _isClosing, _isClosed;

    public MainWindow(LibraryViewModel library, ConversionsViewModel conversions, SetupViewModel setup, EncodingViewModel encoding)
    {
        InitializeComponent();
        Library.DataContext = library;
        Conversions.DataContext = conversions;
        Setup.DataContext = setup;
        Settings.DataContext = conversions.Settings;
        Settings.Encoding.DataContext = encoding;
        setup.Described += () =>
        {
            encoding.ShowAvailable();
            conversions.Settings.CanUseNvidia = Tapewright.App.Live.RecorderLauncher.Ffmpeg.Current?.Has("hevc_nvenc|h264_nvenc|av1_nvenc") != false;
        };
        library.RecordWanted += (tape, goThere) =>
        {
            Model.Choose(tape);
            if (goThere)
            {
                RecordTab.IsChecked = true;
            }
        };
        Question.Ask(conversions.Settings.Statistics);
        Settings.Ffmpeg.DataContext = setup;
        Settings.FfmpegWanted += () => OnChooseFfmpeg(null, new RoutedEventArgs());
        setup.Ready += () =>
        {
            if (_watching!.PlayAtStart && _session!.Watcher is null && !Model.IsRecording && !Model.IsBusy)
            {
                _session.Play();
            }
            else if (_session!.Watcher is null && !Model.IsRecording)
            {
                _watching.Message = PressPlay;
            }
        };
        LibraryTab.IsCheckedChanged += (_, _) =>
        {
            if (LibraryTab.IsChecked == true)
            {
                library.Opened();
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
        _watching.PropertyChanged += (_, _) => Hear();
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
                if (e.PropertyName == nameof(Model.Choice))
                {
                    _session.Simulate = Model.Choice?.IsSimulation == true;
                }
                else if (e.PropertyName == nameof(Model.IsBusy) && !Model.IsBusy)
                {
                    Dispatcher.UIThread.Post(() => WatchAgain()); // Once the rest of the change is known.
                }
            };
            bool makesFiles = conversions.Settings.Current.MakesFiles;
            conversions.Settings.PropertyChanged += (_, _) =>
            {
                if (makesFiles != conversions.Settings.Current.MakesFiles)
                {
                    makesFiles = !makesFiles;
                    Model.CheckSpace(); // Without copies, a tape needs much less room.
                }
            };
            Model.Client.Start();
            Model.RefreshChoices();
            conversionTimer.Start();
            _session.Simulate = Model.Choice?.IsSimulation == true;
            bool isReady = !setup.IsNeeded;
            _ = StartSetupAsync();
            if (_watching.PlayAtStart && isReady)
            {
                _session.Play();
            }
            else
            {
                _watching.Message = isReady ? PressPlay : "Looking for FFmpeg…";
            }

            async Task StartSetupAsync()
            {
                await setup.StartAsync();
                if (setup.IsNeeded)
                {
                    _watching.Message = "FFmpeg is missing. Set it up below first.";
                }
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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && Grips is not null)
        {
            Grips.IsVisible = WindowState == WindowState.Normal;
        }
    }

    private void OnFindFilm(object? sender, RoutedEventArgs e)
    {
        LibraryTab.IsChecked = true;
        Dispatcher.UIThread.Post(Library.StartSearch, DispatcherPriority.Background); // Once it is visible.
    }

    private void OnSeeFiles(object? sender, RoutedEventArgs e) => ConversionsTab.IsChecked = true;

    private async void OnChooseFfmpeg(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose ffmpeg.exe, version 5.1 or later",
            FileTypeFilter = [new FilePickerFileType("FFmpeg") { Patterns = ["ffmpeg.exe"] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } program)
        {
            await ((SetupViewModel)Setup.DataContext!).ChooseAsync(program);
        }
    }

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
        if (RecordTab.IsChecked != true || !Side.IsVisible)
        {
            return;
        }

        if ((_session.Watcher?.Analyser ?? (Model.IsRecording ? _recorded : null)) is { } sound)
        {
            SoundReading reading = sound.Read();
            _peak = Math.Max(reading.Peak.Left, reading.Peak.Right);
            _loudest = Math.Max(reading.TruePeak.Left, reading.TruePeak.Right);
            Picture.Show(reading);
            Bottom.Show(sound, reading);
            Model.ShowSound(reading.Track);
        }
        else
        {
            Model.ShowSound(SoundTrack.Unknown);
        }

        if (_session.Watcher is not { } watcher)
        {
            return;
        }

        if (_showing.IsCompleted && watcher.TrySample(_sample))
        {
            LivePicture picture = _pictures[_next++ % 2];
            _showing = SampleAsync();

            async Task SampleAsync()
            {
                await Task.Run(() => picture.Load(_sample));
                Picture.Show(picture);
                Scope.Show(picture);
                Bottom.Show(picture, watcher.Repeated);
            }
        }
    }

    // Goes on showing the tape once a recording has ended, or could not start.
    private void WatchAgain()
    {
        if (!Model.IsRecording && !Model.IsBusy && _watching.IsRecording)
        {
            _isHearing = false;
            Hear();
            Live.Clear();
            _session.GoOn();
        }
    }

    // Plays the sound of a recording, if it is switched on. Without a recording, the watcher does this.
    private void Hear()
    {
        _player.Volume = _watching.Loudness;
        if (!_isHearing || !_watching.IsSoundOn)
        {
            _player.Stop();
        }
        else if (!_player.Start())
        {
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
            Picture.Show(picture);
            Scope.Show(picture);
            Bottom.Show(picture, _dropped);
            Live.ShowRecording(picture.Pixels);
            _watch?.ShowRecording(picture.Pixels);
        }).GetTask();
    }

    // Runs on a background thread.
    private void ReceiveSound(byte[] block)
    {
        _recorded.Add(MemoryMarshal.Cast<byte, short>(block));
        _player.Play(block);
    }

    private void ShowStatus(RecorderStatus status)
    {
        if (status.Position < Model.Position)
        {
            // A new recording.
            Bottom.Tape.Clear();
            Bottom.Jitter.Clear();
            _recorded.Reset();
            _skipped = 0;
        }

        if (status.Finished is null && !_isHearing)
        {
            _isHearing = true;
            _watching.IsRecording = true;
            Hear();
        }

        Model.Show(status, _loudest, _latest?.Darkest ?? 0, _latest?.Brightest ?? 0, _skipped);
        _dropped = status.MissingFrames;
        Bottom.Jitter.Show(status.JitterMs);
        Bottom.Tape.Problems = status.Problems;
        if (_latest is not null && status.Finished is null)
        {
            Bottom.Tape.Add(status.Position, _latest, Math.Clamp(1 + (_peak / 60), 0, 1));
        }

        if (status.Finished is not null)
        {
            Picture.Clear();
            WatchAgain();
        }
    }
}
