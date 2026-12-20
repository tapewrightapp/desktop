using Tapewright.Core.Conversion;

namespace Tapewright.Core.Tests.Conversion;

public sealed class RecordingReaderTests : IDisposable
{
    private static readonly byte[] Description = [0x1A, 0x45, 0xDF, 0xA3, 0x81, 7, 0x18, 0x53, 0x80, 0x67, 0x84, 1, 2, 3, 4];

    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task Splits_a_recording_into_its_description_and_clusters()
    {
        // The segment's own length is made unknown, and the index at the end is left out.
        File.WriteAllBytes(_path, [.. Description[..6], 0x18, 0x53, 0x80, 0x67, 0x90, 0xEC, 0x81, 0, .. Cluster(0), .. Cluster(1500), 0x1C, 0x53, 0xBB, 0x6B, 0x81, 5]);
        List<RecordingPart> parts = await ReadAsync();

        Assert.Equal([double.NaN, 0, 1.5], parts.Select(p => p.Time));
        Assert.Equal([.. Description[..6], 0x18, 0x53, 0x80, 0x67, 1, 255, 255, 255, 255, 255, 255, 255, 0xEC, 0x81, 0], parts[0].Data);
        Assert.Equal(Cluster(1500), parts[2].Data);
    }

    [Fact]
    public async Task A_recording_that_was_cut_short_is_read_to_its_end()
    {
        File.WriteAllBytes(_path, [.. Description[..6], 0x18, 0x53, 0x80, 0x67, 0x90, .. Cluster(0), .. Cluster(700)[..^2]]);
        Assert.Equal(Cluster(700)[..^2], (await ReadAsync())[^1].Data);
    }

    [Fact]
    public async Task Other_files_are_refused()
    {
        File.WriteAllBytes(_path, [0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4]);
        await Assert.ThrowsAsync<InvalidDataException>(ReadAsync);
    }

    [Fact]
    public async Task Each_piece_gets_the_parts_it_needs_and_the_master_gets_everything()
    {
        File.WriteAllBytes(_path, [.. Description[..6], 0x18, 0x53, 0x80, 0x67, 0x90, .. Enumerable.Range(0, 60).SelectMany(i => Cluster(i * 1000))]);
        var reading = new SharedReading(_path, 2);
        using var master = new MemoryStream();
        Task all = reading.FeedAllAsync(master, _ => { }, default);
        var pieces = new Dictionary<int, double[]>();
        await reading.RunAsync([(0, 10.5), (9.9, 30), (29.5, 90)], (n, data) =>
        {
            lock (pieces)
            {
                pieces[n] = [.. data.Skip(1).Select(d => (double)((d[7] << 8) | d[8]) / 1000)];
            }

            return Task.CompletedTask;
        }, default);
        await all.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal((0, 10), (pieces[0][0], pieces[0][^1]));
        Assert.Equal((8, 30), (pieces[1][0], pieces[1][^1]));
        Assert.Equal((28, 59), (pieces[2][0], pieces[2][^1]));
        Assert.All(pieces.Values, p => Assert.Equal(Enumerable.Range((int)p[0], p.Length).Select(t => (double)t), p));
        Assert.Equal(new FileInfo(_path).Length + 7, master.Length);
    }

    // A time of two bytes and nothing else.
    private static byte[] Cluster(int milliseconds) =>
        [0x1F, 0x43, 0xB6, 0x75, 0x88, 0xE7, 0x82, (byte)(milliseconds >> 8), (byte)milliseconds, 0xEC, 0x82, 1, 2];

    private async Task<List<RecordingPart>> ReadAsync()
    {
        var parts = new List<RecordingPart>();
        await foreach (RecordingPart part in RecordingReader.ReadAsync(_path))
        {
            parts.Add(part);
        }

        return parts;
    }
}
