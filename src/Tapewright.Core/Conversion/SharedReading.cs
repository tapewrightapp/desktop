using System.Threading.Channels;

namespace Tapewright.Core.Conversion;

/// <summary>Reads a recording once, for the master and for pieces of the viewing copy at the same time.</summary>
/// <param name="recording">The finished recording.</param>
/// <param name="pieces">How many pieces may be in memory at once.</param>
internal sealed class SharedReading(string recording, int pieces)
{
    private readonly Channel<byte[]> _all = Channel.CreateBounded<byte[]>(16);
    private readonly SemaphoreSlim _room = new(pieces);

    /// <summary>Returns how many pieces of this size fit in half of the memory that is free.</summary>
    public static int PiecesThatFit(double pieceBytes, int most)
    {
        GC.Collect(); // Also brings the numbers below up to date.
        GCMemoryInfo memory = GC.GetGCMemoryInfo();
        return (int)Math.Clamp((memory.TotalAvailableMemoryBytes - memory.MemoryLoadBytes) / 2 / pieceBytes, 2, most);
    }

    /// <summary>Writes the whole recording to ffmpeg as it is read.</summary>
    public async Task FeedAllAsync(Stream to, Action<bool> waiting, CancellationToken cancel)
    {
        while (true)
        {
            waiting(true);
            if (!await _all.Reader.WaitToReadAsync(cancel))
            {
                return;
            }

            waiting(false);
            while (_all.Reader.TryRead(out byte[]? part))
            {
                await to.WriteAsync(part, cancel);
            }
        }
    }

    /// <summary>Throws away what <see cref="FeedAllAsync"/> did not use, so that the pieces can go on without it.</summary>
    public async Task DiscardAsync(CancellationToken cancel)
    {
        await foreach (byte[] part in _all.Reader.ReadAllAsync(cancel).ConfigureAwait(false))
        {
            _ = part;
        }
    }

    /// <summary>Reads everything, and hands over each piece as soon as all of it has been read.</summary>
    /// <param name="ranges">From and to, in seconds, in order. They may overlap.</param>
    /// <param name="encode">Makes one piece. Several run at once.</param>
    /// <param name="cancel">Stops reading.</param>
    public async Task RunAsync(
        IReadOnlyList<(double From, double To)> ranges, Func<int, IReadOnlyList<byte[]>, Task> encode, CancellationToken cancel)
    {
        var encoding = new List<Task>();
        var recent = new List<RecordingPart>();
        byte[] description = [];
        int next = 0;
        try
        {
            await foreach (RecordingPart part in RecordingReader.ReadAsync(recording, cancel).ConfigureAwait(false))
            {
                await _all.Writer.WriteAsync(part.Data, cancel);
                if (double.IsNaN(part.Time))
                {
                    description = part.Data;
                    continue;
                }

                recent.Add(part);
                while (next < ranges.Count && part.Time > ranges[next].To)
                {
                    await HandOverAsync();
                }
            }

            _all.Writer.Complete();
            while (next < ranges.Count)
            {
                await HandOverAsync();
            }
        }
        catch (Exception problem)
        {
            _all.Writer.TryComplete(problem);
            throw;
        }
        finally
        {
            foreach (Task task in encoding)
            {
                await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        await Task.WhenAll(encoding);

        async Task HandOverAsync()
        {
            (double from, double to) = ranges[next];
            byte[][] data = [description, .. recent.Skip(FirstFor(from)).TakeWhile(p => p.Time <= to).Select(p => p.Data)];
            await _room.WaitAsync(cancel);
            encoding.Add(EncodeAsync(next, data));
            next++;
            if (next < ranges.Count)
            {
                recent.RemoveRange(0, FirstFor(ranges[next].From));
            }
        }

        // Sound and picture are stored a little apart, so this starts one part early.
        int FirstFor(double from) => Math.Max(0, recent.FindLastIndex(p => p.Time <= from) - 1);

        async Task EncodeAsync(int n, byte[][] data)
        {
            try
            {
                await encode(n, data);
            }
            finally
            {
                _room.Release();
            }
        }
    }
}
