namespace Tapewright.Core.Tests;

public class SoundAnalyserTests
{
    private const int Rate = SoundAnalyser.SampleRate;

    [Theory]
    [InlineData(-23)]
    [InlineData(-33)]
    public void ASineMeasuresAsTheBroadcastStandardSays(double decibels)
    {
        // EBU Tech 3341, cases 1 and 2: a stereo sine at 1 kHz is as many LUFS as its peak is decibels.
        SoundReading reading = Measure(20, t => Sine(t, 1000, decibels), t => Sine(t, 1000, decibels));
        Assert.Equal(decibels, reading.Momentary, 0.1);
        Assert.Equal(decibels, reading.ShortTerm, 0.1);
        Assert.Equal(decibels, reading.Integrated, 0.1);
        Assert.Equal(decibels, reading.Peak.Left, 0.1);
        Assert.Equal(decibels - 3.01, reading.Average.Right, 0.1);
        Assert.Equal(1, reading.Correlation, 0.01);
        Assert.Equal(0, reading.Range, 0.11);
    }

    [Fact]
    public void QuietPartsDoNotLowerTheLoudness()
    {
        // EBU Tech 3341, case 3.
        double Level(double t) => Sine(t, 1000, t is >= 10 and < 70 ? -23 : -36);
        Assert.Equal(-23, Measure(80, Level, Level).Integrated, 0.1);
    }

    [Fact]
    public void RangeIsTheStepBetweenTwoPassages()
    {
        // EBU Tech 3342, case 1.
        double Level(double t) => Sine(t, 1000, t < 20 ? -20 : -30);
        Assert.Equal(10, Measure(40, Level, Level).Range, 1.0);
    }

    [Fact]
    public void TruePeakFindsWhatLiesBetweenSamples()
    {
        // At a quarter of the rate, half way between its samples, every sample misses the top by 3 dB.
        double Wave(double t) => 0.5 * Math.Sin((2 * Math.PI * Rate / 4 * t) + (Math.PI / 4));
        SoundReading reading = Measure(1, Wave, Wave);
        Assert.Equal(-9.03, reading.Peak.Left, 0.1);
        Assert.InRange(reading.TruePeak.Left, -6.4, -5.8);
    }

    [Fact]
    public void OppositeSidesAreMinusOne() =>
        Assert.Equal(-1, Measure(1, t => Sine(t, 400, -12), t => -Sine(t, 400, -12)).Correlation, 0.01);

    [Fact]
    public void UnrelatedSidesAreZero() =>
        Assert.Equal(0, Measure(2, t => Sine(t, 400, -12), t => Sine(t, 1000, -12)).Correlation, 0.02);

    [Fact]
    public void OneSilentSideIsNotMono() => Assert.Equal(0, Measure(1, t => Sine(t, 400, -12), _ => 0).Correlation);

    [Fact]
    public void CountsClippedSamplesAndMarksThem()
    {
        var analyser = new SoundAnalyser();
        analyser.Add(Make(1, t => Math.Clamp(Sine(t, 200, 3), -1, 1), _ => 0));
        Assert.True(analyser.Read().Clipped > 1000);
        var columns = new SoundColumn[100];
        Assert.Equal(100, analyser.CopyColumns(columns));
        Assert.True(columns[50].Marks.HasFlag(SoundMarks.Clip));
        Assert.Equal(1, columns[50].LeftHigh, 0.01);
        Assert.Equal(0, columns[50].RightHigh);
    }

    [Fact]
    public void FindsAClickInHiss()
    {
        var random = new Random(1);
        short[] sound = Make(4, t => Sine(t, 300, -20) + ((random.NextDouble() - 0.5) * 0.01), t => Sine(t, 300, -20));
        sound[Rate * 2 * 2] = 20000;
        var analyser = new SoundAnalyser();
        analyser.Add(sound);
        Assert.Equal(1, analyser.Read().Clicks);
    }

    [Fact]
    public void FindsAGapButNotTheEnd()
    {
        double Level(double t) => t is (>= 2 and < 2.1) or > 4 ? 0 : Sine(t, 300, -20);
        Assert.Equal(1, Measure(6, Level, Level).Gaps);
    }

    [Fact]
    public void ShowsHowFarTheMiddleIsFromZero() =>
        Assert.Equal(2, Measure(1, t => Sine(t, 300, -20) + 0.02, t => Sine(t, 300, -20)).Offset, 0.1);

    [Fact]
    public void TheSpectrumShowsEachSideAtItsOwnLevel()
    {
        const int bin = 1000;
        double frequency = bin * (double)Rate / SoundAnalyser.SpectrumSamples;
        var analyser = new SoundAnalyser();
        analyser.Add(Make(1, t => Sine(t, frequency, -10), t => Sine(t, frequency / 2, -30)));
        (float[] left, float[] right) = analyser.Spectrum();
        Assert.Equal(-10, left[bin], 0.1);
        Assert.Equal(-30, right[bin / 2], 0.1);
        Assert.True(left[bin / 2] < -80);
        Assert.True(right[bin] < -80);
    }

    [Fact]
    public void Tells_the_sound_tracks_apart()
    {
        // As measured on a tape: Hi-Fi sides differ a little, and only the linear track hisses at the top.
        static double Voice(double t) => Sine(t, 400, -20) + Sine(t, 13500, -70);
        Assert.Equal(SoundTrack.Stereo, Measure(12, t => Voice(t) + Sine(t, 900, -42), Voice).Track);
        Assert.Equal(SoundTrack.SameOnBoth, Measure(12, Voice, Voice).Track);
        Assert.Equal(SoundTrack.Linear, Measure(12, t => Voice(t) + Sine(t, 19000, -60), t => Voice(t) + Sine(t, 19000, -60)).Track);
        Assert.Equal(SoundTrack.Unknown, Measure(5, Voice, Voice).Track);
        Assert.Equal(SoundTrack.Unknown, Measure(12, t => Sine(t, 400, -60), t => Sine(t, 400, -60)).Track);
    }

    [Fact]
    public void ResetForgetsEverything()
    {
        var analyser = new SoundAnalyser();
        analyser.Add(Make(5, t => Sine(t, 300, 2), t => Sine(t, 300, 2)));
        analyser.Reset();
        SoundReading reading = analyser.Read();
        Assert.Equal((0, 0, SoundReading.Floor, TimeSpan.Zero), (reading.Clipped, reading.Clicks, reading.Integrated, reading.Length));
    }

    private static double Sine(double t, double frequency, double decibels) =>
        Math.Pow(10, decibels / 20) * Math.Sin(2 * Math.PI * frequency * t);

    private static SoundReading Measure(double seconds, Func<double, double> left, Func<double, double> right)
    {
        var analyser = new SoundAnalyser();
        analyser.Add(Make(seconds, left, right));
        return analyser.Read();
    }

    private static short[] Make(double seconds, Func<double, double> left, Func<double, double> right)
    {
        short[] sound = new short[(int)(seconds * Rate) * 2];
        for (int i = 0; i < sound.Length / 2; i++)
        {
            double t = i / (double)Rate;
            sound[i * 2] = (short)Math.Round(Math.Clamp(left(t), -1, 1) * 32767);
            sound[(i * 2) + 1] = (short)Math.Round(Math.Clamp(right(t), -1, 1) * 32767);
        }

        return sound;
    }
}
