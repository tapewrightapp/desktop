using System.Globalization;

namespace Tapewright.Core;

/// <summary>A place where sound is missing.</summary>
public readonly record struct SoundGap(TimeSpan At, TimeSpan Length);

/// <summary>Measures a recording's timing while it happens, one log line at a time.</summary>
/// <remarks>
/// Reads ffmpeg's framecrc format. A lost frame is only certain once later frames fail to catch up,
/// so it is reported about four seconds afterwards.
/// </remarks>
public sealed class TimingMonitor
{
    /// <summary>How long an NTSC frame lasts.</summary>
    public const double FrameSeconds = 1001.0 / 30000.0;

    // Long enough to average out the card's jitter, which can repeat every 23 frames or so.
    private const int BlockFrames = 60;

    // About five seconds of frames.
    private const int RecentFrames = 150;

    // Blocks of sound arrive up to 10 ms early or late without anything being lost.
    private const double SoundGapSeconds = 0.025;

    private readonly double[] _timeBase = new double[2];
    private readonly List<double> _video = [];
    private readonly List<TimingFault> _faults = [];
    private readonly List<SoundGap> _soundGaps = [];
    private double _level = double.NaN;
    private bool _suspicious;
    private double _longest;
    private string _fingerprint = "";
    private int _sameInARow;
    private double _firstAudio = double.NaN;
    private double _lastAudioEnd;
    private double _audioLength;

    /// <summary>Gets the number of video frames recorded.</summary>
    public int Frames => _video.Count;

    /// <summary>Gets the time from the first frame to the last.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds(Frames == 0 ? 0 : _video[^1] - _video[0]);

    /// <summary>Gets the places where frames are missing or extra.</summary>
    public IReadOnlyList<TimingFault> Faults => _faults;

    /// <summary>Gets the places where sound is missing.</summary>
    public IReadOnlyList<SoundGap> SoundGaps => _soundGaps;

    /// <summary>
    /// Gets how many frames were exact copies of the one before. A screen that never changes again,
    /// such as a computer-made blue one, is not counted.
    /// </summary>
    public int Repeated { get; private set; }

    /// <summary>Gets the longest wait between two frames.</summary>
    public TimeSpan LongestGap => TimeSpan.FromSeconds(_longest);

    /// <summary>Gets the sound recorded, minus the time it spanned. Growth means drift or loss.</summary>
    public TimeSpan AudioMinusClock => double.IsNaN(_firstAudio)
        ? TimeSpan.Zero
        : TimeSpan.FromSeconds(_audioLength - (_lastAudioEnd - _firstAudio));

    /// <summary>Gets the average number of frames a second.</summary>
    public double AverageRate => Duration > TimeSpan.Zero ? (Frames - 1) / Duration.TotalSeconds : 0;

    /// <summary>Returns how many milliseconds late (or early, if negative) each recent frame was.</summary>
    public IReadOnlyList<double> RecentJitter()
    {
        int count = Math.Clamp(Frames - 1, 0, RecentFrames), from = Frames - count;
        return [.. Enumerable.Range(from, count).Select(i => (_video[i] - _video[i - 1] - FrameSeconds) * 1000)];
    }

    /// <summary>Reads one line of the log. Comments and lines cut short are ignored.</summary>
    public void Add(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.StartsWith("#tb ", StringComparison.Ordinal))
        {
            string[] header = line[4..].Split([':', '/'], StringSplitOptions.TrimEntries);
            _timeBase[int.Parse(header[0], CultureInfo.InvariantCulture)] =
                double.Parse(header[1], CultureInfo.InvariantCulture) /
                double.Parse(header[2], CultureInfo.InvariantCulture);
            return;
        }

        string[] fields = line.Split(',', StringSplitOptions.TrimEntries);
        if (line.StartsWith('#') || fields.Length < 6)
        {
            return;
        }

        int stream = int.Parse(fields[0], CultureInfo.InvariantCulture);
        double start = long.Parse(fields[2], CultureInfo.InvariantCulture) * _timeBase[stream];
        if (stream == 0)
        {
            AddFrame(start, fields[5]);
        }
        else
        {
            AddSound(start, long.Parse(fields[3], CultureInfo.InvariantCulture) * _timeBase[stream]);
        }
    }

    /// <summary>Settles anything still uncertain, once the recording is over.</summary>
    public void Finish()
    {
        int blocks = Frames / BlockFrames;
        if (_suspicious)
        {
            Settle(blocks - 1, Lag(blocks - 1));
            _suspicious = false;
        }
    }

    private void AddFrame(double start, string fingerprint)
    {
        if (fingerprint == _fingerprint)
        {
            _sameInARow++;
        }
        else
        {
            Repeated += _sameInARow;
            _sameInARow = 0;
            _fingerprint = fingerprint;
        }

        if (Frames > 0)
        {
            _longest = Math.Max(_longest, start - _video[^1]);
        }

        _video.Add(start);
        if (Frames % BlockFrames == 0)
        {
            CheckBlock((Frames / BlockFrames) - 1);
        }
    }

    private void AddSound(double start, double length)
    {
        if (double.IsNaN(_firstAudio))
        {
            _firstAudio = start;
        }
        else if (start - _lastAudioEnd > SoundGapSeconds)
        {
            _soundGaps.Add(new SoundGap(
                TimeSpan.FromSeconds(_lastAudioEnd - _firstAudio), TimeSpan.FromSeconds(start - _lastAudioEnd)));
        }

        _lastAudioEnd = start + length;
        _audioLength += length;
    }

    // A late frame catches up again; a missing one leaves every later frame behind.
    private void CheckBlock(int block)
    {
        double lag = Lag(block);
        if (double.IsNaN(_level))
        {
            _level = lag;
            return;
        }

        if (_suspicious)
        {
            _suspicious = false;
            if (Settle(block - 1, lag))
            {
                return;
            }
        }

        if (Math.Abs(lag - _level) < FrameSeconds / 2)
        {
            _level = lag; // Follows slow drift between the two clocks.
        }
        else
        {
            _suspicious = true; // The next block tells whether the frames caught up.
        }
    }

    private bool Settle(int block, double settledLag)
    {
        int missing = (int)Math.Round((settledLag - _level) / FrameSeconds);
        if (missing == 0)
        {
            return false;
        }

        _faults.Add(new TimingFault(TimeSpan.FromSeconds(WidestGap(block) - _video[0]), missing));
        _level = settledLag;
        return true;
    }

    private double Lag(int block)
    {
        int first = block * BlockFrames;
        double[] lags = [.. Enumerable.Range(first, BlockFrames).Select(i => _video[i] - (i * FrameSeconds)).Order()];
        return lags[BlockFrames / 2];
    }

    private double WidestGap(int block)
    {
        int from = ((block - 1) * BlockFrames) + 1;
        int to = Math.Min((block + 1) * BlockFrames, Frames);
        return _video[Enumerable.Range(from, to - from).MaxBy(i => _video[i] - _video[i - 1])];
    }
}
