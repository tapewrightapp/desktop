using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Tapewright.App.Conversions;
using Tapewright.App.Library;
using Tapewright.App.Live;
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
        Opened += (_, _) =>
        {
            Model.Client.StatusReceived += s => Dispatcher.UIThread.Post(() => ShowStatus(s));
            Model.Client.PictureReceived += ReceivePicture;
            Model.Client.SoundReceived += ReceiveSound;
            Model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Model.IsListening))
                {
                    Listen(Model.IsListening);
                }
            };
            Model.Client.Start();
            Model.RefreshChoices();
            conversionTimer.Start();
        };
        Closed += async (_, _) =>
        {
            conversionTimer.Stop();
            await Model.Client.DisposeAsync();
            _player.Dispose();
        };
    }

    private RecordingViewModel Model => (RecordingViewModel)DataContext!;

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
        }
    }

    // Ears hear loudness in decibels. The meter covers the top 60.
    private static double Level(double peak) => peak <= 0 ? 0 : Math.Clamp(1 + (20 * Math.Log10(peak) / 60), 0, 1);
}
