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

    [Fact]
    public async Task Stops_asking_once_there_is_enough()
    {
        var first = new Source("A", Tape("1", "A"), Tape("2", "A"), Tape("3", "A"));
        var second = new Source("B", Tape("4", "B"));
        ReleaseResults results = await new ReleaseSearch([first, second]).FindTitleAsync("Toy Story");

        Assert.Equal(["A"], results.Asked);
        Assert.Equal(0, second.Times);
    }

    [Fact]
    public async Task Merges_the_same_barcode_and_remembers_the_answer()
    {
        var first = new Source("A", Tape("0786936", "A"), Tape(null, "A"));
        var second = new Source("B", Tape("786936", "B") with { Year = 1996, Label = "Disney" });
        var search = new ReleaseSearch([first, second]);
        ReleaseResults results = await search.FindTitleAsync("toy story");
        await search.FindTitleAsync("Toy  Story ");

        Assert.Equal(2, results.Releases.Count);
        Assert.Equal((1996, "Disney", "A, B"), (results.Releases[0].Year!.Value, results.Releases[0].Label!, results.Releases[0].From));
        Assert.Equal(1, first.Times);
    }

    [Fact]
    public async Task Goes_on_when_a_source_fails_and_asks_it_again_next_time()
    {
        var broken = new Source("A") { Problem = new HttpRequestException("no", null, HttpStatusCode.TooManyRequests) };
        var search = new ReleaseSearch([broken, new Source("B", Tape("1", "B"))]);
        ReleaseResults results = await search.FindTitleAsync("Toy Story");
        await search.FindTitleAsync("Toy Story");

        Assert.Single(results.Releases);
        Assert.Contains("A has reached its limit", Assert.Single(results.Problems));
        Assert.Equal(2, broken.Times);
    }

    [Fact]
    public async Task Asks_abroad_only_when_wanted_and_drops_other_films()
    {
        var abroad = new Source("BnF", Tape("1", "BnF"), Tape("2", "BnF") with { Title = "Titanic" }) { International = true };
        var search = new ReleaseSearch([abroad]);

        Assert.Empty((await search.FindTitleAsync("Toy Story")).Asked);
        Assert.Single((await search.FindTitleAsync("Toy Story", true)).Releases);
        await Assert.ThrowsAsync<ArgumentException>(() => search.FindBarcodeAsync("our wedding"));
    }

    [Fact]
    public async Task Shops_find_tapes_but_not_shirts_and_look_at_a_second_page()
    {
        var web = new Web(
            (HttpStatusCode.OK, """{"items":[{"title":"Lion King VHS Tee","upc":"1","category":"Apparel"},{"title":"The Lion King [VHS] [1995]","upc":"765362977031","category":"Media > DVDs","brand":"Disney"}],"offset":5}"""),
            (HttpStatusCode.OK, """{"items":[],"offset":0}"""));
        Release tape = Assert.Single(await new UpcItemDb(new HttpClient(web)).FindTitleAsync("lion king", default));

        Assert.Equal(("The Lion King", 1995, "765362977031", "Disney"), (tape.Title, tape.Year!.Value, tape.Barcode!, tape.Label!));
        Assert.EndsWith("s=lion%20king%20vhs&offset=5", web.Asked[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task MusicBrainz_is_asked_again_when_busy()
    {
        var web = new Web(
            (HttpStatusCode.ServiceUnavailable, "{}"),
            (HttpStatusCode.OK, """{"releases":[{"title":"Live","date":"1994-11-15","country":"US","barcode":"720642454138","artist-credit":[{"name":"A Band"}],"label-info":[{"label":null},{"label":{"name":"Geffen"}}]}]}"""));
        Release tape = Assert.Single(await new MusicBrainz(new HttpClient(web), TimeSpan.Zero).FindTitleAsync("Live", default));

        Assert.Equal((1994, "Geffen", "US", "Live, A Band"), (tape.Year!.Value, tape.Label!, tape.Country!, tape.Details));
    }

    [Fact]
    public async Task French_tapes_keep_the_title_that_was_asked_for()
    {
        const string Xml = """
            <r xmlns:dc="http://purl.org/dc/elements/1.1/"><dc xmlns="http://www.openarchives.org/OAI/2.0/oai_dc/">
            <dc:title>Le roi lion / Roger Allers, réal.</dc:title><dc:date>1995</dc:date>
            <dc:description>Code à barres commercial : EAN 3459370076103</dc:description><dc:format>1 cass. vidéo ; VHS</dc:format></dc></r>
            """;
        Release tape = Assert.Single(await new FrenchLibrary(new HttpClient(new Web((HttpStatusCode.OK, Xml)))).FindTitleAsync("The Lion King", default));

        Assert.Equal(("Le roi lion (The Lion King)", 1995, "3459370076103"), (tape.Title, tape.Year!.Value, tape.Barcode!));
    }

    private static Release Tape(string? barcode, string source) => new("Toy Story", null, barcode, null, null, "Toy Story [VHS]", [source]);

    private sealed class Source(string name, params Release[] tapes) : IReleaseSource
    {
        public string Name => name;

        public bool International { get; init; }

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
