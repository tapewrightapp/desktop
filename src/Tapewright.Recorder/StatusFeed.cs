using System.IO.Pipes;
using System.Text.Json;
using System.Threading.Channels;
using Tapewright.Core;

namespace Tapewright.Recorder;

/// <summary>Offers the latest status to an app, if one is listening.</summary>
/// <remarks>
/// <see cref="Publish"/> never waits. An app that is slow, frozen or closed only misses updates,
/// and can connect again later.
/// </remarks>
internal sealed class StatusFeed : IAsyncDisposable
{
    private readonly Channel<RecorderStatus> _latest = Channel.CreateBounded<RecorderStatus>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });

    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _sending;

    public StatusFeed(string pipeName) => _sending = Task.Run(() => SendAsync(pipeName, _stopping.Token));

    public void Publish(RecorderStatus status) => _latest.Writer.TryWrite(status);

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        await _sending;
        _stopping.Dispose();
    }

    private async Task SendAsync(string pipeName, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop);
                await foreach (RecorderStatus status in _latest.Reader.ReadAllAsync(stop))
                {
                    byte[] json = JsonSerializer.SerializeToUtf8Bytes(status, RecorderStatusJson.Default.RecorderStatus);
                    await pipe.WriteAsync((byte[])[.. json, (byte)'\n'], stop);
                }
            }
            catch (IOException)
            {
                // The app went away. Wait for it to come back, without spinning.
                await Task.Delay(200, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
