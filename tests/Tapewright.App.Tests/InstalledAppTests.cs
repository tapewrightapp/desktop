using Tapewright.Library;

namespace Tapewright.App.Tests;

public sealed class InstalledAppTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tapewright-test").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void TakesOverThePortableAppsLibraryOnlyOnce()
    {
        string from = Path.Combine(_root, "portable"), to = Path.Combine(_root, "installed");
        using (var old = new TapeLibrary(Path.Combine(from, "library.db")))
        {
            old.Add("Summer at the lake", null);
            File.WriteAllText(Path.Combine(from, "settings.json"), "{}");

            App.BringAlong(from, to); // Even while the portable app is open.
            old.Add("Later", null);
        }

        App.BringAlong(from, to);
        using var library = new TapeLibrary(Path.Combine(to, "library.db"));
        Assert.Equal(["Summer at the lake"], library.All().Select(t => t.Title));
        Assert.True(File.Exists(Path.Combine(to, "settings.json")));
    }

    [Fact]
    public void ThePortableAppKeepsEverythingInOnePlace()
    {
        Assert.False(AppInfo.IsInstalled);
        Assert.Equal(AppSettings.Cache, AppSettings.Home);
    }
}
