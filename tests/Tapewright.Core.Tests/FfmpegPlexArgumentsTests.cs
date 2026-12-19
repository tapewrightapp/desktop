namespace Tapewright.Core.Tests;

public class FfmpegPlexArgumentsTests
{
    [Fact]
    public void Cuts_the_movie_out_of_the_tape_and_never_overwrites()
    {
        string all = string.Join(' ', FfmpegPlexArguments.Build("m.mkv", "c.mp4", TimeSpan.FromSeconds(672.5), TimeSpan.FromSeconds(5960.5)));

        Assert.Contains("-n -ss 672.5 -t 5288 -i m.mkv", all, StringComparison.Ordinal);
        Assert.Contains("libx264", all, StringComparison.Ordinal);
        Assert.EndsWith(" c.mp4", all, StringComparison.Ordinal);
    }

    [Fact]
    public void Fills_gaps_before_rebuilding_the_film_frames()
    {
        string all = string.Join(' ', FfmpegPlexArguments.Build("m", "c", TimeSpan.Zero, TimeSpan.FromSeconds(1)));

        Assert.InRange(all.IndexOf("fps=30000/1001,", StringComparison.Ordinal), 0, all.IndexOf("decimate", StringComparison.Ordinal));
    }

    [Fact]
    public void Can_use_the_graphics_card() =>
        Assert.Contains("h264_nvenc", FfmpegPlexArguments.Build("m", "c", TimeSpan.Zero, TimeSpan.FromSeconds(1), useNvidia: true));

    [Fact]
    public void Previews_get_their_own_chapter()
    {
        string chapters = FfmpegPlexArguments.PreviewChapters(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(672.5), TimeSpan.FromSeconds(5960.5));

        Assert.Contains("START=0\nEND=642500\ntitle=Previews", chapters, StringComparison.Ordinal);
        Assert.Contains("START=642500\nEND=5930500\ntitle=Movie", chapters, StringComparison.Ordinal);
        Assert.Contains("-map_chapters", FfmpegPlexArguments.Build("m", "c", TimeSpan.Zero, TimeSpan.FromSeconds(1), chapters: "x"));
    }

    [Fact]
    public void Refuses_an_end_before_the_start() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => FfmpegPlexArguments.Build("m", "c", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
}
