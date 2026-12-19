using System.Globalization;

namespace Tapewright.Core.Tests;

public class TimingReportTests
{
    private const double FrameMs = 1001.0 / 30.0;

    // Like a real GV-USB2: frames 32 ms apart, catching up with a longer gap every 23 or so.
    private static IEnumerable<double> CardTimes(int frames, double clockError = 0) =>
        Enumerable.Range(0, frames).Select(i =>
        {
            double real = i * FrameMs * (1 + clockError);
            return (i * 32.0) + (Math.Floor((real - (i * 32.0)) / FrameMs) * FrameMs);
        });

    private static TimingReport Report(IEnumerable<double> videoMs, IEnumerable<string>? audio = null) =>
        TimingReport.Parse(
            new[] { "#software: test", "#tb 0: 1/90000", "#tb 1: 1/48000" }
                .Concat(videoMs.Select(t => string.Create(
                    CultureInfo.InvariantCulture, $"0, {t * 90:F0}, {t * 90:F0}, 1, 384, 0x0")))
                .Concat(audio ?? []));

    [Fact]
    public void Card_jitter_is_not_a_fault()
    {
        TimingReport report = Report(CardTimes(20_000));

        Assert.Equal(20_000, report.Frames);
        Assert.Empty(report.Faults);
    }

    [Theory]
    [InlineData(0.0001)]
    [InlineData(-0.0001)]
    public void Slow_clock_drift_is_not_a_fault(double error) =>
        Assert.Empty(Report(CardTimes(100_000, error)).Faults);

    [Theory]
    [InlineData(3000, 1)]
    [InlineData(3029, 1)]
    [InlineData(3059, 1)]
    [InlineData(3017, 2)]
    [InlineData(3045, 40)]
    public void Finds_missing_frames(int at, int count)
    {
        TimingReport report = Report(CardTimes(9000).Where((_, i) => i < at || i >= at + count));

        TimingFault fault = Assert.Single(report.Faults);
        Assert.Equal(count, fault.MissingFrames);
        Assert.InRange(fault.At.TotalSeconds, (at * FrameMs / 1000) - 4, (at * FrameMs / 1000) + 4);
    }

    [Fact]
    public void Counts_several_separate_losses()
    {
        int[] lost = [1000, 1010, 4000, 7000];
        TimingReport report = Report(CardTimes(9000).Where((_, i) => !lost.Contains(i)));

        Assert.Equal(lost.Length, report.Faults.Sum(f => f.MissingFrames));
    }

    [Fact]
    public void Measures_sound_against_the_clock()
    {
        TimingReport report = Report([], ["1, 0, 0, 48000, 192000, 0x0", "1, 48480, 48480, 48000, 192000, 0x0"]);

        Assert.Equal(-10, report.AudioMinusClock.TotalMilliseconds, 3);
    }

    [Fact]
    public void Survives_a_log_cut_short() =>
        Assert.Equal(1, TimingReport.Parse(["#tb 0: 1/90000", "0, 0, 0, 1, 384, 0x0", "0, 30"]).Frames);
}
