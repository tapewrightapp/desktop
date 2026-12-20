using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Threading;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Keeps the card playing, whichever window shows it. Used only on the thread of the windows.</summary>
internal sealed class LiveSession : IAsyncDisposable
{
    private const string Stopped = "Stopped. Other programs can use the capture card now.";

    private static readonly TimeSpan TryAgainAfter = TimeSpan.FromSeconds(4), SilentAfter = TimeSpan.FromSeconds(8);

    private readonly WatchViewModel _model;
    private readonly DispatcherTimer _timer;
    private readonly SemaphoreSlim _changing = new(1);
    private (bool OriginalLines, LiveCleanUp CleanUp, SourceChoice Source, bool Simulate) _playing;
    private bool _wanted, _simulate, _closed;
    private long _triedAt, _arrivedAt;
    private double _arrived;

    public LiveSession(WatchViewModel model)
    {
        _model = model;
        model.PropertyChanged += OnChoice;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Look());
        _timer.Start();
    }

    /// <summary>Happens when <see cref="Watcher"/> changes.</summary>
    public event Action? Changed;

    /// <summary>Gets what is playing, or null.</summary>
    public Watcher? Watcher { get; private set; }

    /// <summary>Gets or sets a value indicating whether a simulated tape plays instead of the card.</summary>
    public bool Simulate
    {
        get => _simulate;
        set
        {
            if (_simulate != value)
            {
                _simulate = value;
                _ = RestartAsync();
            }
        }
    }

    public void Play()
    {
        _wanted = true;
        _model.IsPlaying = true;
        _model.Message = "Starting…";
        _ = StartAsync();
    }

    /// <summary>Lets go of the card until <see cref="Play"/>, so that another program can use it.</summary>
    public Task StopAsync()
    {
        _wanted = false;
        _model.IsPlaying = false;
        _model.Message = Stopped;
        return EndAsync();
    }

    /// <summary>Lets go of the card for a recording.</summary>
    public Task LetGoAsync()
    {
        _model.IsRecording = true;
        _model.Message = "Waiting for the recording…";
        return EndAsync();
    }

    /// <summary>Goes on after a recording, if it was playing before.</summary>
    public void GoOn()
    {
        _model.IsRecording = false;
        _model.Message = _wanted ? "Starting…" : Stopped;
        _ = StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _closed = true;
        _timer.Stop();
        _model.PropertyChanged -= OnChoice;
        await EndAsync();
    }

    private async Task StartAsync()
    {
        await _changing.WaitAsync();
        try
        {
            if (Watcher is not null || !_wanted || _model.IsRecording || _closed)
            {
                return;
            }

            // The last session's pictures take up a lot of memory, and nothing else here would make .NET look for it.
            GC.Collect(2, GCCollectionMode.Forced, blocking: false);
            _triedAt = Stopwatch.GetTimestamp();
            WatchSettings now = _model.Current;
            _playing = (now.OriginalLines, now.CleanUp, now.Source, _simulate);
            bool isCard = !_simulate;
            Watcher started = await Task.Run(async () =>
            {
                IReadOnlyList<string> input = SimulatedTape.Input(3600);
                if (isCard)
                {
                    (CaptureProfile profile, CardModes modes) = await CaptureSources.FindAsync(now.Source);
                    input = FfmpegCaptureArguments.CardInput(profile);
                    Dispatcher.UIThread.Post(() => _model.Found(profile, modes));
                }

                return new Watcher(input, isCard, now.OriginalLines, now.CleanUp);
            });
            if (_closed || _model.IsRecording || !_wanted)
            {
                await Task.Run(async () => await started.DisposeAsync());
                return;
            }

            Watcher = started;
            started.Sound.Volume = _model.Loudness;
            (_arrived, _arrivedAt) = (0, Stopwatch.GetTimestamp());
            _model.Message = isCard && AppInfo.IsInstalled
                ? "Starting… If Windows asks to use your camera, choose Yes. It counts a capture card as a camera, and Tapewright uses no other."
                : "Starting…";
            Changed?.Invoke();
        }
        catch (Exception problem) when (problem is InvalidOperationException or Win32Exception or IOException)
        {
            _triedAt = Stopwatch.GetTimestamp();
            _model.Message = problem.Message;
        }
        finally
        {
            _changing.Release();
        }
    }

    private async Task EndAsync()
    {
        await _changing.WaitAsync();
        try
        {
            if (Watcher is { } watcher)
            {
                Watcher = null;
                Changed?.Invoke();
                await Task.Run(async () => await watcher.DisposeAsync());
            }
        }
        finally
        {
            _changing.Release();
        }
    }

    private async Task RestartAsync()
    {
        await EndAsync();
        await StartAsync();
    }

    // Once a second.
    private void Look()
    {
        if (Watcher is { } watcher)
        {
            if (!_simulate && CaptureCard.IsSpokenFor)
            {
                // The command line or another window starts a recording. It will show here by itself.
                _model.Message = "Waiting for the recording…";
                _triedAt = Stopwatch.GetTimestamp();
                _ = EndAsync();
            }
            else if (watcher.Pictures.Arrived != _arrived)
            {
                (_arrived, _arrivedAt) = (watcher.Pictures.Arrived, Stopwatch.GetTimestamp());
            }
            else if (watcher.HasEnded || Stopwatch.GetElapsedTime(_arrivedAt) > SilentAfter)
            {
                _model.Message = "Nothing arrives from the capture card. Check that it is plugged in and that no other program is using it. This tries again by itself."
                    + (AppInfo.IsInstalled ? "\n\nWindows counts a capture card as a camera. In Windows Settings, under Privacy & security, Camera, Tapewright must be on." : string.Empty);
                _triedAt = Stopwatch.GetTimestamp();
                _ = EndAsync();
            }
        }
        else if (_wanted && !_model.IsRecording && _changing.CurrentCount > 0 && (_simulate || !CaptureCard.IsSpokenFor) && Stopwatch.GetElapsedTime(_triedAt) > TryAgainAfter)
        {
            _ = StartAsync();
        }
    }

    private void OnChoice(object? sender, PropertyChangedEventArgs e)
    {
        if (Watcher is { } watcher)
        {
            watcher.Sound.Volume = _model.Loudness;
        }

        WatchSettings now = _model.Current;
        (bool, LiveCleanUp, SourceChoice, bool) wanted = (now.OriginalLines, now.CleanUp, now.Source, _simulate);
        if (wanted != _playing && _wanted && !_model.IsRecording)
        {
            _playing = wanted;
            _ = RestartAsync();
        }
    }
}
