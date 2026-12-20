using System.Text;

namespace Tapewright.Library.Tests;

/// <summary>Asks the real services about real tapes, to see how good they are. Uses up part of the day's limits.</summary>
/// <remarks>Set TAPEWRIGHT_ONLINE to a file for the report, and run only this test.</remarks>
public class OnlineBenchmark
{
    private static readonly (string Title, int Year, string Why)[] Tapes =
    [
        ("The Lion King", 1994, "several editions"),
        ("Toy Story", 1995, "a sequel with nearly the same name"),
        ("Dirty Dancing", 1987, "Vestron, a company that is gone"),
        ("Platoon", 1986, "HBO and LIVE"),
        ("The Land Before Time", 1988, "many sequels"),
        ("Star Wars", 1977, "box sets"),
        ("Halloween", 1978, "small distributors and remakes"),
        ("Amélie", 2001, "a foreign film"),
        ("Rudolph the Red-Nosed Reindeer", 1964, "Family Home Entertainment"),
        ("Nirvana Live! Tonight! Sold Out!!", 1994, "a concert"),
    ];

    [Fact]
    public async Task Compare_the_sources()
    {
        if (Environment.GetEnvironmentVariable("TAPEWRIGHT_ONLINE") is not { Length: > 0 } file)
        {
            return;
        }

        string folder = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Tapewright/0.1");
        var report = new StringBuilder();
        using (var library = new TapeLibrary(Path.Combine(folder, "library.db")))
        {
            var search = new ReleaseSearch([new UpcItemDb(http), new MusicBrainz(http), new FrenchLibrary(http)], store: library);
            foreach ((string title, int year, string why) in Tapes)
            {
                ReleaseResults results = await search.FindTitleAsync(title, abroad: true, year);
                report.AppendLine($"\n{title} ({year}), {why}: {results.Releases.Count(r => r.IsLikely)} likely, {results.Releases.Count(r => !r.IsLikely)} less certain. {string.Join(' ', results.Problems)}");
                foreach (Release release in results.Releases)
                {
                    report.AppendLine($"  {release.Evidence,2}  {release.Title} | {release.Name} | {release.Facts} | {release.Barcode}");
                }

                await Task.Delay(TimeSpan.FromSeconds(16)); // UPCitemdb allows two searches in half a minute.
            }

            report.AppendLine();
            foreach (SourceFacts f in library.Sources())
            {
                report.AppendLine(f.ToString());
            }
        }

        await File.WriteAllTextAsync(file, report.ToString());
        Directory.Delete(folder, recursive: true);
    }
}
