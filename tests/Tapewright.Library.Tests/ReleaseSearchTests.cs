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
    public async Task Keeps_only_us_tapes_with_a_barcode_from_a_studio()
    {
        var web = new Web((HttpStatusCode.OK, """
            {"items":[
            {"title":"A Walt Disney Masterpiece-The Lion King VHS Tape","upc":"765362977031"},
            {"title":"Men s Lion King Retro VHS Tape Cover Graphic Tee","upc":"192715663875"},
            {"title":"The Lion King MASTERPIECE COLLECTION VHS #2977","upc":"786936238433"},
            {"title":"Titanic Hebrew Cover Israeli Vhs","upc":"097361549163"},
            {"title":"The Lion King [DVD]","upc":"786936217612"},
            {"title":"Titanic (VHS, 1998, 2-Tape Set)","upc":"097363348122"}]}
            """));
        IReadOnlyList<Release> tapes = await new UpcItemDb(new HttpClient(web)).FindTitleAsync("any", default);

        Assert.Equal(
            [new("The Lion King", "Masterpiece Collection", null, "765362977031", "Walt Disney Home Video"), new("Titanic", null, 1998, "097363348122", "Paramount Home Video")],
            tapes);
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
    public async Task Stops_when_a_source_knows_the_film_and_remembers_it()
    {
        var first = new Source("A", Tape("2"), Tape("1") with { Edition = "Special Edition" }, Tape("01"), Tape("3") with { Title = "Titanic" });
        var second = new Source("B", Tape("4"));
        var search = new ReleaseSearch([first, second]);
        ReleaseResults results = await search.FindTitleAsync("Toy Story");
        await search.FindTitleAsync("toy  story ");

        Assert.Equal(["1", "2"], results.Releases.Select(r => r.Barcode));
        Assert.Equal((1, 0), (first.Times, second.Times));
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

        Assert.Equal(
            new Release("Live", null, 1994, "720642454138", "Geffen"),
            Assert.Single(await new MusicBrainz(new HttpClient(web), TimeSpan.Zero).FindTitleAsync("Live", default)));
    }

    private static Release Tape(string barcode) => new("Toy Story", null, null, barcode, null);

    private sealed class Source(string name, params Release[] tapes) : IReleaseSource
    {
        public string Name => name;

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
