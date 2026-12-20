using System.IO.Pipes;
using System.Text.Json;
using Tapewright.Core;

namespace Tapewright.Recorder;

/// <summary>Everything an app needs to show a recording in progress.</summary>
internal sealed class LiveView : IAsyncDisposable
{
    // The window, the command line and a question about the state can all listen at once.
    private const int Listeners = 4;

    private readonly Feed[] _status;
    private readonly Feed _picture, _sound;
    private readonly LiveTap _pictureTap, _soundTap;
    private readonly CancellationTokenSource _closing = new();

    public LiveView(string name, Action stopRequested)
    {
        _status = [.. Enumerable.Range(0, Listeners).Select(_ => new Feed(LiveFeed.Status(name), 2, Listeners))];
        _picture = new Feed(LiveFeed.Picture(name), 2);
        _sound = new Feed(LiveFeed.Sound(name), 25); // Half a second.
        _pictureTap = new LiveTap(LiveFeed.PictureBytes, _picture);
        _soundTap = new LiveTap(LiveFeed.SoundBytes, _sound);
        _ = Task.Run(() => ListenAsync(LiveFeed.Control(name), stopRequested, _closing.Token));
    }

    public string PictureAddress => _pictureTap.Address;

    public string SoundAddress => _soundTap.Address;

    public void Publish(RecorderStatus status)
    {
        byte[] line = [.. JsonSerializer.SerializeToUtf8Bytes(status, RecorderStatusJson.Default.RecorderStatus), (byte)'\n'];
        foreach (Feed feed in _status)
        {
            feed.Publish(line);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        _pictureTap.Dispose();
        _soundTap.Dispose();
        await Task.WhenAll(_status.Append(_picture).Append(_sound).Select(f => f.DisposeAsync().AsTask()));
        _closing.Dispose();
    }

    private static async Task ListenAsync(string pipeName, Action stopRequested, CancellationToken closing)
    {
        while (!closing.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(closing);
                using var reader = new StreamReader(pipe);
                while (await reader.ReadLineAsync(closing) is { } line)
                {
                    if (line == LiveFeed.StopCommand)
                    {
                        stopRequested();
                    }
                }
            }
            catch (IOException)
            {
                // An app that closes or crashes must not stop the recording.
                await Task.Delay(200, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
