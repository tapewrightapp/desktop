using System.Diagnostics;
using System.Globalization;
using Avalonia.Media.Imaging;
using Tapewright.App.Live;

namespace Tapewright.App.Conversions;

/// <summary>Reads single pictures from a recording, master or copy.</summary>
/// <param name="path">The file.</param>
/// <param name="offset">Where on the tape the file starts.</param>
internal sealed class TapePictures(string path, TimeSpan offset) : IDisposable
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _seats = new(3);
    private readonly CancellationTokenSource _closed = new();

    /// <summary>Returns the picture at a time on the tape, or null if it cannot be read.</summary>
    public async Task<Bitmap?> ReadAsync(TimeSpan at)
    {
        try
        {
            await _seats.WaitAsync(_closed.Token);
        }
        catch (Exception problem) when (problem is OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }

        try
        {
            return await Task.Run(() => ReadNowAsync(at < offset ? TimeSpan.Zero : at - offset));
        }
        finally
        {
            _seats.Release();
        }
    }

    /// <summary>Stops reading.</summary>
    public void Dispose() => _closed.Cancel();

    private async Task<Bitmap?> ReadNowAsync(TimeSpan at)
    {
        if (RecorderLauncher.Ffmpeg.Find() is not { } ffmpeg)
        {
            return null;
        }

        byte[]? picture = await GrabAsync(
            ffmpeg,
            [
                "-seek_timestamp", "1", "-ss", at.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture), "-i", path,
                "-map", "0:v:0", "-frames:v", "1", "-vf", "bwdif=mode=send_frame:deint=interlaced,scale=320:240,setsar=1", "-c:v", "png", "-f", "image2pipe", "pipe:1",
            ],
            _closed.Token);
        try
        {
            return picture is { Length: > 0 } ? new Bitmap(new MemoryStream(picture)) : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Returns everything FFmpeg writes, or null if it fails or takes too long.</summary>
    internal static async Task<byte[]?> GrabAsync(string ffmpeg, IEnumerable<string> arguments, CancellationToken cancel)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(ffmpeg, ["-v", "error", "-nostdin", .. arguments]) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true },
        };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Longest);
        try
        {
            process.Start();
            using var output = new MemoryStream();
            await process.StandardOutput.BaseStream.CopyToAsync(output, limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return output.ToArray();
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            return null;
        }
        catch (Exception problem) when (problem is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
