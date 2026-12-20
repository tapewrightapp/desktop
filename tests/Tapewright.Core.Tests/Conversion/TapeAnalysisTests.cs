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
    public void The_movie_is_found_by_counting_back_its_length() =>
        Assert.Equal(101.5, TapeContents.Find(Tape(), movieMinutes: 9)!.Movie!.Value.TotalSeconds, 0.1);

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
