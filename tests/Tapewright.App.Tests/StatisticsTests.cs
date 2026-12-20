using System.Net;
using System.Text.Json.Nodes;
using Tapewright.Core;
using Tapewright.Core.Conversion;

namespace Tapewright.App.Tests;

public sealed class StatisticsTests : IDisposable
{
    private static readonly RecorderStatus Ended =
        new(TimeSpan.FromMinutes(97), true, 1, 3, 0, 29.97, 0, [], 0, 0, [], 1, 1, "end of tape");

    private readonly string _root = Directory.CreateTempSubdirectory("tapewright-test").FullName;
    private readonly Web _web = new();
    private readonly SettingsViewModel _settings;

    public StatisticsTests() => _settings = new SettingsViewModel(Path.Combine(_root, "settings.json"));

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task SendsNothingBeforeTheUserHasChosen()
    {
        using Statistics statistics = Make();
        statistics.Start();
        statistics.RecordingFinished(Ended, null);
        await statistics.Sending;

        Assert.True(statistics.MustAsk);
        Assert.Empty(_web.Bodies);
        Assert.Null(_settings.Current.InstallId);
    }

    [Fact]
    public async Task SendsNothingOnceTurnedOff()
    {
        using Statistics statistics = Make();
        statistics.Choose(true);
        await statistics.Sending;
        int before = _web.Bodies.Count;
        _settings.SendStatistics = false;
        statistics.RecordingFinished(Ended, null);
        await statistics.Sending;

        Assert.Equal(2, before);
        Assert.Equal(before, _web.Bodies.Count);
        Assert.False(statistics.MustAsk);
        Assert.Null(_settings.Current.InstallId);
        Assert.DoesNotContain("InstallId\": \"", File.ReadAllText(Path.Combine(_root, "settings.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendsNothingWhenOnlyRecordingOrFromABuildWithoutAnAddress()
    {
        using Statistics own = new(_settings, _root, null, new HttpClient(_web));
        own.Choose(true);
        own.RecordingFinished(Ended, null);
        Assert.False(own.MustAsk);

        using Statistics official = Make();
        _settings.JustRecord = true;
        official.RecordingFinished(Ended, null);
        await Task.WhenAll(own.Sending, official.Sending);
        Assert.Empty(_web.Bodies);
    }

    [Fact]
    public void TheRecommendedSettingsKeepTheAnswer()
    {
        using Statistics statistics = Make();
        statistics.Choose(false);
        _settings.ResetCommand.Execute(null);
        Assert.False(_settings.SendStatistics);
        Assert.False(statistics.MustAsk);
    }

    [Fact]
    public async Task SendsOnlyWhatThePrivacyPolicyLists()
    {
        using Statistics statistics = Make();
        statistics.Choose(true);
        statistics.RecordingFinished(Ended, "GV-USB2, Analog Capture");
        statistics.RecordingFailed("nothingArrived", "Anna's iPhone");
        statistics.SetupFinished(true);
        string[] asked = ["--convert", @"C:\Users\Anna\Summer at the lake.mkv", "--copies", "WholeTape", "--extras", "Master, Crop", "--nvidia", "True", "--encoding", new EncodingOptions().ToJson()];
        statistics.ConversionFinished(
            new ConversionStatus("Summer at the lake", 5, default, default, false, TimeSpan.FromMinutes(97), [], [], [], false, @"C:\Users\Anna\x is full"), asked);
        await statistics.Sending;

        string policy = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PRIVACY.md"));
        Assert.Equal(6, _web.Bodies.Count);
        foreach (string body in _web.Bodies)
        {
            JsonObject sent = JsonNode.Parse(body)!.AsArray().Single()!.AsObject();
            Assert.EndsWith(":00:00Z", (string)sent["receivedAt"]!, StringComparison.Ordinal);
            Assert.DoesNotContain(_settings.Current.InstallId!, body, StringComparison.Ordinal);
            foreach (string personal in new[] { "Anna", "Summer", "Users", "full", Environment.UserName, Environment.MachineName })
            {
                Assert.DoesNotContain(personal, body, StringComparison.OrdinalIgnoreCase);
            }

            foreach ((string key, JsonNode? _) in sent)
            {
                Assert.Contains($"`{key}`", policy, StringComparison.Ordinal);
            }

            Assert.Contains($"`{sent["type"]}`", policy, StringComparison.Ordinal);
        }

        string recording = _web.Bodies.Single(b => b.Contains("Recording.finished", StringComparison.Ordinal));
        Assert.Contains("\"endOfTape\"", recording, StringComparison.Ordinal);
        Assert.Contains("\"90-119 min\"", recording, StringComparison.Ordinal);
        Assert.Contains("\"1-10\"", recording, StringComparison.Ordinal);
        Assert.All(_web.Addresses, a => Assert.Equal("https://nom.telemetrydeck.com/v3/org.example/", a));
        Assert.Contains("Recording.finished", File.ReadAllText(statistics.SentFile), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TellsTheKindOfACrashButNotItsMessage()
    {
        using (Statistics first = Make())
        {
            first.Choose(true);
            first.Start();
            await first.Sending;
            try
            {
                throw new IOException(@"C:\Users\Anna\Summer at the lake.mkv is in use");
            }
            catch (IOException problem)
            {
                first.Keep(problem);
            }
        }

        _web.Bodies.Clear();
        using Statistics second = Make();
        second.Start();
        await second.Sending;
        string crash = Assert.Single(_web.Bodies, b => b.Contains("Error.occurred", StringComparison.Ordinal));
        Assert.Contains("IOException in Tapewright.App.Tests.StatisticsTests", crash, StringComparison.Ordinal);
        Assert.DoesNotContain("Anna", crash, StringComparison.Ordinal);
        Assert.Contains("Anna", File.ReadAllText(Path.Combine(_root, "last crash.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoticesThatTheAppVanished()
    {
        File.WriteAllText(Path.Combine(_root, "running"), "x");
        using (Statistics first = Make())
        {
            first.Choose(true);
            first.Start();
            await first.Sending;
            Assert.Contains(_web.Bodies, b => b.Contains("App.endedUnexpectedly", StringComparison.Ordinal));
        }

        _web.Bodies.Clear();
        using Statistics second = Make();
        second.Start();
        await second.Sending;
        Assert.DoesNotContain(_web.Bodies, b => b.Contains("App.endedUnexpectedly", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("US", true)]
    [InlineData("GB", true)]
    [InlineData("DE", false)]
    [InlineData("NO", false)]
    [InlineData(null, false)]
    public void StartsOffWhereTheUserMustChooseFirst(string? country, bool isOn) => Assert.Equal(isOn, Statistics.StartsOn(country));

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1, "1-10")]
    [InlineData(11, "11-100")]
    [InlineData(101, "101+")]
    public void GivesOnlyARange(int number, string range) => Assert.Equal(range, Statistics.Range(number, 0, 10, 100));

    private Statistics Make() => new(_settings, _root, new StatisticsAddress("TEST", "org.example"), new HttpClient(_web));

    private sealed class Web : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        public List<string> Addresses { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            lock (Bodies)
            {
                Bodies.Add(body);
                Addresses.Add(request.RequestUri!.AbsoluteUri);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
