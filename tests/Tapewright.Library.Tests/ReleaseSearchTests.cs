using System.Net;

namespace Tapewright.Library.Tests;

public class ReleaseSearchTests
{
    [Theory]
    [InlineData("A Walt Disney Masterpiece-The Lion King VHS Tape", "The Lion King")]
    [InlineData("Walt Disney The Lion King The Special Edition VHS Platinum EDITION/NEW/SEAL", "The Lion King")]
    [InlineData("Lion King Walt Disney Masterpiece Vhs Sealed", "Lion King")]
    [InlineData("Walt Disney Masterpiece Many Adventures Of Winnie The Pooh Vhs Clamshell", "Many Adventures Of Winnie The Pooh")]
    [InlineData("Pinocchio Walt Disney s Masterpiece (VHS Tape)", "Pinocchio")]
    [InlineData("robin hood (a walt disney masterpiece) [vhs]", "robin hood")]
    [InlineData("Hercules (A Walt Disney Masterpiece) [VHS] (0788805843)", "Hercules")]
    [InlineData("The Jungle Book, Fully Restored, Limited Edition, 30th Anniversary, Walt Disneys Masterpiece (VHS Ta", "The Jungle Book")]
    public void Finds_the_film_title_in_a_shop_title(string shop, string film) =>
        Assert.Equal(film, UpcItemDb.CleanTitle(shop));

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
    [InlineData("A Walt Disney Masterpiece-The Lion King VHS Tape", "Masterpiece Collection")]
    [InlineData("Walt Disney The Lion King The Special Edition VHS Platinum EDITION/NEW", "Platinum Edition, Special Edition")]
    [InlineData("The Jungle Book, Fully Restored, 30th Anniversary (VHS Ta", "30th Anniversary Edition")]
    [InlineData("Home Alone Vhs", null)]
    public void Names_the_edition(string listing, string? edition) =>
        Assert.Equal(edition, UpcItemDb.EditionName(listing));

    [Fact]
    public async Task Keeps_only_us_tapes_and_trusts_known_studios_more()
    {
        var web = new Web((HttpStatusCode.OK, """
            {"items":[
            {"title":"A Walt Disney Masterpiece-The Lion King VHS Tape","upc":"765362977031"},
            {"title":"Men s Lion King Retro VHS Tape Cover Graphic Tee","upc":"192715663875"},
            {"title":"The Lion King MASTERPIECE COLLECTION VHS #2977","upc":"786936238433"},
            {"title":"Titanic Hebrew Cover Israeli Vhs","upc":"097361549163"},
            {"title":"The Lion King [DVD]","upc":"786936217612"},
            {"title":"The Lion King VHS","upc":"5017182297727"},
            {"title":"The Lion King VHS","upc":"400000000008"},
            {"title":"Small Film VHS","upc":"747960426104"},
            {"title":"Titanic (VHS, 1998, 2-Tape Set)","upc":"097363348122"}]}
            """));
        IReadOnlyList<Release> tapes = await new UpcItemDb(new HttpClient(web)).FindTitleAsync("any", default);

        Assert.Equal(
            [new("The Lion King", "Masterpiece Collection", null, "765362977031", "Walt Disney Home Video"), new("Small Film", null, null, "747960426104", null), new("Titanic", null, 1998, "097363348122", "Paramount Home Video")],
            tapes);
        Assert.Equal([true, false, true], tapes.Select(t => t.IsLikely));
    }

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
    public async Task Other_evidence_makes_up_for_an_unknown_company()
    {
        var web = new Web((HttpStatusCode.OK, """
            {"items":[
            {"title":"Small Film VHS #26104","upc":"747960426104"},
            {"title":"Small Film (VHS, 1985)","upc":"012257239034"},
            {"title":"Small Film Special Edition (VHS, 1996)","upc":"717951000002"}]}
            """));
        ReleaseResults results = await new ReleaseSearch([new UpcItemDb(new HttpClient(web))]).FindTitleAsync("The Small Film", year: 1990);

        Release small = results.Releases.Single(r => r.Barcode == "747960426104");
        Assert.Equal((false, null), (small.IsLikely, small.Studio)); // One short of enough.
        Assert.True((small with { Mentions = 2 }).IsLikely);
        Assert.False(results.Releases.Single(r => r.Barcode == "012257239034").IsLikely); // Older than the film.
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
    public async Task Stops_at_the_first_source_that_knows_a_barcode()
    {
        var first = new Source("A", Tape("765362977031"));
        var second = new Source("B");
        await new ReleaseSearch([first, second]).FindBarcodeAsync("765362977031");
        Assert.Equal((1, 0), (first.Times, second.Times));
    }

    [Fact]
    public async Task UPCitemdb_is_not_asked_again_before_its_limit_ends()
    {
        var clock = new Clock();
        var web = new Web((HttpStatusCode.TooManyRequests, "{}"), (HttpStatusCode.OK, "{}"), (HttpStatusCode.OK, """{"items":[]}""")) { Reset = clock.Now.AddHours(2) };
        var source = new UpcItemDb(new HttpClient(web), clock);

        await Assert.ThrowsAsync<LimitReachedException>(() => source.FindTitleAsync("any", default));
        await Assert.ThrowsAsync<LimitReachedException>(() => source.FindTitleAsync("any", default));
        Assert.Single(web.Asked);

        await source.FindBarcodeAsync("765362977031", default); // Has its own limit.
        clock.Now = clock.Now.AddHours(3);
        await source.FindTitleAsync("any", default);
        Assert.Equal(3, web.Asked.Count);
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

    [Fact]
    public async Task MusicBrainz_is_asked_again_when_busy()
    {
        var web = new Web(
            (HttpStatusCode.ServiceUnavailable, "{}"),
            (HttpStatusCode.OK, """{"releases":[{"title":"No barcode"},{"title":"Live","date":"1994-11-15","barcode":"720642454138","label-info":[{"label":null},{"label":{"name":"Geffen"}}]}]}"""));

        IReadOnlyList<Release> tapes = await new MusicBrainz(new HttpClient(web), TimeSpan.Zero).FindTitleAsync("Live", default);
        Assert.Equal([new("No barcode", null, null, string.Empty, null), new("Live", null, 1994, "720642454138", "Geffen")], tapes);
        Assert.NotNull(tapes[0].Caution);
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

        public DateTimeOffset? Reset { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            (HttpStatusCode status, string body) = answers[Asked.Count];
            Asked.Add(request.RequestUri!.AbsoluteUri);
            var answer = new HttpResponseMessage(status) { Content = new StringContent(body) };
            if (status == HttpStatusCode.TooManyRequests && Reset is { } reset)
            {
                answer.Headers.Add("X-RateLimit-Reset", reset.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return Task.FromResult(answer);
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
