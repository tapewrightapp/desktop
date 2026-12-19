using System.Net;

namespace Tapewright.Library.Tests;

public class BarcodeLookupTests
{
    [Theory]
    [InlineData("A Walt Disney Masterpiece-The Lion King VHS Tape", "The Lion King")]
    [InlineData("Walt Disney Masterpiece Many Adventures Of Winnie The Pooh Vhs Clamshell", "Many Adventures Of Winnie The Pooh")]
    [InlineData("Pinocchio Walt Disney s Masterpiece (VHS Tape)", "Pinocchio")]
    [InlineData("robin hood (a walt disney masterpiece) [vhs]", "robin hood")]
    [InlineData("Hercules (A Walt Disney Masterpiece) [VHS] (0788805843)", "Hercules")]
    [InlineData("The Jungle Book, Fully Restored, Limited Edition, 30th Anniversary, Walt Disneys Masterpiece (VHS Ta", "The Jungle Book")]
    public void Finds_the_film_title_in_a_shop_title(string shop, string film) =>
        Assert.Equal(film, BarcodeLookup.CleanTitle(shop));

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"code":"OK","items":[{"title":"Aladdin [VHS]"}]}""", "Aladdin")]
    [InlineData(HttpStatusCode.OK, """{"code":"OK","items":[]}""", null)]
    [InlineData(HttpStatusCode.BadRequest, """{"code":"INVALID_UPC"}""", null)]
    public async Task Reads_the_answer(HttpStatusCode status, string body, string? title)
    {
        var service = new Service(status, body);
        using var http = new HttpClient(service);

        Assert.Equal(title, await new BarcodeLookup(http).FindTitleAsync("012345678905"));
        Assert.Equal("https://api.upcitemdb.com/prod/trial/lookup?upc=012345678905", service.Asked?.ToString());
    }

    [Fact]
    public async Task Reports_a_refusal_and_never_sends_other_text()
    {
        using var http = new HttpClient(new Service(HttpStatusCode.TooManyRequests, "{}"));
        var lookup = new BarcodeLookup(http);

        await Assert.ThrowsAsync<HttpRequestException>(() => lookup.FindTitleAsync("012345678905"));
        await Assert.ThrowsAsync<ArgumentException>(() => lookup.FindTitleAsync("our wedding"));
    }

    private sealed class Service(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
