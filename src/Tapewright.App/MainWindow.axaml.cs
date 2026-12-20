using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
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
    private WatchWindow? _watch;
    private bool? _listenedBefore;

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
        Watch.Click += (_, _) => OpenWatch();
        Picture.DoubleTapped += (_, _) => OpenWatch();
        Opened += (_, _) =>
        {
            Model.LetGoOfCard = async () =>
            {
                if (_watch is { } watch)
                {
                    ((WatchViewModel)watch.DataContext!).IsRecording = true;
                    await watch.StopAsync();
                }
            };
            Model.Client.StatusReceived += s => Dispatcher.UIThread.Post(() => ShowStatus(s));
            Model.Client.PictureReceived += ReceivePicture;
            Model.Client.SoundReceived += ReceiveSound;
            Model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Model.IsListening))
                {
                    Listen(Model.IsListening);
                }
                else if (e.PropertyName == nameof(Model.IsBusy) && !Model.IsBusy)
                {
                    Dispatcher.UIThread.Post(() => WatchAgain()); // Once the rest of the change is known.
                }
            };
            Model.Client.Start();
            Model.RefreshChoices();
            conversionTimer.Start();
        };
        Closed += async (_, _) =>
        {
            conversionTimer.Stop();
            _watch?.Close();
            await Model.Client.DisposeAsync();
            _player.Dispose();
        };
    }

    private RecordingViewModel Model => (RecordingViewModel)DataContext!;

    // The card serves one program at a time. During a recording, the window shows what the recorder passes on.
    private void OpenWatch()
    {
        if (_watch is not null)
        {
            _watch.Activate();
            return;
        }

        var model = new WatchViewModel(Model.Settings) { IsRecording = Model.IsRecording || Model.IsBusy };
        bool isCard = Model.Choice?.IsSimulation != true;
        _watch = new WatchWindow(model, isCard ? FfmpegCaptureArguments.CardInput(CaptureProfile.GvUsb2Ntsc) : SimulatedTape.Input(600), isCard);
        _watch.VolumeChanged += v => _player.Volume = v;
        _player.Volume = _watch.Loudness();
        _watch.Closed += (_, _) =>
        {
            _watch = null;
            _player.Volume = 1;
            ListenAsBefore();
        };
        _watch.Show();
        _ = _watch.StartAsync();
    }

    // Goes on showing the tape once a recording has ended, or could not start.
    private void WatchAgain()
    {
        if (!Model.IsRecording && !Model.IsBusy && _watch is { DataContext: WatchViewModel { IsRecording: true } after } watch)
        {
            after.IsRecording = false;
            ListenAsBefore();
            _ = watch.StartAsync();
        }
    }

    private void ListenAsBefore()
    {
        if (_listenedBefore is { } before)
        {
            _listenedBefore = null;
            Model.IsListening = before;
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

        if (_watch?.DataContext is WatchViewModel { } watching && status.Finished is null)
        {
            watching.IsRecording = true;
            if (_listenedBefore is null)
            {
                _listenedBefore = Model.IsListening; // The Watch window has sound too.
                Model.IsListening = true;
            }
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
