using Avalonia;
using Tapewright.App.Watching;
using Tapewright.Core;

namespace Tapewright.App.Tests;

public class WatchingTests
{
    [Fact]
    public void SoundComesOutAsItWentIn()
    {
        var ring = new SoundRing();
        short[] sound = Tone(4800);
        ring.Write(sound);
        ring.MoveTo(0);
        short[] heard = new short[4000 * 2];
        Assert.True(ring.Read(heard, 1, 1));
        Assert.Equal(sound[..heard.Length], heard);
    }

    [Fact]
    public void ASlightlyOtherSpeedStaysClean()
    {
        const double speed = 1.001;
        var ring = new SoundRing();
        ring.Write(Tone(9600));
        ring.MoveTo(0.01);
        short[] heard = new short[8000 * 2];
        Assert.True(ring.Read(heard, speed, 1));
        for (int i = 0; i < 8000; i++)
        {
            Assert.InRange(heard[i * 2] - ToneAt(480 + (i * speed)), -3, 3);
        }

        Assert.Equal(0.01 + (8000 * speed / 48000), ring.Position, 9);
    }

    [Fact]
    public void TooLittleSoundIsNotPlayedInPart()
    {
        var ring = new SoundRing();
        ring.Write(Tone(400));
        Assert.False(ring.Read(new short[480 * 2], 1, 1));
        Assert.Equal(0, ring.Position);
    }

    [Fact]
    public void TheSpeedChangeCannotBeHeard()
    {
        Assert.Equal(1, Speakers.Speed(0.2, 0.2));
        Assert.Equal(1.001, Speakers.Speed(5, 0.2), 9);
        Assert.Equal(0.999, Speakers.Speed(0, 0.2), 9);
    }

    [Fact]
    public void ThePictureFollowsTheSound()
    {
        var queue = new PictureQueue(50);
        byte[][] pictures = [.. Enumerable.Range(0, 6).Select(_ => queue.Rent(4))];
        Array.ForEach(pictures, queue.Add);
        Assert.Null(queue.Take(-0.1));
        Assert.Same(pictures[0], queue.Take(0.01));
        Assert.Null(queue.Take(0.015));
        Assert.Same(pictures[1], queue.Take(0.02));
        Assert.Equal(0, queue.Skipped);
        Assert.Same(pictures[4], queue.Take(0.085)); // Late: goes on with the right one.
        Assert.Equal(2, queue.Skipped);
        Assert.Equal(0.12, queue.Arrived, 9);
    }

    [Theory]
    [InlineData(PictureSize.Original, 1, 700, 474)]
    [InlineData(PictureSize.Original, 1.5, 466.667, 316)] // Still one pixel of the screen each.
    [InlineData(PictureSize.Double, 1, 1400, 948)]
    [InlineData(PictureSize.Fit, 1, 1933.3, 1440)]
    [InlineData(PictureSize.Fill, 1, 3440, 2562.3)]
    public void ThePictureIsNeverStretched(PictureSize size, double scale, double width, double height)
    {
        (Rect from, Rect to) = PictureView.Place(new Size(3440, 1440), scale, size, hideEdges: true);
        Assert.Equal(new Rect(10, 0, 700, 474), from);
        Assert.Equal(width, to.Width, 0.1);
        Assert.Equal(height, to.Height, 0.1);
        Assert.Equal(1720, to.Center.X, 1.0);
        Assert.Equal(720, to.Center.Y, 1.0);
    }

    [Fact]
    public void BothHalvesOfEveryFrameAreShownUnlessTheOriginalLinesAreWanted()
    {
        string whole = string.Join(' ', WatchArguments.Build(["-i", "x"], false, "s")), lines = string.Join(' ', WatchArguments.Build(["-i", "x"], true, "s"));
        Assert.Contains("bwdif=mode=send_field", whole, StringComparison.Ordinal);
        Assert.Contains("-r 60000/1001", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("bwdif", lines, StringComparison.Ordinal);
        Assert.Contains("-r 30000/1001", lines, StringComparison.Ordinal);
    }

    private static double ToneAt(double sample) => 20000 * Math.Sin(sample * 2 * Math.PI * 1000 / 48000);

    private static short[] Tone(int count) => [.. Enumerable.Range(0, count).SelectMany(i => Enumerable.Repeat((short)Math.Round(ToneAt(i)), 2))];
}
