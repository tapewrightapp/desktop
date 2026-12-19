namespace Tapewright.Core.Tests;

public sealed class MasterMakerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-test").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Equal_fingerprints_are_counted_and_headers_ignored() =>
        Assert.Equal(2, MasterMaker.Compare(Write("a", "#x\n0, 0, aa\n0, 33, bb"), Write("b", "#y\n0, 0, aa\n0, 33, bb")));

    [Theory]
    [InlineData("0, 0, aa\n0, 33, cc")] // Another picture.
    [InlineData("0, 0, aa\n0, 34, bb")] // Another time.
    [InlineData("0, 0, aa")]
    [InlineData("0, 0, aa\n0, 33, bb\n0, 66, cc")]
    [InlineData("")]
    public void Any_difference_is_refused(string after) =>
        Assert.Throws<InvalidDataException>(() => MasterMaker.Compare(Write("a", "0, 0, aa\n0, 33, bb"), Write("b", after)));

    [Fact]
    public async Task An_existing_master_is_never_replaced()
    {
        string master = Write("master.mkv", "precious");
        await Assert.ThrowsAsync<IOException>(() => new MasterMaker("none").MakeAsync(Write("tape.mkv", "x"), master, null));
        Assert.Equal("precious", File.ReadAllText(master));
    }

    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text);
        return path;
    }
}
