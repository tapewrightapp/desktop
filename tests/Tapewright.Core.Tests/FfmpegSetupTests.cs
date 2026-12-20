using System.IO.Compression;
using System.Security.Cryptography;

namespace Tapewright.Core.Tests;

public sealed class FfmpegSetupTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-test").FullName;

    private string Own => Path.Combine(_folder, "ffmpeg.exe");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public async Task Keeps_the_program_and_its_licence()
    {
        byte[] zip = Zip();
        await new FfmpegSetup(_folder).InstallAsync(new HttpClient(new Web(zip)), Package(zip));

        Assert.Equal("program", File.ReadAllText(Own));
        Assert.Equal(["LICENSE", "ffmpeg.exe"], Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(Own, new FfmpegSetup(_folder).Find());
    }

    [Fact]
    public async Task Refuses_any_other_file()
    {
        byte[] zip = Zip();
        FfmpegPackage package = Package(zip);
        zip[^1] ^= 1;
        await Assert.ThrowsAsync<InvalidDataException>(() => new FfmpegSetup(_folder).InstallAsync(new HttpClient(new Web(zip)), package));

        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task The_edition_with_more_codecs_wins_and_brings_its_libraries()
    {
        byte[] zip = Zip();
        File.WriteAllText(Own, string.Empty);
        new FfmpegSetup(_folder).Choose(Own);
        await new FfmpegSetup(_folder).InstallAsync(new HttpClient(new Web(zip)), Package(zip) with { HasLibraries = true });

        string more = Path.Combine(_folder, "more");
        Assert.Equal(["LICENSE", "avcodec.dll", "ffmpeg.exe"], Directory.GetFiles(more).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(Path.Combine(more, "ffmpeg.exe"), new FfmpegSetup(_folder).Find());
    }

    [Fact]
    public void A_chosen_copy_comes_first()
    {
        string mine = Path.Combine(_folder, "mine.exe");
        File.WriteAllText(Own, string.Empty);
        File.WriteAllText(mine, string.Empty);
        new FfmpegSetup(_folder).Choose(mine);
        Assert.Equal(mine, new FfmpegSetup(_folder).Find());

        File.Delete(mine);
        Assert.Equal(Own, new FfmpegSetup(_folder).Find());
    }

    private static FfmpegPackage Package(byte[] zip) => new(new Uri("https://example.test/a.zip"), Convert.ToHexString(SHA256.HashData(zip)), 1);

    private static byte[] Zip()
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
        {
            foreach ((string name, string text) in new[] { ("a/bin/ffmpeg.exe", "program"), ("a/bin/ffplay.exe", "other"), ("a/bin/avcodec.dll", "library"), ("a/LICENSE", "GPL") })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return file.ToArray();
    }

    private sealed class Web(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(body) });
    }
}
