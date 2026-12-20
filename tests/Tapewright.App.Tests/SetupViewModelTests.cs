using Tapewright.Core;

namespace Tapewright.App.Tests;

public sealed class SetupViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-test").FullName;
    private readonly HttpClient _http = new();

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task Uses_the_best_copy_without_asking()
    {
        InstalledFfmpeg old = Copy("old", "4.3.1", 58), good = Copy("good", "9.1", 63);
        var setup = new FfmpegSetup(Path.Combine(_folder, "own")) { UsesProjectCopy = false };
        SetupViewModel model = Model(setup, old, good);
        int ready = 0;
        model.Ready += () => ready++;
        await model.StartAsync();

        Assert.False(model.IsNeeded);
        Assert.Equal(1, ready);
        Assert.Equal(good.Program, setup.Find());
        Assert.Contains("9.1", model.InUse, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Explains_why_an_old_copy_is_not_enough()
    {
        var setup = new FfmpegSetup(Path.Combine(_folder, "own")) { UsesProjectCopy = false };
        SetupViewModel model = Model(setup, Copy("old", "4.3.1", 58));
        await model.StartAsync();

        Assert.True(model.IsNeeded);
        Assert.True(model.CanStart);
        Assert.Null(setup.Find());
        Assert.Contains("too old (4.3.1)", model.Text, StringComparison.Ordinal);
        Assert.Contains("105 MB", model.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_working_copy_if_a_worse_one_is_chosen()
    {
        InstalledFfmpeg old = Copy("old", "4.3.1", 58), good = Copy("good", "9.1", 63);
        var setup = new FfmpegSetup(Path.Combine(_folder, "own")) { UsesProjectCopy = false };
        SetupViewModel model = Model(setup, old, good);
        await model.ChooseAsync(good.Program);
        await model.ChooseAsync(old.Program);

        Assert.Equal(good.Program, setup.Find());
        Assert.Contains("Still using", model.InUse, StringComparison.Ordinal);
    }

    private SetupViewModel Model(FfmpegSetup setup, params InstalledFfmpeg[] copies) => new(setup, _http, FfmpegPackage.Recommended)
    {
        Search = () => Task.FromResult<IReadOnlyList<InstalledFfmpeg>>(copies),
        Check = program => Task.FromResult(copies.FirstOrDefault(c => c.Program == program)),
    };

    private InstalledFfmpeg Copy(string file, string name, int codecs)
    {
        string path = Path.Combine(_folder, file + ".exe");
        File.WriteAllText(path, string.Empty);
        return new InstalledFfmpeg(path, name, new Version(codecs, 50), [], new HashSet<string>(["libx264", "libx265"]));
    }
}
