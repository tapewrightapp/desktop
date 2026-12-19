using System.Net;
using System.Net.Sockets;

namespace Tapewright.Recorder;

/// <summary>Receives fixed-size blocks from ffmpeg on this computer and passes copies to a feed.</summary>
/// <remarks>
/// ffmpeg would hold up the recording if nobody read what it sends, so this has a thread that does
/// nothing else.
/// </remarks>
internal sealed class LiveTap : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    public LiveTap(int blockBytes, Feed feed)
    {
        _listener.Start();
        new Thread(() => Listen(blockBytes, feed))
        {
            IsBackground = true,
            Name = "Live tap",
            Priority = ThreadPriority.Highest,
        }.Start();
    }

    /// <summary>Gets the address ffmpeg should send to.</summary>
    public string Address => $"tcp://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

    public void Dispose() => _listener.Dispose();

    private void Listen(int blockBytes, Feed feed)
    {
        byte[] block = new byte[blockBytes];
        try
        {
            using Socket source = _listener.AcceptSocket();
            source.ReceiveBufferSize = blockBytes * 4;
            using var stream = new NetworkStream(source);
            while (stream.ReadAtLeast(block, blockBytes, throwOnEndOfStream: false) == blockBytes)
            {
                feed.Publish(block);
            }
        }
        catch (Exception problem) when (problem is IOException or SocketException or ObjectDisposedException)
        {
            // ffmpeg finished, or the recorder is closing.
        }
    }
}
