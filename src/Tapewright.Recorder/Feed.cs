using System.Buffers;
using System.IO.Pipes;
using System.Threading.Channels;

namespace Tapewright.Recorder;

/// <summary>Offers copies of something to an app, if one is listening.</summary>
/// <remarks>
/// Publishing never waits. An app that is slow, frozen or closed only misses items, and can
/// connect again later.
/// </remarks>
internal sealed class Feed : IAsyncDisposable
{
    private readonly Channel<ArraySegment<byte>> _waiting;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _sending;
    private volatile bool _connected;

    public Feed(string pipeName, int capacity, int listeners = 1)
    {
        _waiting = Channel.CreateBounded<ArraySegment<byte>>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest }, Return);
        _sending = Task.Run(() => SendAsync(pipeName, listeners, _stopping.Token));
    }

    /// <summary>Queues a copy of <paramref name="data"/>, dropping the oldest item if the queue is full.</summary>
    public void Publish(ReadOnlySpan<byte> data)
    {
        if (!_connected)
        {
            return;
        }

        byte[] copy = ArrayPool<byte>.Shared.Rent(data.Length);
        data.CopyTo(copy);
        var item = new ArraySegment<byte>(copy, 0, data.Length);
        if (!_waiting.Writer.TryWrite(item))
        {
            Return(item);
        }
    }

    /// <summary>Gives a listening app a moment to read what is left, then closes.</summary>
    public async ValueTask DisposeAsync()
    {
        _waiting.Writer.TryComplete();
        _stopping.CancelAfter(_connected ? 1000 : 0);
        await _sending;
        _stopping.Dispose();
    }

    private static void Return(ArraySegment<byte> item) => ArrayPool<byte>.Shared.Return(item.Array!);

    private async Task SendAsync(string pipeName, int listeners, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.Out, listeners, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop);
                _connected = true;
                await foreach (ArraySegment<byte> item in _waiting.Reader.ReadAllAsync(stop))
                {
                    try
                    {
                        await pipe.WriteAsync(item, stop);
                    }
                    finally
                    {
                        Return(item);
                    }
                }

                return; // Nothing more will come.
            }
            catch (IOException)
            {
                // The app went away. Wait for it to come back, without spinning.
                _connected = false;
                await Task.Delay(200, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
