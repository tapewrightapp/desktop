using System.Diagnostics;

namespace Tapewright.Core.Conversion;

/// <summary>Keeps track of the steps, and writes them to a file for the app twice a second.</summary>
internal sealed class ConversionProgress : IAsyncDisposable
{
    private readonly Lock _lock = new();
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow;
    private readonly List<ConversionStep> _steps = [];
    private readonly List<string> _log = [];
    private readonly List<string> _files = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly string _title;
    private readonly long? _tapeId;
    private readonly string? _path;
    private readonly Action<string>? _say;
    private readonly Task _writing;
    private string? _problem;
    private bool _finished;

    public ConversionProgress(string title, long? tapeId, string? path, Action<string>? say)
    {
        (_title, _tapeId, _path, _say) = (title, tapeId, path, say);
        _writing = WriteAsync();
    }

    /// <summary>Happens when the app asks for the work to stop, by putting a file beside the status file.</summary>
    public event Action? StopRequested;

    /// <summary>Gets or sets how much tape there is so far.</summary>
    public TimeSpan Length { get; set; }

    /// <summary>Gets or sets a value indicating whether the tape is still being recorded.</summary>
    public bool IsRecording { get; set; }

    /// <summary>Gets or sets what the checks found.</summary>
    public TapeReport? Report { get; set; }

    public ConversionStep Add(string name)
    {
        lock (_lock)
        {
            _steps.Add(new ConversionStep(name, this));
            return _steps[^1];
        }
    }

    public void Log(string line)
    {
        lock (_lock)
        {
            _log.Add($"{DateTime.Now:HH:mm:ss}  {line}");
        }

        _say?.Invoke(line);
    }

    public void AddFile(string path)
    {
        lock (_lock)
        {
            if (!_files.Contains(path))
            {
                _files.Add(path);
            }
        }
    }

    public void Finish(string? problem)
    {
        lock (_lock)
        {
            (_finished, _problem) = (problem is null, problem);
        }

        Log(problem ?? "Everything is finished.");
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _writing;
        Write();
        _stop.Dispose();
    }

    private async Task WriteAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Write();
            if (_path is not null && File.Exists(_path + ".stop"))
            {
                File.Delete(_path + ".stop");
                StopRequested?.Invoke();
            }

            await Task.Delay(500, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private void Write()
    {
        if (_path is null)
        {
            return;
        }

        ConversionStatus status;
        lock (_lock)
        {
            status = new ConversionStatus(
                _title, _tapeId, _started, DateTimeOffset.UtcNow, IsRecording, Length,
                [.. _steps.Select(s => s.Status)], [.. _log], [.. _files], _finished, _problem)
            {
                Report = Report,
            };
        }

        try
        {
            status.Write(_path);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            // The app was reading it. The next one is half a second away.
        }
    }
}

/// <summary>One step, as it happens.</summary>
internal sealed class ConversionStep(string name, ConversionProgress progress)
{
    private readonly Stopwatch _clock = new();
    private TimeSpan _done;
    private string? _result;
    private StepState _state;

    public StepStatus Status => new(
        name, _state, _done, _clock.Elapsed.TotalSeconds > 1 ? _done / _clock.Elapsed : 0, _clock.Elapsed, _result);

    public void Report(TimeSpan done) => _done = done > _done ? done : _done;

    /// <summary>Does the step's work, which returns what to say about the result.</summary>
    public async Task RunAsync(Func<Task<string>> work)
    {
        _state = StepState.Working;
        _done = TimeSpan.Zero;
        _clock.Restart();
        progress.Log($"{name}: started");
        try
        {
            _result = await work();
            _state = StepState.Done;
            progress.Log($"{name}: {_result} ({_clock.Elapsed:h\\:mm\\:ss})");
        }
        catch (Exception problem)
        {
            _state = StepState.Failed;
            _result = problem is OperationCanceledException ? null : problem.Message.Split('\n')[0].Trim();
            throw;
        }
        finally
        {
            _clock.Stop();
        }
    }
}
