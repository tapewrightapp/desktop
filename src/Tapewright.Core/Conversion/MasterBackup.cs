using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Tapewright.Core.Conversion;

/// <summary>Copies a master and its report to another disk or the network, then reads the copy back to prove it.</summary>
/// <param name="say">Told what happens.</param>
public sealed class MasterBackup(Action<string>? say = null)
{
    /// <summary>What a backup's title ends with in its status.</summary>
    public const string Mark = " {backup}";

    private const int Block = 4 << 20;

    // Windows must fetch the copy from the disk itself, not from what it still remembers of writing it.
    private const FileOptions NotFromMemory = (FileOptions)0x20000000;

    /// <summary>Copies a master. Nothing that is already there is ever changed.</summary>
    /// <param name="master">The master.</param>
    /// <param name="folder">Where backups go.</param>
    /// <param name="statusFile">A file to keep telling how far the work is.</param>
    /// <param name="tapeId">The tape's number in the library, for the app.</param>
    /// <param name="cancel">Stops it. Nothing unfinished is kept.</param>
    /// <exception cref="InvalidDataException">The copy differs from the master.</exception>
    public async Task RunAsync(string master, string folder, string? statusFile = null, long? tapeId = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(folder);

        await using var progress = new ConversionProgress(Path.GetFileNameWithoutExtension(master) + Mark, tapeId, statusFile, say);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        progress.StopRequested += stop.Cancel;
        string copy = Path.Combine(folder, Path.GetFileName(master)), unfinished = copy + ".part";
        bool started = false;
        try
        {
            if (Path.GetFullPath(copy).Equals(Path.GetFullPath(master), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The backup folder is where the masters already are. Choose another disk.");
            }

            ConversionStep copying = progress.Add("Copy the master"), checking = progress.Add("Read the copy back");
            progress.Length = TimeSpan.FromSeconds((TapeReport.Read(TapeReport.PathFor(master))?.Frames ?? 1) / FrameGrid.FramesPerSecond);
            string hash = string.Empty;
            bool exists = File.Exists(copy);
            await copying.RunAsync(async () =>
            {
                Directory.CreateDirectory(folder);
                started = !exists;
                hash = await ReadAsync(master, exists ? null : unfinished, FileOptions.SequentialScan, progress, copying, stop.Token);
                return exists ? "a copy was already there" : $"{new FileInfo(master).Length / 1e9:0.0} GB";
            });
            await checking.RunAsync(async () =>
                await ReadAsync(exists ? copy : unfinished, null, NotFromMemory, progress, checking, stop.Token) == hash
                    ? "identical to the master"
                    : throw new InvalidDataException(exists
                        ? "A different file with this name is already in the backup folder. Nothing was changed."
                        : "The copy was not the same as the master, so it was not kept. Check the disk or the network."));
            if (!exists)
            {
                File.Move(unfinished, copy);
            }

            string report = TapeReport.PathFor(master);
            if (File.Exists(report))
            {
                File.Copy(report, TapeReport.PathFor(copy), overwrite: true);
            }

            progress.AddFile(copy);
            progress.Finish(null);
        }
        catch (Exception problem)
        {
            if (started)
            {
                try
                {
                    File.Delete(unfinished);
                }
                catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
                {
                    progress.Log($"{unfinished} could not be deleted. {gone.Message}");
                }
            }

            progress.Finish(problem is OperationCanceledException ? "Stopped. Nothing unfinished was kept." : problem.Message);
            throw;
        }
    }

    // Returns the file's fingerprint, and writes what it reads to another file if there is one.
    private static async Task<string> ReadAsync(
        string path, string? to, FileOptions options, ConversionProgress progress, ConversionStep step, CancellationToken cancel)
    {
        using Microsoft.Win32.SafeHandles.SafeFileHandle from = File.OpenHandle(path, options: options);
        await using FileStream? into = to is null ? null : new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // Reading past Windows' memory needs buffers that start at a whole page.
        byte[] memory = GC.AllocateUninitializedArray<byte>(Block + 4096, pinned: true);
        int shift = (int)((4096 - (Marshal.UnsafeAddrOfPinnedArrayElement(memory, 0) % 4096)) % 4096);
        Memory<byte> buffer = memory.AsMemory(shift, Block);
        long length = RandomAccess.GetLength(from), done = 0;
        while (done < length)
        {
            while (CaptureCard.IsInUse)
            {
                await Task.Delay(1000, cancel); // A tape being recorded needs the disk more.
            }

            cancel.ThrowIfCancellationRequested();
            int read = await Task.Run(() => RandomAccess.Read(from, buffer.Span, done), cancel);
            if (read == 0)
            {
                throw new EndOfStreamException($"{path} ended too early.");
            }

            hash.AppendData(buffer.Span[..read]);
            if (into is not null)
            {
                await into.WriteAsync(buffer[..read], cancel);
            }

            done += read;
            step.Report(progress.Length * ((double)done / length));
        }

        into?.Flush(flushToDisk: true);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
