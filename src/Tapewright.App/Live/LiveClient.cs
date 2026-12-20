using System.IO.Pipes;
using System.Text.Json;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>Follows a recorder, whether this app started it or it was already running.</summary>
/// <remarks>Events are raised on background threads.</remarks>
internal sealed class LiveClient(string name) : IAsyncDisposable
{
    private readonly CancellationTokenSource _closing = new();
    private Task _running = Task.CompletedTask;

    public event Action<RecorderStatus>? StatusReceived;

    /// <summary>Raised with a buffer that is reused, so it must be read before returning.</summary>
    public event Action<byte[]>? PictureReceived;

    /// <summary>Raised with a buffer that is reused, so it must be read before returning.</summary>
    public event Action<byte[]>? SoundReceived;

    /// <summary>Returns whether a recorder with this name is running.</summary>
    public static bool IsRunning(string name) => File.Exists(@"\\.\pipe\" + LiveFeed.Control(name));

    /// <summary>Follows only the measurements, without taking the picture and sound from the window.</summary>
    public void StartStatus() => _running = Task.Run(() => FollowAsync(LiveFeed.Status(name), ReadStatusAsync));

    public void Start() => _running = Task.WhenAll(
        Task.Run(() => FollowAsync(LiveFeed.Status(name), ReadStatusAsync)),
        Task.Run(() => FollowAsync(LiveFeed.Picture(name), p => ReadBlocksAsync(p, LiveFeed.PictureBytes, b => PictureReceived?.Invoke(b)))),
        Task.Run(() => FollowAsync(LiveFeed.Sound(name), p => ReadBlocksAsync(p, LiveFeed.SoundBytes, b => SoundReceived?.Invoke(b)))));

    /// <summary>Asks the recorder to finish the file properly and stop.</summary>
    public async Task RequestStopAsync()
    {
        await using var pipe = new NamedPipeClientStream(
            ".", LiveFeed.Control(name), PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(2000, _closing.Token);
        await using var writer = new StreamWriter(pipe);
        await writer.WriteLineAsync(LiveFeed.StopCommand);
    }

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        await _running;
        _closing.Dispose();
    }

    private async Task FollowAsync(string pipeName, Func<Stream, Task> read)
    {
        while (!_closing.IsCancellationRequested)
        {
            try
            {
                // Checking for the pipe first avoids the busy waiting that connecting would do.
                if (File.Exists(@"\\.\pipe\" + pipeName))
                {
                    await using var pipe = new NamedPipeClientStream(
                        ".", pipeName, PipeDirection.In, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.ConnectAsync(500, _closing.Token);
                    await read(pipe);
                }

                await Task.Delay(250, _closing.Token);
            }
            catch (Exception problem) when (problem is IOException or TimeoutException or JsonException)
            {
                // The recorder closed, or is still starting. Try again.
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ReadStatusAsync(Stream pipe)
    {
        using var reader = new StreamReader(pipe);
        while (await reader.ReadLineAsync(_closing.Token) is { } line)
        {
            if (JsonSerializer.Deserialize(line, RecorderStatusJson.Default.RecorderStatus) is { } status)
            {
                StatusReceived?.Invoke(status);
            }
        }
    }

    private async Task ReadBlocksAsync(Stream pipe, int size, Action<byte[]> received)
    {
        byte[] block = new byte[size];
        while (await pipe.ReadAtLeastAsync(block, size, throwOnEndOfStream: false, _closing.Token) == size)
        {
            received(block);
        }
    }
}
