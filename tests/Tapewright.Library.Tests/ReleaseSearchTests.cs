using System.Net;

namespace Tapewright.Library.Tests;

public class ReleaseSearchTests
{
    [Theory]
    [InlineData("765362977031", "Walt Disney Home Video")]
    [InlineData("0786936217612", "Buena Vista Home Entertainment")]
    [InlineData("12257239034", "Walt Disney Home Video")]
    [InlineData("086162186646", "20th Century Fox Home Entertainment")]
    [InlineData("765362977032", null)] // A typing error.
    [InlineData("747960426104", null)] // A seller's own number.
    [InlineData("5017182297727", null)]
    public void Knows_which_studio_issued_a_barcode(string barcode, string? studio) =>
        Assert.Equal(studio, Studios.Issuer(barcode));

    [Theory]
    [InlineData("Ghostbusters 2", "Ghostbusters", true)]
    [InlineData("The Real Ghostbusters - Vol. 6 Revenge Of Murray", "Ghostbusters", true)]
    [InlineData("Ghostbusters II", "Ghostbusters II", false)]
    [InlineData("Toy Story 2", "Toy Story 2", false)]
    [InlineData("Apollo 13", "Apollo 13", false)]
    [InlineData("GHOSTBUSTERS 1996 Gold Case", "Ghostbusters", false)]
    public void Tells_sequels_apart(string found, string wanted, bool sequel) =>
        Assert.Equal(sequel, ReleaseSearch.IsSequel(found, wanted));

    [Fact]
    public async Task Asks_every_source_for_a_film_and_remembers_the_answer()
    {
        var first = new Source("A", Tape("2"), Tape("1") with { Edition = "Special Edition" }, Tape("01"), Tape("3") with { Title = "Titanic" });
        var second = new Source("B", Tape("4"), Tape("1") with { Year = 1995 });
        var abroad = new Source("C", Tape("5") with { Country = "France" }) { IsAbroad = true };
        var search = new ReleaseSearch([first, second, abroad]);
        ReleaseResults results = await search.FindTitleAsync("Toy Story");
        await search.FindTitleAsync("toy  story ");

        Assert.Equal(["1", "2", "4"], results.Releases.Select(r => r.Barcode));
        Assert.Equal(("Special Edition", 1995, 3), (results.Releases[0].Edition, results.Releases[0].Year, results.Releases[0].Mentions));
        Assert.Equal((1, 1, 0), (first.Times, second.Times, abroad.Times));

        results = await search.FindTitleAsync("Toy Story", abroad: true);
        Assert.Equal("5", results.Releases[^1].Barcode);
    }

    [Fact]
    public async Task A_catalogue_with_another_title_means_another_film()
    {
        Release film = new("Platoon", null, 1995, "1", "CBS Fox");
        Release[] tapes = [film, film with { Title = "Platoon 1", Barcode = "2" }, film with { Title = "Platoon leader", Barcode = "3" }];
        ReleaseResults catalogue = await new ReleaseSearch([new Source("A", tapes) { HasCleanTitles = true }]).FindTitleAsync("Platoon");
        ReleaseResults shop = await new ReleaseSearch([new Source("B", tapes)]).FindTitleAsync("Platoon");

        Assert.Equal(["1", "2"], catalogue.Releases.Where(r => r.IsLikely).Select(r => r.Barcode));
        Assert.Equal(3, shop.Releases.Count(r => r.IsLikely)); // Shops add words to every title.
    }

    [Fact]
    public async Task Keeps_answers_and_facts_about_sources_only_where_allowed()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("tapewright-tests-").FullName, "library.db");
        var free = new Source("Free", Tape("1") with { Country = "France" }, Tape("2")) { MayBeKept = true };
        var shop = new Source("Shop", Tape("2"));
        using (var library = new TapeLibrary(path))
        {
            for (int visit = 0; visit < 2; visit++)
            {
                ReleaseResults results = await new ReleaseSearch([free, shop], store: library).FindTitleAsync("Toy Story");
                Assert.Equal(["2", "1"], results.Releases.Select(r => r.Barcode));
                Assert.Equal("France", results.Releases[1].Country);
            }

            Assert.Equal((1, 2), (free.Times, shop.Times));
            Assert.Equal([("Free", 1, 2, 1), ("Shop", 2, 2, 0)], library.Sources().Select(s => (s.Source, s.Asked, s.Found, s.OnlyHere)));
        }

        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public void Knows_when_no_source_covers_the_tapes()
    {
        var search = new ReleaseSearch([new Source("France") { IsAbroad = true }]);
        Assert.False(search.CanSearch(abroad: false));
        Assert.True(search.CanSearch(abroad: true));
    }

    [Fact]
    public async Task Stops_at_the_first_source_that_knows_a_barcode()
    {
        var first = new Source("A", Tape("765362977031"));
        var second = new Source("B");
        await new ReleaseSearch([first, second]).FindBarcodeAsync("765362977031");
        Assert.Equal((1, 0), (first.Times, second.Times));
    }

    [Fact]
    public async Task Reads_tapes_from_the_french_library()
    {
        const string Film = """<m:datafield tag="200"><m:subfield code="a">Le roi lion</m:subfield></m:datafield><m:datafield tag="500"><m:subfield code="a">The lion king</m:subfield></m:datafield>""";
        var web = new Web((HttpStatusCode.OK, $"""
            <r xmlns:m="info:lc/xmlns/marcxchange-v2">
            <m:record>{Film}<m:datafield tag="215"><m:subfield code="a">1 DVD</m:subfield></m:datafield></m:record>
            <m:record>{Film}
            <m:datafield tag="073"><m:subfield code="a">3459374297702</m:subfield></m:datafield>
            <m:datafield tag="210"><m:subfield code="c">[Buena vista home entertainment [éd.]]</m:subfield><m:subfield code="d">[1995 (DL)]</m:subfield></m:datafield>
            <m:datafield tag="215"><m:subfield code="a">1 cass. vidéo</m:subfield><m:subfield code="c">coul., SECAM</m:subfield><m:subfield code="d">1/2 pouce VHS</m:subfield></m:datafield></m:record></r>
            """));
        Release tape = Assert.Single(await new FrenchLibrary(new HttpClient(web)).FindTitleAsync("The Lion King", default));

        Assert.Equal(("The lion king", 1995, "3459374297702"), (tape.Title, tape.Year, tape.Barcode));
        Assert.Equal(("Buena vista home entertainment", "France (SECAM)"), (tape.Studio, tape.Country));
        Assert.StartsWith("Bibliothèque nationale de France", tape.Source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Goes_on_when_a_source_fails_and_asks_it_again_next_time()
    {
        var broken = new Source("A") { Problem = new HttpRequestException("no", null, HttpStatusCode.TooManyRequests) };
        var search = new ReleaseSearch([broken, new Source("B", Tape("1"))]);
        ReleaseResults results = await search.FindTitleAsync("Toy Story");
        await search.FindTitleAsync("Toy Story");

        Assert.Single(results.Releases);
        Assert.Contains("A has reached its limit", Assert.Single(results.Problems));
        Assert.Equal(2, broken.Times);
        await Assert.ThrowsAsync<ArgumentException>(() => search.FindBarcodeAsync("our wedding"));
    }

    private static Release Tape(string barcode) => new("Toy Story", null, null, barcode, null);

    private sealed class Source(string name, params Release[] tapes) : IReleaseSource
    {
        public string Name => name;

        public bool IsAbroad { get; init; }

        public bool MayBeKept { get; init; }

        public bool HasCleanTitles { get; init; }

        public Exception? Problem { get; init; }

        public int Times { get; private set; }

        public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel)
        {
            Times++;
            return Problem is null ? Task.FromResult<IReadOnlyList<Release>>(tapes) : throw Problem;
        }

        public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) => FindTitleAsync(barcode, cancel);
    }

    private sealed class Web(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            (HttpStatusCode status, string body) = answers[Asked.Count];
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
