using System.Globalization;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>The numbers beside the audio instruments.</summary>
internal sealed class AudioReadings
{
    private readonly Reading _momentary = new("Momentary", "How loud the last 0.4 seconds were. LUFS measures loudness as people hear it.");
    private readonly Reading _shortTerm = new("Short-term", "How loud the last 3 seconds were.");
    private readonly Reading _integrated = new("Integrated", "How loud everything so far is on average, leaving out quiet parts. European television aims for −23 LUFS.");
    private readonly Reading _range = new("Loudness range (LRA)", "The distance between quiet and loud passages. Movies often have more than 15 LU.");
    private readonly Reading _truePeak = new("Max true peak", "The highest point of the wave so far, also between samples. Above 0 dBTP it can distort when played.");
    private readonly Reading _track = new("Sound track", "Which of the tape's sound tracks the VCR seems to play. Hi-Fi tracks are stereo and nearly as clear as a CD. The linear track is mono and hisses. An estimate.");
    private readonly Reading _correlation = new("Phase correlation", "+1 is mono, 0 is wide stereo. Steadily below 0, the sides cancel each other out on a single speaker.");
    private readonly Reading _offset = new("DC offset", "How far the wave sits from the middle. It should be close to 0%. Much more points to a fault in the card or its power.");
    private readonly Reading _clipped = new("Clipped samples", "Samples at the very top of the scale, where the wave was probably cut off. Turn the VCR's output down if there are many.");
    private readonly Reading _clicks = new("Clicks", "Single sharp spikes, as from damaged tape or a loose plug. An estimate: some effects in a film sound the same.");
    private readonly Reading _dropouts = new("Dropouts", "Moments of complete silence in the middle of sound.");

    public AudioReadings()
    {
        Groups =
        [
            new("Loudness, EBU R 128", [_momentary, _shortTerm, _integrated, _range, _truePeak]),
            new("Signal", [_track, _correlation, _offset, _clipped, _clicks, _dropouts]),
        ];
    }

    public IReadOnlyList<ReadingGroup> Groups { get; }

    public void Update(SoundReading sound)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        double peak = Math.Max(sound.TruePeak.Left, sound.TruePeak.Right);
        _momentary.Set(Level(sound.Momentary, "LUFS"));
        _shortTerm.Set(Level(sound.ShortTerm, "LUFS"));
        _integrated.Set(Level(sound.Integrated, "LUFS"));
        _range.Set(sound.Range.ToString("0.0", c) + " LU");
        _truePeak.Set(Level(peak, "dBTP"), peak > -0.1);
        _track.Set(NameOf(sound.Track), sound.Track is SoundTrack.SameOnBoth or SoundTrack.Linear);
        _correlation.Set(sound.Correlation.ToString("+0.00;−0.00;0.00", c), sound.Correlation < -0.3);
        _offset.Set(sound.Offset.ToString("+0.00;−0.00;0.00", c) + "%", Math.Abs(sound.Offset) > 1);
        _clipped.Set(sound.Clipped.ToString("N0", c), sound.Clipped > 0);
        _clicks.Set(sound.Clicks.ToString("N0", c));
        _dropouts.Set(sound.Gaps.ToString("N0", c), sound.Gaps > 0);
    }

    /// <summary>Names a sound track in few words.</summary>
    public static string NameOf(SoundTrack track) => track switch
    {
        SoundTrack.Stereo => "Hi-Fi stereo",
        SoundTrack.SameOnBoth => "Same on both sides",
        SoundTrack.Linear => "Linear, mono",
        _ => "–",
    };

    private static string Level(double value, string unit) =>
        value <= SoundReading.Floor ? $"−∞ {unit}" : $"{value.ToString("0.0;−0.0", CultureInfo.CurrentCulture)} {unit}";
}

/// <summary>The numbers beside the video instruments.</summary>
internal sealed class VideoReadings
{
    private readonly Reading _black = new("Black level", "The darkest part of the frame. 0 IRE is black. Above about 10, blacks look grey.");
    private readonly Reading _white = new("White level", "The brightest part of the frame. 100 IRE is white.");
    private readonly Reading _average = new("Average level (APL)", "How bright the frame is as a whole.");
    private readonly Reading _crushed = new("At or below 0 IRE", "How much of the frame is fully black here. Detail darker than this is kept in the recording, but screens do not show it.");
    private readonly Reading _clipped = new("At or above 100 IRE", "How much of the frame is fully white here. If bright areas lose their detail, lower the contrast under Card.");
    private readonly Reading _dropped = new("Dropped frames", "Frames the card did not deliver since it started.");

    public VideoReadings()
    {
        // These do not change: the app records NTSC in exactly this form.
        Groups =
        [
            new("Levels", [_black, _white, _average, _crushed, _clipped]),
            new("Signal",
            [
                Fixed("Format", "720 × 480i", "Width, height, and i for interlaced: each frame is two fields, drawn one after the other."),
                Fixed("Frame rate", "29.97 fps", "29.97 frames, or 59.94 fields, every second. This is the NTSC standard."),
                Fixed("Field order", "Top first (TFF)", "Which half of the lines comes first. The wrong order makes movement judder."),
                Fixed("Sampling", "YCbCr 4:2:2, 8-bit", "How color is stored: every brightness sample, and every second color sample."),
                _dropped,
            ]),
        ];
    }

    public IReadOnlyList<ReadingGroup> Groups { get; }

    public void Update(LivePicture picture, int dropped)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        _black.Set(Ire(picture.Darkest));
        _white.Set(Ire(picture.Brightest));
        _average.Set(Ire(picture.Average));
        _crushed.Set(picture.Crushed.ToString("P1", c));
        _clipped.Set(picture.Clipped.ToString("P1", c), picture.Clipped > 0.05);
        _dropped.Set(dropped.ToString("N0", c), dropped > 0);
    }

    private static Reading Fixed(string name, string value, string help)
    {
        var reading = new Reading(name, help);
        reading.Set(value);
        return reading;
    }

    private static string Ire(double level) => (level / 2.55).ToString("0", CultureInfo.CurrentCulture) + " IRE";
}
