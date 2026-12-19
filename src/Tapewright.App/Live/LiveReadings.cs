using System.Globalization;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>Turns the recorder's measurements into the Diagnostics view.</summary>
internal sealed class LiveReadings
{
    private const double NormalGapMs = TimingMonitor.FrameSeconds * 1000;

    private readonly Reading _received = new("Received", "Frames the capture card has delivered.");
    private readonly Reading _missing = new("Missing", "Frames lost. The card does not count these, so Tapewright does.");
    private readonly Reading _repeated = new("Repeated", "Frames identical to the one before, which means the picture froze.");
    private readonly Reading _rate = new("Average rate", "Should hold at 29.970 for NTSC tapes.");
    private readonly Reading _gap = new("Longest gap", "The longest wait between two frames. Normal is 33.4 ms.");
    private readonly Reading _jitter = new("Typical jitter", "How unevenly frames arrive, over the last five seconds.");
    private readonly Reading _worst = new("Worst jitter", "The most uneven arrival in the last five seconds.");
    private readonly Reading _offset = new("Sound offset", "Sound recorded, minus the time it spanned.");
    private readonly Reading _drift = new("Clock drift", "How fast the offset grows, in parts per million. Shown after a minute.");
    private readonly Reading _soundGaps = new("Gaps in sound", "Places where sound is missing.");
    private readonly Reading _peak = new("Loudest moment", "At 0 dB the sound distorts.");
    private readonly Reading _tape = new("Tape", "Whether the VCR is sending a picture or its blue screen.");
    private readonly Reading _lines = new("Picture size", "Width and height of the recording.");
    private readonly Reading _range = new("Brightness", "Darkest and brightest parts of the live picture, from 0 to 255.");
    private readonly Reading _skipped = new("Preview skips", "Live pictures this window was too busy to show. The recording has them all.");
    private readonly Reading _format = new("Format", "How the recording is stored. Nothing is thrown away.");
    private readonly Reading _speed = new("Average speed", "How quickly the recording grows.");
    private readonly Reading _size = new("File size", "The size of the recording so far.");
    private readonly Reading _free = new("Space left", "Free space on the drive.");

    public LiveReadings()
    {
        Groups =
        [
            new("Frames", [_received, _missing, _repeated, _rate, _gap, _jitter, _worst]),
            new("Sound", [_offset, _drift, _soundGaps, _peak]),
            new("Picture", [_tape, _lines, _range, _skipped]),
            new("Saving", [_format, _speed, _size, _free]),
        ];
        Clear();
    }

    public IReadOnlyList<ReadingGroup> Groups { get; }

    public void Clear()
    {
        foreach (Reading reading in Groups.SelectMany(g => g.Readings))
        {
            reading.Value = "–";
            reading.NeedsAttention = false;
        }

        _format.Value = "UtVideo, PCM";
        _lines.Value = "720 × 480";
    }

    public void Update(RecorderStatus status, double loudest, int darkest, int brightest, int skipped)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        Set(_received, status.Frames.ToString("N0", c));
        Set(_missing, status.MissingFrames.ToString(c), status.MissingFrames != 0);
        Set(_repeated, status.RepeatedFrames.ToString(c), status.RepeatedFrames > 0);
        Set(_rate, status.AverageRate.ToString("0.000", c) + " fps");
        Set(_gap, Ms(status.LongestGapMs), status.LongestGapMs > NormalGapMs * 1.9);
        if (status.JitterMs.Count > 0)
        {
            Set(_jitter, Ms(status.JitterMs.Average(Math.Abs)));
            double worst = status.JitterMs.Max(Math.Abs);
            Set(_worst, Ms(worst), worst > NormalGapMs * 0.9);
        }

        Set(_offset, status.SoundMinusClockMs.ToString("+0.0;-0.0;0.0", c) + " ms", Math.Abs(status.SoundMinusClockMs) > 40);
        if (status.Position > TimeSpan.FromMinutes(1))
        {
            double drift = status.SoundMinusClockMs / status.Position.TotalMilliseconds * 1_000_000;
            Set(_drift, drift.ToString("+0;-0;0", c) + " ppm");
        }

        Set(_soundGaps, status.SoundGaps.ToString(c), status.SoundGaps > 0);
        Set(_peak, loudest > 0 ? (20 * Math.Log10(loudest)).ToString("0.0", c) + " dB" : "Silent", loudest >= 0.999);
        Set(_tape, status.PictureSeen ? "Picture seen" : "Waiting");
        Set(_range, $"{darkest} to {brightest}");
        Set(_skipped, skipped.ToString("N0", c));
        Set(_size, Size(status.FileBytes));
        Set(_free, Size(status.FreeBytes));
        if (status.Position > TimeSpan.Zero)
        {
            Set(_speed, (status.FileBytes / status.Position.TotalSeconds / 1e6).ToString("0.0", c) + " MB/s");
        }
    }

    private static string Ms(double value) => value.ToString("0.00", CultureInfo.CurrentCulture) + " ms";

    private static string Size(long bytes) => bytes < 1e9
        ? (bytes / 1e6).ToString("0", CultureInfo.CurrentCulture) + " MB"
        : (bytes / 1e9).ToString("N1", CultureInfo.CurrentCulture) + " GB";

    private static void Set(Reading reading, string value, bool attention = false)
    {
        reading.Value = value;
        reading.NeedsAttention = attention;
    }
}
