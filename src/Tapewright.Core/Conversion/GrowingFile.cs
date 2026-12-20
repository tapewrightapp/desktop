namespace Tapewright.Core.Conversion;

/// <summary>Reads a file that may still be being written, and ends only when its writer has closed it.</summary>
public static class GrowingFile
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    /// <summary>Copies the file to <paramref name="target"/>, waiting for more whenever it runs out.</summary>
    /// <param name="path">The file.</param>
    /// <param name="target">Where to copy it.</param>
    /// <param name="waiting">Told when it starts or stops waiting for the file to grow.</param>
    /// <param name="cancel">Stops copying.</param>
    public static async Task CopyToAsync(string path, Stream target, Action<bool>? waiting = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        waiting?.Invoke(true);
        while (!File.Exists(path))
        {
            await Task.Delay(Pause, cancel);
        }

        byte[] buffer = new byte[1 << 20];
        await using var file = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        for (bool last = false; ;)
        {
            int read = await file.ReadAsync(buffer, cancel);
            if (read > 0)
            {
                waiting?.Invoke(false);
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                last = false;
            }
            else if (last)
            {
                return;
            }
            else if (IsBeingWritten(path))
            {
                waiting?.Invoke(true);
                await Task.Delay(Pause, cancel);
            }
            else
            {
                last = true; // Reads once more, for anything written just before it closed.
            }
        }
    }

    /// <summary>Says whether another program still has the file open for writing.</summary>
    public static bool IsBeingWritten(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }
}
