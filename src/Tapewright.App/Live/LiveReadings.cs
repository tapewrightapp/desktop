using System.Globalization;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>Turns the recorder's measurements into the Diagnostics view.</summary>
internal sealed class LiveReadings
{
    private const double NormalGapMs = TimingMonitor.FrameSeconds * 1000;

    private readonly Reading _received = new("Frames received", "Frames the capture card has delivered.");
    private readonly Reading _missing = new("Dropped frames", "Frames lost. The card does not count these, so Tapewright does.");
    private readonly Reading _repeated = new("Duplicate frames", "Frames identical to the one before, which means the video froze.");
    private readonly Reading _rate = new("Frame rate", "The average so far. Should hold at 29.970 fps for NTSC tapes.");
    private readonly Reading _gap = new("Longest interval", "The longest wait between two frames. Normal is 33.4 ms.");
    private readonly Reading _jitter = new("Mean jitter", "How unevenly frames arrive, over the last five seconds.");
    private readonly Reading _worst = new("Peak jitter", "The most uneven arrival in the last five seconds.");
    private readonly Reading _offset = new("Audio offset", "Sound recorded, minus the time it spanned.");
    private readonly Reading _drift = new("Clock drift", "How fast the offset grows, in parts per million. Shown after a minute.");
    private readonly Reading _soundGaps = new("Audio gaps", "Places where sound is missing.");
    private readonly Reading _peak = new("Max true peak", "The loudest moment so far. At 0 dBTP the sound distorts.");
    private readonly Reading _tape = new("Signal", "Whether the VCR is sending video or its blue screen.");
    private readonly Reading _lines = new("Resolution", "Width and height of the recording. i means interlaced.");
    private readonly Reading _range = new("Luma range", "Darkest and brightest parts of the live frame. 0 IRE is black and 100 IRE is white.");
    private readonly Reading _skipped = new("Preview skips", "Live frames this window was too busy to show. The recording has them all.");
    private readonly Reading _format = new("Codecs", "How the recording is stored. Nothing is thrown away.");
    private readonly Reading _speed = new("Data rate", "How quickly the recording grows.");
    private readonly Reading _size = new("File size", "The size of the recording so far.");
    private readonly Reading _free = new("Disk space left", "Free space on the drive.");

    public LiveReadings()
    {
        Groups =
        [
            new("Frames", [_received, _missing, _repeated, _rate, _gap, _jitter, _worst]),
            new("Audio", [_offset, _drift, _soundGaps, _peak]),
            new("Video", [_tape, _lines, _range, _skipped]),
            new("File", [_format, _speed, _size, _free]),
        ];
        Clear();
    }

    public IReadOnlyList<ReadingGroup> Groups { get; }

    /// <summary>Gets or sets how the recording is stored.</summary>
    public string Codec
    {
        get;
        set
        {
            field = value;
            _format.Value = value;
        }
    } = "Ut Video, PCM";

    public void Clear()
    {
        foreach (Reading reading in Groups.SelectMany(g => g.Readings))
        {
            reading.Value = "–";
            reading.NeedsAttention = false;
        }

        _format.Value = Codec;
        _lines.Value = "720 × 480i";
    }

    public void Update(RecorderStatus status, double loudest, int darkest, int brightest, int skipped)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        _received.Set(status.Frames.ToString("N0", c));
        _missing.Set(status.MissingFrames.ToString(c), status.MissingFrames != 0);
        _repeated.Set(status.RepeatedFrames.ToString(c), status.RepeatedFrames > 0);
        _rate.Set(status.AverageRate.ToString("0.000", c) + " fps");
        _gap.Set(Ms(status.LongestGapMs), status.LongestGapMs > NormalGapMs * 1.9);
        if (status.JitterMs.Count > 0)
        {
            _jitter.Set(Ms(status.JitterMs.Average(Math.Abs)));
            double worst = status.JitterMs.Max(Math.Abs);
            _worst.Set(Ms(worst), worst > NormalGapMs * 0.9);
        }

        _offset.Set(status.SoundMinusClockMs.ToString("+0.0;-0.0;0.0", c) + " ms", Math.Abs(status.SoundMinusClockMs) > 40);
        if (status.Position > TimeSpan.FromMinutes(1))
        {
            double drift = status.SoundMinusClockMs / status.Position.TotalMilliseconds * 1_000_000;
            _drift.Set(drift.ToString("+0;-0;0", c) + " ppm");
        }

        _soundGaps.Set(status.SoundGaps.ToString(c), status.SoundGaps > 0);
        _peak.Set(loudest > SoundReading.Floor ? loudest.ToString("0.0", c) + " dBTP" : "Silent", loudest > -0.1);
        _tape.Set(status.PictureSeen ? "Receiving" : "Waiting");
        _range.Set($"{darkest / 2.55:0} to {brightest / 2.55:0} IRE");
        _skipped.Set(skipped.ToString("N0", c));
        _size.Set(Size(status.FileBytes));
        _free.Set(Size(status.FreeBytes));
        if (status.Position > TimeSpan.Zero)
        {
            _speed.Set((status.FileBytes / status.Position.TotalSeconds / 1e6).ToString("0.0", c) + " MB/s");
        }
    }

    private static string Ms(double value) => value.ToString("0.00", CultureInfo.CurrentCulture) + " ms";

    private static string Size(long bytes) => bytes < 1e9
        ? (bytes / 1e6).ToString("0", CultureInfo.CurrentCulture) + " MB"
        : (bytes / 1e9).ToString("N1", CultureInfo.CurrentCulture) + " GB";
}
