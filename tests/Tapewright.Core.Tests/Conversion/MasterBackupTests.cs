using System.Security.Cryptography;
using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public sealed class MasterBackupTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;

    private string Master => Path.Combine(_folder, "Masters", "Film.mkv");

    private string Copy => Path.Combine(_folder, "Backup", "Film.mkv");

    private string Status => Path.Combine(_folder, "status.json");

    public MasterBackupTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Master)!);
        File.WriteAllBytes(Master, RandomNumberGenerator.GetBytes(9_000_001)); // More than two blocks, and not a whole page.
        File.WriteAllText(TapeReport.PathFor(Master), "report");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task The_copy_and_its_report_are_the_same()
    {
        await RunAsync();
        Assert.Equal(File.ReadAllBytes(Master), File.ReadAllBytes(Copy));
        Assert.Equal("report", File.ReadAllText(TapeReport.PathFor(Copy)));
        Assert.Equal((true, "identical to the master"), (ConversionStatus.Read(Status)!.Finished, ConversionStatus.Read(Status)!.Steps[1].Result));

        await RunAsync(); // Again, it only checks.
        Assert.Equal("a copy was already there", ConversionStatus.Read(Status)!.Steps[0].Result);
    }

    [Fact]
    public async Task A_different_file_is_never_replaced()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Copy)!);
        File.WriteAllText(Copy, "something else");
        await Assert.ThrowsAsync<InvalidDataException>(RunAsync);
        Assert.Equal("something else", File.ReadAllText(Copy));
    }

    [Fact]
    public async Task A_master_is_not_backed_up_onto_itself()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new MasterBackup().RunAsync(Master, Path.GetDirectoryName(Master)!));
        Assert.Equal(9_000_001, new FileInfo(Master).Length);
    }

    private Task RunAsync() => new MasterBackup().RunAsync(Master, Path.GetDirectoryName(Copy)!, Status);
}
