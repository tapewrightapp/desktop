using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Tapewright.Core.Conversion;

/// <summary>A few frames of a recording, with their sound, exactly as they are in the file.</summary>
/// <param name="Time">When it starts, in seconds. The part before all others describes the file and has no time.</param>
/// <param name="Data">The bytes.</param>
public sealed record RecordingPart(double Time, byte[] Data);

/// <summary>
/// Reads a finished recording once, from start to end, so that many encoders can share what was read. A hard
/// disk is several times slower when each of them reads a different place.
/// </summary>
/// <remarks>
/// Matroska files are a description followed by "clusters" that each make sense on their own, so the
/// description and any run of clusters are a playable file with the original times.
/// </remarks>
public static class RecordingReader
{
    private const uint Ebml = 0x1A45DFA3, Segment = 0x18538067, Cluster = 0x1F43B675, Timestamp = 0xE7;
    private const long Unknown = -1;

    /// <summary>Reads the description, and then every cluster.</summary>
    /// <exception cref="InvalidDataException">This is not a file Tapewright recorded.</exception>
    public static async IAsyncEnumerable<RecordingPart> ReadAsync(string path, [EnumeratorCancellation] CancellationToken cancel = default)
    {
        await using var file = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var description = new MemoryStream();
        bool described = false;
        while (file.Position < file.Length)
        {
            (uint id, long size, byte[] head) = ReadHead(file);
            if (id == Segment)
            {
                // Says that the length is not known, because most readers get only a part.
                description.Write([0x18, 0x53, 0x80, 0x67, 0x01, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);
                continue;
            }

            if (!described && description.Length == 0 && id != Ebml)
            {
                throw new InvalidDataException("This is not a Matroska file.");
            }

            if (size is Unknown or > 1 << 30)
            {
                throw new InvalidDataException("This recording is laid out in an unusual way.");
            }

            // The last one is incomplete if the recording was cut short.
            byte[] data = new byte[head.Length + (int)Math.Min(size, file.Length - file.Position)];
            head.CopyTo(data, 0);
            await file.ReadExactlyAsync(data.AsMemory(head.Length), cancel);
            if (id != Cluster)
            {
                description.Write(data);
                continue;
            }

            if (!described)
            {
                described = true;
                yield return new RecordingPart(double.NaN, description.ToArray());
            }

            yield return new RecordingPart(TimeOf(data.AsSpan(head.Length)), data);
            if (file.Position < file.Length && !NextIsCluster(file))
            {
                yield break; // Only the index follows.
            }
        }
    }

    private static bool NextIsCluster(FileStream file)
    {
        Span<byte> id = stackalloc byte[4];
        int read = file.ReadAtLeast(id, 4, throwOnEndOfStream: false);
        file.Position -= read;
        return read == 4 && BinaryPrimitives.ReadUInt32BigEndian(id) == Cluster;
    }

    // Tapewright's recordings count in thousandths of a second.
    private static double TimeOf(ReadOnlySpan<byte> cluster)
    {
        for (int at = 0; at + 2 < cluster.Length && at < 64;)
        {
            int idLength = LengthOf(cluster[at]), sizeLength = LengthOf(cluster[at + idLength]);
            long size = Number(cluster.Slice(at + idLength, sizeLength), isSize: true);
            ReadOnlySpan<byte> value = cluster.Slice(at + idLength + sizeLength, (int)size);
            if (idLength == 1 && cluster[at] == Timestamp)
            {
                return Number(value, isSize: false) / 1000.0;
            }

            at += idLength + sizeLength + (int)size;
        }

        throw new InvalidDataException("Part of this recording has no time.");
    }

    private static (uint Id, long Size, byte[] Head) ReadHead(FileStream file)
    {
        Span<byte> head = stackalloc byte[12];
        file.ReadExactly(head[..1]);
        int idLength = LengthOf(head[0]);
        file.ReadExactly(head[1..(idLength + 1)]);
        int sizeLength = LengthOf(head[idLength]);
        file.ReadExactly(head.Slice(idLength + 1, sizeLength - 1));
        return ((uint)Number(head[..idLength], isSize: false), Number(head.Slice(idLength, sizeLength), isSize: true), head[..(idLength + sizeLength)].ToArray());
    }

    // The zeros at the start of the first byte say how long a number is.
    private static int LengthOf(byte first) => first == 0
        ? throw new InvalidDataException("This recording is damaged.")
        : System.Numerics.BitOperations.LeadingZeroCount((uint)first) - 23;

    private static long Number(ReadOnlySpan<byte> bytes, bool isSize)
    {
        long value = isSize ? bytes[0] & (0xFF >> bytes.Length) : bytes[0];
        for (int i = 1; i < bytes.Length; i++)
        {
            value = (value << 8) | bytes[i];
        }

        return isSize && value == (1L << (7 * bytes.Length)) - 1 ? Unknown : value;
    }
}
