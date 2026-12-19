using System.Globalization;

namespace Tapewright.Core.Tests;

public sealed class TimingMonitorTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    private static string Frame(int index, string fingerprint = "") => string.Create(
        CultureInfo.InvariantCulture,
        $"0, {index * 3003}, {index * 3003}, 3003, 512, {(fingerprint.Length > 0 ? fingerprint : $"0x{index:x}")}");

    private static string Sound(long start) =>
        string.Create(CultureInfo.InvariantCulture, $"1, {start}, {start}, 2400, 9600, 0x0");

    private static TimingMonitor Monitor(params IEnumerable<string> lines)
    {
        var monitor = new TimingMonitor();
        foreach (string line in lines.Prepend("#tb 1: 1/48000").Prepend("#tb 0: 1/90000"))
        {
            monitor.Add(line);
        }

        return monitor;
    }

    [Fact]
    public void Reports_a_lost_frame_within_seconds_without_waiting_for_the_end()
    {
        TimingMonitor monitor = Monitor(Enumerable.Range(0, 900).Where(i => i != 600).Select(i => Frame(i)));
        int before = monitor.Faults.Count;
        TimingMonitor early = Monitor(Enumerable.Range(0, 601 + 180).Where(i => i != 600).Select(i => Frame(i)));

        Assert.Equal(1, before);
        Assert.Equal(1, Assert.Single(early.Faults).MissingFrames);
    }

    [Fact]
    public void Counts_a_freeze_that_recovers()
    {
        TimingMonitor monitor = Monitor(
            Enumerable.Range(0, 30).Select(i => Frame(i, i is >= 10 and < 15 ? "frozen" : "")));

        Assert.Equal(4, monitor.Repeated);
    }

    [Fact]
    public void Ignores_a_screen_that_never_changes_again() =>
        Assert.Equal(0, Monitor(Enumerable.Range(0, 30).Select(i => Frame(i, i > 9 ? "blue" : ""))).Repeated);

    [Fact]
    public void Finds_a_lost_block_of_sound()
    {
        TimingMonitor monitor = Monitor(Sound(0), Sound(2400), Sound(7200), Sound(9600));

        SoundGap gap = Assert.Single(monitor.SoundGaps);
        Assert.Equal(50, gap.Length.TotalMilliseconds, 3);
        Assert.Equal(100, gap.At.TotalMilliseconds, 3);
    }

    [Fact]
    public void Sound_that_arrives_unevenly_is_not_a_gap() =>
        Assert.Empty(Monitor(Sound(0), Sound(2880), Sound(4800), Sound(7680)).SoundGaps);

    [Fact]
    public void Measures_jitter_and_rate()
    {
        TimingMonitor monitor = Monitor(Enumerable.Range(0, 300).Select(i => Frame(i)));

        Assert.Equal(150, monitor.RecentJitter().Count);
        Assert.All(monitor.RecentJitter(), j => Assert.Equal(0, j, 6));
        Assert.Equal(29.97, monitor.AverageRate, 3);
    }

    [Fact]
    public void Follows_a_log_while_it_is_written()
    {
        using var writer = new StreamWriter(new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.Read));
        using var follower = new LogFollower(_path);

        writer.Write("one\ntw");
        writer.Flush();
        Assert.Equal(["one"], follower.ReadNew());

        writer.Write("o\nthree\n");
        writer.Flush();
        Assert.Equal(["two", "three"], follower.ReadNew());
        Assert.Empty(follower.ReadNew());
    }
}
