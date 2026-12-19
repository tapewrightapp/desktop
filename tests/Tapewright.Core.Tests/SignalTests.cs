namespace Tapewright.Core.Tests;

public class SignalTests
{
    private static byte[] Picture(byte level) => [.. Enumerable.Repeat(level, MonitorPicture.Bytes)];

    [Fact]
    public void Noisy_blue_screen_is_flat()
    {
        byte[] blue = Picture(14);
        blue[MonitorPicture.Bytes / 2] = 0;
        blue[0] = 255; // Edges are ignored.

        Assert.True(MonitorPicture.IsFlat(blue));
    }

    [Fact]
    public void Small_bright_text_is_a_picture()
    {
        byte[] credits = Picture(14);
        credits[(60 * MonitorPicture.Width) + 80] = 120;

        Assert.False(MonitorPicture.IsFlat(credits));
    }

    [Fact]
    public void Waiting_for_play_is_not_the_end()
    {
        var detector = new EndOfTapeDetector(TimeSpan.FromMinutes(3));

        Assert.False(detector.Update(TimeSpan.Zero, isFlat: true));
        Assert.False(detector.Update(TimeSpan.FromMinutes(20), isFlat: true));
    }

    [Fact]
    public void Stops_only_after_a_long_unbroken_blank()
    {
        var detector = new EndOfTapeDetector(TimeSpan.FromMinutes(3));

        Assert.False(detector.Update(TimeSpan.FromMinutes(1), isFlat: false));
        Assert.False(detector.Update(TimeSpan.FromMinutes(2), isFlat: true));
        Assert.False(detector.Update(TimeSpan.FromMinutes(4), isFlat: false));
        Assert.False(detector.Update(TimeSpan.FromMinutes(5), isFlat: true));
        Assert.False(detector.Update(TimeSpan.FromMinutes(7.9), isFlat: true));
        Assert.True(detector.Update(TimeSpan.FromMinutes(8), isFlat: true));
        Assert.Equal(TimeSpan.FromMinutes(4), detector.LastPicture);
    }
}
