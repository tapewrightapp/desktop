namespace Tapewright.Library.Tests;

public class VhsListTests
{
    private const string Csv = """
        id,upc,wikidata_id,title,vhs_year,edition,studio,catalog_number,status
        us-000001,765362977031,Q36479,The Lion King,1995,Masterpiece Collection,Walt Disney Home Video,2977,verified
        us-000002,765362977031,Q36479,The Lion King,1995,"Masterpiece Collection, second printing",Walt Disney Home Video,2977,verified
        us-000003,786936217612,Q36479,The Lion King,2003,Special Edition,,,candidate
        us-000004,012345678905,Q42,"Monsters, Inc.",,,,,verified
        us-000005,,Q171048,Toy Story,1996,Original release,,,verified
        """;

    [Fact]
    public void Keeps_only_checked_editions_with_a_barcode()
    {
        VhsList list = VhsList.Read(Csv);

        Assert.Equal(3, list.Count);
        Release monsters = Assert.Single(list.Of(42));
        Assert.Equal(("Monsters, Inc.", null, null), (monsters.Title, monsters.Year, monsters.Studio));
        Assert.True(monsters.IsLikely);
        Assert.Equal(0, VhsList.Read(string.Empty).Count);
        Assert.Equal(0, VhsList.Load(Path.Combine(Path.GetTempPath(), "no such list.csv")).Count);
    }

    [Fact]
    public async Task Finds_every_printing_of_a_barcode_offline()
    {
        var search = new ReleaseSearch([VhsList.Read(Csv), new Online()]);
        ReleaseResults results = await search.FindBarcodeAsync("0765362977031", online: false);

        Assert.Equal(2, results.Releases.Count);
        Assert.Equal(("Masterpiece Collection", 1995, "2977"), (results.Releases[0].Edition, results.Releases[0].Year, results.Releases[0].CatalogNumber));
        Assert.Contains("No. 2977", results.Releases[0].Facts, StringComparison.Ordinal);
        Assert.True(search.CanSearch(abroad: false, online: false));
        Assert.False(new ReleaseSearch([new Online()]).CanSearch(abroad: false, online: false));
    }

    [Fact]
    public async Task Matches_editions_by_film_number_rather_than_title()
    {
        var search = new ReleaseSearch([VhsList.Read(Csv)]);

        Assert.Equal(2, (await search.FindTitleAsync("The Lion King", film: 36479, online: false)).Releases.Count);
        Assert.Empty((await search.FindTitleAsync("The Lion King", film: 1, online: false)).Releases); // A remake of the same name.
    }

    private sealed class Online : IReleaseSource
    {
        public string Name => "Online";

        public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel) => throw new InvalidOperationException("Asked while offline");

        public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) => throw new InvalidOperationException("Asked while offline");
    }
}
