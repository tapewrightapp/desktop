using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests;

public sealed class InstalledFfmpegTests : IDisposable
{
    private const string Filters = " TS bwdif V->V x\n TS hqdn3d V->V x\n .. fieldmatch N->V x\n .. decimate N->V x\n .. idet V->V x\n .. aresample A->A x\n";
    private const string Devices = " D  dshow           DirectShow capture\n";
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-test").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("9.1-essentials_build-www.gyan.dev", "63. 24.100", true)]
    [InlineData("2026-10-01-git-0b01ed76aa-full_build-www.gyan.dev", "63. 15.100", true)]
    [InlineData("5.1", "59. 37.100", true)]
    [InlineData("5.0.1", "59. 18.100", false)]
    [InlineData("4.3.1", "58. 91.100", false)]
    public void Knows_the_age_of_releases_and_development_builds(string name, string codecs, bool works)
    {
        InstalledFfmpeg copy = Copy(name, codecs)!;
        Assert.Equal(name, copy.Name);
        Assert.Equal(works, copy.IsUsable);
        Assert.Equal(!works, copy.IsTooOld);
    }

    [Fact]
    public void Refuses_a_copy_without_what_it_needs()
    {
        InstalledFfmpeg copy = InstalledFfmpeg.Read("a", Version("9.1", "63. 24.100"), Encoders("libx265").Replace("libx264", "other"), Filters, " D  lavfi  x\n")!;
        Assert.Equal(["libx264", "dshow"], copy.Missing);
        Assert.False(copy.IsUsable);
        Assert.Null(InstalledFfmpeg.Read("a", "something else", string.Empty, string.Empty, string.Empty));
    }

    [Fact]
    public void Prefers_more_codecs_and_then_the_newest()
    {
        InstalledFfmpeg old = Copy("4.3.1", "58. 91.100", "libsvtav1", "libx265", "libopus")!;
        InstalledFfmpeg full = Copy("8.0", "62. 11.100", "libsvtav1", "libx265")!;
        InstalledFfmpeg small = Copy("9.1", "63. 24.100", "libx265")!;
        InstalledFfmpeg smaller = Copy("9.0", "63. 1.100", "libx265")!;
        Assert.Same(full, InstalledFfmpeg.Best([old, smaller, small, full]));
        Assert.Same(small, InstalledFfmpeg.Best([old, smaller, small]));
        Assert.Null(InstalledFfmpeg.Best([old]));
    }

    [Fact]
    public void Replaces_only_the_codecs_it_lacks()
    {
        var wish = new EncodingOptions { Video = CopyVideo.Av1, Quality = 30, Audio = CopyAudio.Opus, MasterAudio = LosslessAudio.WavPack, Recording = LosslessVideo.Ffv1 };
        EncodingOptions small = wish.For(Copy("9.1", "63. 24.100"));
        Assert.Equal((CopyVideo.H264, CopyAudio.Aac, LosslessAudio.Flac, LosslessVideo.Ffv1), (small.Video, small.Audio, small.MasterAudio, small.Recording));
        Assert.Null(small.Quality);
        Assert.Equal(CopyVideo.H265, wish.For(Copy("9.1", "63. 24.100", "libx265")).Video);
        Assert.Equal(wish, wish.For(Copy("9.1", "63. 24.100", "libsvtav1", "libopus", "wavpack")));
        Assert.Equal(wish, wish.For(null));
    }

    [Fact]
    public void Finds_each_copy_once()
    {
        string deep = Directory.CreateDirectory(Path.Combine(_folder, "ffmpeg-9.1", "build", "bin")).FullName;
        File.WriteAllText(Path.Combine(_folder, "ffmpeg.exe"), string.Empty);
        File.WriteAllText(Path.Combine(deep, "ffmpeg.exe"), string.Empty);
        string[] found = InstalledFfmpeg.Search([(_folder, 0), (_folder.ToUpperInvariant(), 0), (".", 0), (Path.Combine(_folder, "none"), 0), (Path.Combine(_folder, "ffmpeg-9.1"), 2)]);
        Assert.Equal(2, found.Length);
    }

    [Fact]
    public async Task Survives_a_program_that_is_not_ffmpeg()
    {
        string fake = Path.Combine(_folder, "ffmpeg.exe");
        await File.WriteAllTextAsync(fake, "not a program");
        Assert.Null(await InstalledFfmpeg.CheckAsync(fake));
    }

    private static InstalledFfmpeg? Copy(string name, string codecs, params string[] extras) =>
        InstalledFfmpeg.Read(name, Version(name, codecs), Encoders(extras), Filters, Devices);

    private static string Version(string name, string codecs) =>
        $"ffmpeg version {name} Copyright (c) the FFmpeg developers\r\nlibavutil      61.  3.100 / 61.  3.100\r\nlibavcodec     {codecs} / {codecs}\r\n";

    private static string Encoders(params string[] extras) =>
        string.Concat(extras.Concat(["ffv1", "utvideo", "huffyuv", "flac", "aac", "libx264"]).Select(e => $" V....D {e}   words\r\n"));
}
