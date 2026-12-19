using System.Text.Json;

namespace Tapewright.Core.Tests;

public class RecorderStatusTests
{
    [Fact]
    public void Survives_the_trip_to_the_app_with_problems_in_order()
    {
        var timing = new TimingMonitor();
        string[] lines =
        [
            "#tb 0: 1/90000", "#tb 1: 1/48000",
            "1, 0, 0, 2400, 9600, 0x0", "1, 4800, 4800, 2400, 9600, 0x0",
            .. Enumerable.Range(0, 900).Where(i => i is < 600 or > 601).Select(i => $"0, {i * 3003}, {i * 3003}, 3003, 512, 0x{i:x}"),
        ];
        Array.ForEach(lines, timing.Add);
        timing.Finish();

        string json = JsonSerializer.Serialize(
            RecorderStatus.From(timing, true, 1, 2, "end of tape"), RecorderStatusJson.Default.RecorderStatus);
        RecorderStatus? received = JsonSerializer.Deserialize(json, RecorderStatusJson.Default.RecorderStatus);

        Assert.NotNull(received);
        Assert.Equal("end of tape", received.Finished);
        Assert.Equal(2, received.MissingFrames);
        Assert.Equal(1, received.SoundGaps);
        Assert.Equal(2, received.Problems.Count);
        Assert.Equal(received.Problems.OrderBy(p => p.At), received.Problems);
    }
}
