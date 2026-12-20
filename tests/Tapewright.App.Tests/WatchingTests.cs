using Avalonia;
using Tapewright.App.Watching;
using Tapewright.Core;

namespace Tapewright.App.Tests;

public class WatchingTests
{
    [Fact]
    public void One_switch_turns_the_sound_off_and_keeps_the_volume()
    {
        string file = Path.Combine(Path.GetTempPath(), $"tapewright-{Guid.NewGuid():N}.json");
        try
        {
            var screen = new WatchViewModel(new SettingsViewModel(file)) { Volume = 40 };
            Assert.True(screen.IsSoundOn);

            screen.IsSoundOn = false;
            screen.Volume = 40; // The slider repeats itself when anything changes.
            Assert.Equal((false, 0f, 40), (screen.IsSoundOn, screen.Loudness, screen.Volume));
            Assert.False(new WatchViewModel(new SettingsViewModel(file)).IsSoundOn);

            screen.IsSoundOn = true;
            Assert.Equal(0.16f, screen.Loudness, 0.001f);

            screen.Volume = 0;
            Assert.False(screen.IsSoundOn);
            screen.IsSoundOn = true;
            Assert.Equal(100, screen.Volume);

            screen.IsSoundOn = false;
            screen.Volume = 60;
            Assert.False(screen.IsSoundOn);
            screen.Volume = 70; // Turning it up means that someone wants to hear it.
            Assert.True(screen.IsSoundOn);
        }
        finally
        {
            File.Delete(file);
        }
    }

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
        string whole = string.Join(' ', WatchArguments.Build(["-i", "x"], false, LiveCleanUp.Off, "s")), lines = string.Join(' ', WatchArguments.Build(["-i", "x"], true, LiveCleanUp.Gentle, "s"));
        Assert.Contains("bwdif=mode=send_field", whole, StringComparison.Ordinal);
        Assert.Contains("-r 60000/1001", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("bwdif", lines, StringComparison.Ordinal);
        Assert.Contains("-r 30000/1001", lines, StringComparison.Ordinal);
    }

    [Fact]
    public void CleanUpKeepsThePlainPictureBesideIt()
    {
        string gentle = string.Join(' ', WatchArguments.Build(["-i", "x"], false, LiveCleanUp.Gentle, "s"));
        Assert.Contains(Tapewright.Core.Conversion.PlexVideo.CalmNoise, gentle, StringComparison.Ordinal);
        Assert.Contains("[plain][clean]hstack", gentle, StringComparison.Ordinal);
        Assert.DoesNotContain("hstack", string.Join(' ', WatchArguments.Build(["-i", "x"], true, LiveCleanUp.Gentle, "s")), StringComparison.Ordinal);
    }

    [Fact]
    public void FindsTheCardAndItsSoundByThemselves()
    {
        CaptureDevice webcam = new("Webcam", "Webcam"), other = new("USB Video", "USB Video"), card = new("GV-USB2, Analog Capture", "GV-USB2, Analog Capture");
        CaptureDevice microphone = new("Microphone", "Microphone"), line = new("GV-USB2, Analog WaveIn", "GV-USB2, Analog WaveIn");
        Assert.Equal(card, CaptureSources.PickVideo([webcam, other, card], null, _ => false));
        Assert.Equal(other, CaptureSources.PickVideo([webcam, other], null, d => d == other));
        Assert.Null(CaptureSources.PickVideo([webcam], null, _ => false));
        Assert.Equal(webcam, CaptureSources.PickVideo([webcam, card], "Webcam", _ => false));
        Assert.Null(CaptureSources.PickVideo([card], "Gone", _ => true));
        Assert.Equal(line, CaptureSources.PickSound([microphone, line], null, card));
        Assert.Null(CaptureSources.PickSound([microphone], null, card));
        Assert.Equal(microphone, CaptureSources.PickSound([microphone, line], "Microphone", card));
    }

    [Theory]
    [InlineData(700, 474, 10, 0, 700, 474)]
    [InlineData(1400, 948, 10, 0, 700, 474)]
    [InlineData(720, 480, 0, 0, 720, 480)]
    [InlineData(1400, 716, 10, 58, 700, 358)]
    public void ComparesTheSamePartOfTheTape(int width, int height, int x, int y, int partWidth, int partHeight) =>
        Assert.Equal(new PixelRect(x, y, partWidth, partHeight), Conversions.CopyComparison.PartOfTape(new PixelSize(width, height)));

    [Fact]
    public void ComparisonsFollowAChosenCrop() =>
        Assert.Equal(new PixelRect(16, 2, 692, 470), Conversions.CopyComparison.PartOfTape(new PixelSize(1384, 940), new Core.Conversion.CropArea(16, 2, 692, 470)));

    [Fact]
    public void ComparesTheSameMoment() => Assert.Equal(1, Conversions.CopyComparison.MostAlike([[0, 0, 9], [5, 5, 5], [9, 9, 9]], [5, 6, 4]));

    private static double ToneAt(double sample) => 20000 * Math.Sin(sample * 2 * Math.PI * 1000 / 48000);

    private static short[] Tone(int count) => [.. Enumerable.Range(0, count).SelectMany(i => Enumerable.Repeat((short)Math.Round(ToneAt(i)), 2))];
}
