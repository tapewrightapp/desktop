using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public sealed class MasterFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-test").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Equal_fingerprints_are_counted_and_headers_ignored() =>
        Assert.Equal(2, MasterFile.Compare(Write("a", "#x\n0, 0, aa\n0, 33, bb"), Write("b", "#y\n0, 0, aa\n0, 33, bb")));

    [Theory]
    [InlineData("0, 0, aa\n0, 33, cc")] // Another picture.
    [InlineData("0, 0, aa\n0, 34, bb")] // Another time.
    [InlineData("0, 0, aa")]
    [InlineData("0, 0, aa\n0, 33, bb\n0, 66, cc")]
    [InlineData("")]
    public void Any_difference_is_refused(string after) =>
        Assert.Throws<InvalidDataException>(() => MasterFile.Compare(Write("a", "0, 0, aa\n0, 33, bb"), Write("b", after)));

    [Theory]
    [InlineData("Masters/Film.mkv")]
    [InlineData("Plex/Film/Film.mp4")]
    public async Task An_existing_file_is_never_replaced(string name)
    {
        string existing = Write(name, "precious");
        await Assert.ThrowsAsync<IOException>(() =>
            new TapeConverter("none").ConvertAsync(new ConversionRequest(Write("tape.mkv", "x"), _folder, "Film")));
        Assert.Equal("precious", File.ReadAllText(existing));
    }

    [Fact]
    public async Task A_growing_file_is_read_until_its_writer_closes_it()
    {
        string path = Path.Combine(_folder, "growing");
        using var copy = new MemoryStream();
        Task copying;
        using (var writer = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite, 1))
        {
            writer.Write([1, 2, 3]);
            Assert.True(GrowingFile.IsBeingWritten(path));
            copying = GrowingFile.CopyToAsync(path, copy);
            await Task.Delay(600);
            Assert.False(copying.IsCompleted);
            writer.Write([4, 5]);
        }

        await copying.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal([1, 2, 3, 4, 5], copy.ToArray());
        Assert.False(GrowingFile.IsBeingWritten(path));
    }

    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }
}
