namespace Tapewright.Core.Conversion;

/// <summary>Tiny pictures of every frame, for finding blank stretches and checking timing.</summary>
public sealed class Fingerprints
{
    public const int Width = 36;
    public const int Height = 24;
    public const int Size = Width * Height;

    /// <summary>The ffmpeg filter that makes them, after any cropping.</summary>
    public const string Filter = "scale=36:24:flags=area,format=gray";

    private readonly byte[] _pictures;

    /// <param name="pictures">The tiny pictures, one after another.</param>
    /// <param name="times">When each is shown, in seconds.</param>
    public Fingerprints(byte[] pictures, double[] times)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(times);

        _pictures = pictures;
        Times = times[..Math.Min(times.Length, pictures.Length / Size)];
    }

    public double[] Times { get; }

    public int Count => Times.Length;

    public ReadOnlySpan<byte> this[int frame] => _pictures.AsSpan(frame * Size, Size);

    /// <summary>Returns the same pictures with rows at the top and bottom made black, for copies that lack them.</summary>
    public Fingerprints WithoutRows(int rows)
    {
        byte[] pictures = [.. _pictures];
        for (int at = 0; at + Size <= pictures.Length; at += Size)
        {
            pictures.AsSpan(at, rows * Width).Clear();
            pictures.AsSpan(at + Size - (rows * Width), rows * Width).Clear();
        }

        return new Fingerprints(pictures, Times);
    }

    /// <summary>Returns the first frame shown at or after a time.</summary>
    public int IndexAt(double time)
    {
        int at = Array.BinarySearch(Times, time);
        return at < 0 ? ~at : at;
    }

    /// <summary>Returns how different two pictures are when both are made equally bright, from 0 to 255.</summary>
    public static double DifferenceInShape(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        int brighter = 0, sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            brighter += a[i] - b[i];
        }

        brighter = (int)Math.Round((double)brighter / a.Length);
        for (int i = 0; i < a.Length; i++)
        {
            sum += Math.Abs(a[i] - b[i] - brighter);
        }

        return (double)sum / a.Length;
    }

    /// <summary>Returns how different two pictures are, from 0 to 255.</summary>
    public static double Difference(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        int sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            sum += Math.Abs(a[i] - b[i]);
        }

        return (double)sum / a.Length;
    }

    /// <summary>Returns how much of a picture stands out from its background, from 0 to 1.</summary>
    public double Detail(int frame)
    {
        Span<int> shades = stackalloc int[256];
        ReadOnlySpan<byte> picture = this[frame];
        foreach (byte pixel in picture)
        {
            shades[pixel]++;
        }

        int background = 0;
        for (int seen = shades[0]; seen * 2 < Size; seen += shades[background])
        {
            background++;
        }

        int different = 0;
        foreach (byte pixel in picture)
        {
            different += Math.Abs(pixel - background) > 10 ? 1 : 0;
        }

        return (double)different / Size;
    }
}
