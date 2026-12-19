using System.Globalization;

namespace Tapewright.App.Demo;

/// <summary>Invented diagnostics. docs/diagnostics.md says where each real value will come from.</summary>
internal sealed class DemoReadings
{
    private const double FrameRate = 30000 / 1001.0;
    private readonly Reading _received = new("Received", "Frames the capture card has delivered.");
    private readonly Reading _missing = new("Missing", "Gaps in the frame times. The card does not count these, so Tapewright does.");
    private readonly Reading _repeated = new("Repeated", "Frames identical to the one before. Normal on a still picture.");
    private readonly Reading _rate = new("Average rate", "Should hold at 29.970 for NTSC tapes.");
    private readonly Reading _gap = new("Longest gap", "The longest wait between two frames. Normal is 33.4 ms.");
    private readonly Reading _jitter = new("Typical jitter", "How unevenly frames arrive, on average.");
    private readonly Reading _worst = new("Worst jitter", "The most uneven arrival in the last five seconds.");
    private readonly Reading _offset = new("Sound offset", "How far sound is ahead of or behind the picture.");
    private readonly Reading _drift = new("Clock drift", "How much faster or slower the sound clock runs than the picture clock.");
    private readonly Reading _soundGaps = new("Gaps in sound", "Places where sound samples are missing.");
    private readonly Reading _peak = new("Peak level", "The loudest moment. At 0 dB the sound distorts.");
    private readonly Reading _lock = new("Signal lock", "Whether the card has a firm hold on the tape's signal.");
    private readonly Reading _lines = new("Lines", "525 for NTSC, 625 for PAL.");
    private readonly Reading _fields = new("Field order", "Which half of each interlaced frame comes first.");
    private readonly Reading _range = new("Brightness", "Darkest and brightest parts of the picture. 16 is black, 235 is white.");
    private readonly Reading _speckle = new("Speckle", "Share of the picture covered by white tape specks.");
    private readonly Reading _repeats = new("Repeated lines", "Lines the VCR filled in to hide tape damage.");
    private readonly Reading _format = new("Format", "How the recording is stored. Nothing is thrown away.");
    private readonly Reading _speed = new("Write speed", "How quickly the recording is being saved.");
    private readonly Reading _waiting = new("Waiting to save", "Frames held in memory. Growth means the disk cannot keep up.");
    private readonly Reading _size = new("File size", "The size of the recording so far.");
    private readonly double[] _recent = new double[150];
    private int _count;

    public DemoReadings()
    {
        Groups =
        [
            new("Frames", [_received, _missing, _repeated, _rate, _gap, _jitter, _worst]),
            new("Sound", [_offset, _drift, _soundGaps, _peak]),
            new("Signal", [_lock, _lines, _fields, _range, _speckle, _repeats]),
            new("Saving", [_format, _speed, _waiting, _size]),
        ];
        _repeated.Value = "0";
        _gap.Value = "100.1 ms";
        _gap.NeedsAttention = true;
        _drift.Value = "+2 ppm";
        _soundGaps.Value = "0";
        _lock.Value = "Locked";
        _lines.Value = "525";
        _range.Value = "14 to 238";
        _fields.Value = "Top first";
        _format.Value = "UtVideo, PCM";
    }

    public IReadOnlyList<ReadingGroup> Groups { get; }

    /// <summary>Returns how late this frame was, in milliseconds.</summary>
    public double Update(TimeSpan position, int missing)
    {
        double late = (Random.Shared.NextDouble() - Random.Shared.NextDouble()) * 0.32;
        if (Random.Shared.Next(110) == 0)
        {
            late *= 3;
        }

        _recent[_count++ % _recent.Length] = late;
        if (_count % 10 != 1)
        {
            return late; // Numbers that change 30 times a second cannot be read.
        }

        long frames = (long)(position.TotalSeconds * FrameRate) - missing;
        CultureInfo c = CultureInfo.CurrentCulture;
        _received.Value = frames.ToString("N0", c);
        _missing.Value = missing.ToString(c);
        _missing.NeedsAttention = missing > 0;
        _rate.Value = (frames / position.TotalSeconds).ToString("0.000", c) + " fps";
        _jitter.Value = _recent.Average(Math.Abs).ToString("0.00", c) + " ms";
        _worst.Value = _recent.Max(Math.Abs).ToString("0.00", c) + " ms";
        _offset.Value = (0.3 + (late * 0.5)).ToString("+0.0;-0.0", c) + " ms";
        _peak.Value = (-6.4).ToString("0.0", c) + " dB";
        _speckle.Value = (0.02 + (Math.Abs(late) * 0.05)).ToString("0.00", c) + "%";
        _repeats.Value = Random.Shared.Next(3).ToString(c);
        _speed.Value = (7.1 + late).ToString("0.0", c) + " MB/s";
        _waiting.Value = Random.Shared.Next(2, 5).ToString(c) + " frames";
        _size.Value = (position.TotalHours * 24).ToString("0.00", c) + " GB";
        return late;
    }
}
