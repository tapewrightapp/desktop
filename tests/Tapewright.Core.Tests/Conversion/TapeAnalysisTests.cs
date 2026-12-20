using System.Runtime.InteropServices;
using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public class TapeAnalysisTests
{
    private const double Frame = 1001 / 30000.0;

    [Fact]
    public void A_lost_frame_leaves_an_empty_place()
    {
        double[] times = [0.02, 0.0534, 0.0867, 0.1535, 0.1868]; // One frame is missing after the third.
        Assert.Equal([0, 1, 2, 4, 5], FrameGrid.Places(times));
    }

    [Fact]
    public void Uneven_timing_leaves_no_empty_place()
    {
        double[] times = [.. Enumerable.Range(0, 3000).Select(i => 0.01 + (i * Frame * 1.00002) + (i % 2 * 0.012))];
        Assert.Equal(Enumerable.Range(0, 3000), FrameGrid.Places(times));
    }

    [Fact]
    public void Reads_frame_times_from_the_timing_log() =>
        Assert.Equal([0, 0.5], FrameGrid.ReadTimes(["#tb 0: 1/90000", "0, 0, 0, 3003, 256, 0x0", "1, 0, 900, 1, 1, 0x0", "0, 45000, 45000, 3003, 256, 0x0"]));

    // Blue screen, the VCR's "play" symbol, previews, a gap, the movie, credits, noise, blue screen.
    private static Fingerprints Tape() => Make(700, t => t switch
    {
        < 10 => 0,
        < 20 => 0.02,
        >= 100 and < 102 => 0,
        < 640 => 0.6,
        < 660 => 0.01,
        >= 680 and < 681 => 0.5,
        _ => 0,
    });

    [Fact]
    public void Blank_ends_are_left_out_but_small_credits_are_kept()
    {
        TapeContents contents = TapeContents.Find(Tape())!;

        Assert.Equal(19.5, contents.Start.TotalSeconds, 0.1);
        Assert.Equal(661, contents.End.TotalSeconds, 0.1);
        Assert.Null(contents.Movie);
    }

    [Fact]
    public void Signs_from_the_vcr_after_the_tape_are_not_part_of_it()
    {
        Fingerprints tape = Make(400, t => t switch { < 100 => 0.6, >= 220 and < 228 => 0.02, _ => 0 });
        Assert.Equal(101, TapeContents.Find(tape)!.End.TotalSeconds, 0.1);
    }

    [Fact]
    public void A_programme_after_a_long_blank_is_kept()
    {
        Fingerprints tape = Make(400, t => t switch { < 100 => 0.6, >= 220 and < 300 => 0.5, _ => 0 });
        Assert.Equal(301, TapeContents.Find(tape)!.End.TotalSeconds, 0.1);
    }

    [Fact]
    public void The_movie_is_found_by_counting_back_its_length() =>
        Assert.Equal(101.5, TapeContents.Find(Tape(), movieMinutes: 9)!.Movie!.Value.TotalSeconds, 0.1);

    [Fact]
    public void The_opening_of_the_movie_is_kept()
    {
        // The gaps of a real tape of The Lion King: notices, a dedication, the studio's logo, the first scene.
        (double From, double To)[] gaps = [(603.5, 604.9), (610.2, 610.6), (620.5, 622.9), (628.4, 631.5), (648.8, 652.3), (889.5, 891.1), (5909, 9999)];
        TapeContents contents = TapeContents.Find(Make(6200, t => gaps.Any(g => t >= g.From && t < g.To) ? 0 : 0.6), movieMinutes: 88)!;
        Assert.Equal(622.4, contents.Movie!.Value.TotalSeconds, 0.1);
    }

    [Fact]
    public void Every_extra_can_be_switched_off()
    {
        Assert.DoesNotContain("crop", PlexVideo.Picture(Extras.None), StringComparison.Ordinal);
        Assert.DoesNotContain("hqdn3d", PlexVideo.Picture(Extras.All & ~Extras.CleanUp), StringComparison.Ordinal);
        Assert.Equal("60000/1001", PlexVideo.Rate(Extras.None));
        Assert.False(Extras.All.HasFlag(Extras.FillWidescreen)); // It loses part of the picture.
    }

    [Fact]
    public void No_start_is_guessed_when_no_gap_fits() =>
        Assert.Null(TapeContents.Find(Tape(), movieMinutes: 3)!.Movie);

    [Fact]
    public void An_empty_tape_has_no_contents() => Assert.Null(TapeContents.Find(Make(5, _ => 0)));

    [Theory]
    [InlineData(0, 0, true, true)]
    [InlineData(100, 0, false, true)] // Late all the way through.
    [InlineData(0, 8, false, false)] // Drifts by 8 ms a second.
    public void Finds_a_picture_out_of_time_with_the_tape(double lateMs, double driftMs, bool good, bool steady)
    {
        Fingerprints tape = Moving(60, Frame, t => t);
        Fingerprints copy = Moving(40, 1001 / 24000.0, t => t + 10 - ((lateMs + (driftMs * t)) / 1000));

        SyncResult result = SyncCheck.Compare(tape, Noise(60), copy, Noise(60).AsMemory(10 * 16000, 40 * 16000), TimeSpan.FromSeconds(10));

        Assert.Equal(good, result.IsGood);
        Assert.Equal(steady, result.IsSteady);
        Assert.Equal(0, result.SoundMs);
        Assert.InRange(result.PictureMs, -(lateMs + (driftMs * 30)) - 20, -lateMs - (driftMs * 10) + 20);
    }

    [Fact]
    public void A_fade_says_nothing_about_time()
    {
        // Moves for ten seconds, then fades. The copy is a little brighter, as if the fade came later.
        static Fingerprints Fading(int brighter)
        {
            Fingerprints moving = Moving(20, 1001 / 24000.0, t => t);
            byte[] pictures = new byte[moving.Count * Fingerprints.Size];
            for (int i = 0; i < moving.Count; i++)
            {
                double light = Math.Clamp(1 - ((moving.Times[i] - 12) / 2), 0, 1);
                for (int pixel = 0; pixel < Fingerprints.Size; pixel++)
                {
                    pictures[(i * Fingerprints.Size) + pixel] = moving.Times[i] < 10 ? moving[i][pixel] : (byte)(light * (80 + brighter + (pixel % 5)));
                }
            }

            return new Fingerprints(pictures, moving.Times);
        }

        SyncResult result = SyncCheck.Compare(Fading(0), Noise(20), Fading(12), Noise(20), TimeSpan.Zero);

        Assert.True(result.IsGood);
        Assert.Equal(1, result.Places);
    }

    [Fact]
    public void Finds_sound_out_of_time_with_the_tape()
    {
        Fingerprints tape = Moving(60, Frame, t => t), copy = Moving(40, Frame, t => t + 10);
        SyncResult result = SyncCheck.Compare(tape, Noise(60), copy, Noise(60).AsMemory((10 * 16000) + 1600, 39 * 16000), TimeSpan.FromSeconds(10));

        Assert.Equal(100, result.SoundMs, 0.2);
        Assert.False(result.IsGood);
    }

    [Fact]
    public void Previews_get_their_own_chapter()
    {
        string chapters = TapeConverter.PreviewChapters(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(672.5), TimeSpan.FromSeconds(5960.5));

        Assert.Contains("START=0\nEND=642500\ntitle=Previews", chapters, StringComparison.Ordinal);
        Assert.Contains("START=642500\nEND=5930500\ntitle=Movie", chapters, StringComparison.Ordinal);
    }

    [Fact]
    public void Lists_the_places_worth_checking()
    {
        double[] times = [.. Enumerable.Range(0, 3600).Select(i => i * Frame)];
        byte[] pictures = new byte[times.Length * Fingerprints.Size];
        var random = new Random(2);
        random.NextBytes(pictures);
        pictures.AsSpan(900 * Fingerprints.Size, 240 * Fingerprints.Size).Clear(); // No picture from 30 to 38 s.
        for (int i = 1501; i < 1560; i++)
        {
            pictures.AsSpan(1500 * Fingerprints.Size, Fingerprints.Size).CopyTo(pictures.AsSpan(i * Fingerprints.Size));
        }

        List<int> kept = [.. Enumerable.Range(0, 3600).Where(i => i is not (2100 or 2160 or 2161 or 3000))];
        var tape = new Fingerprints([.. kept.SelectMany(i => pictures[(i * Fingerprints.Size)..((i + 1) * Fingerprints.Size)])], [.. kept.Select(i => times[i])]);
        short[] sound = MemoryMarshal.Cast<byte, short>(Noise(120)).ToArray();
        sound.AsSpan(80 * SyncCheck.SoundRate, 15 * SyncCheck.SoundRate).Clear(); // Too short to mention.
        sound.AsSpan(5 * SyncCheck.SoundRate, 21 * SyncCheck.SoundRate).Clear();

        IReadOnlyList<Moment> moments = TapeReport.Find(tape, sound, new TapeContents(TimeSpan.Zero, TimeSpan.FromSeconds(120), null));

        Assert.Equal(
            [(5, "No sound for 21 seconds"), (30, "No video for 8 seconds"), (50, "The video stands still for 2 seconds"), (70, "3 frames lost"), (100, "1 frame lost")],
            moments.Select(m => ((int)Math.Round(m.At.TotalSeconds), m.Text)));
        Assert.Equal(4, TapeReport.CountLost(tape.Times));
    }

    [Fact]
    public void A_report_survives_being_saved()
    {
        var report = new TapeReport("1", DateTimeOffset.UnixEpoch, 5, 1, [new(TimeSpan.FromSeconds(3), "1 frame lost")], new Dictionary<string, string> { ["a.mp4"] = "good" }, "ab");
        TapeReport read = TapeReport.Parse(report.ToJson())!;
        Assert.Equal((report.Moments[0], "good", "ab"), (read.Moments[0], read.Copies["a.mp4"], read.Fingerprint));
        Assert.Null(TapeReport.Parse("{"));
    }

    // A dark picture with part of it lit.
    private static Fingerprints Make(int seconds, Func<double, double> lit)
    {
        double[] times = [.. Enumerable.Range(0, seconds * 30).Select(i => i / 30.0)];
        byte[] pictures = new byte[times.Length * Fingerprints.Size];
        for (int i = 0; i < times.Length; i++)
        {
            pictures.AsSpan(i * Fingerprints.Size, (int)(lit(times[i]) * Fingerprints.Size * 0.8)).Fill(200);
        }

        return new Fingerprints(pictures, times);
    }

    // Shapes that never repeat, so every moment has its own picture.
    private static Fingerprints Moving(int seconds, double step, Func<double, double> when)
    {
        double[] times = [.. Enumerable.Range(0, (int)(seconds / step)).Select(i => i * step)];
        byte[] pictures = new byte[times.Length * Fingerprints.Size];
        for (int i = 0; i < pictures.Length; i++)
        {
            double t = when(times[i / Fingerprints.Size]);
            int pixel = i % Fingerprints.Size;
            pictures[i] = (byte)(128 + (60 * Math.Sin((pixel * 0.37) + (t * 3.1))) + (60 * Math.Sin((pixel * 0.083) - (t * 4.7))));
        }

        return new Fingerprints(pictures, times);
    }

    private static byte[] Noise(int seconds)
    {
        var random = new Random(1);
        short[] sound = [.. Enumerable.Range(0, seconds * SyncCheck.SoundRate).Select(_ => (short)random.Next(-8000, 8000))];
        return MemoryMarshal.AsBytes(sound.AsSpan()).ToArray();
    }
}
