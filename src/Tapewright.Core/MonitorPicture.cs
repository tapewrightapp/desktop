namespace Tapewright.Core;

/// <summary>The small greyscale pictures used to watch the signal.</summary>
public static class MonitorPicture
{
    public const int Width = 160;
    public const int Height = 120;
    public const int PerSecond = 2;
    public const int Bytes = Width * Height;

    // A GV-USB2 showing a VCR's blue screen varies by about 18 levels before scaling.
    private const int FlatRange = 20;
    private const int Margin = 12;

    /// <summary>True for a blue screen or black gap: no detail anywhere away from the edges.</summary>
    public static bool IsFlat(ReadOnlySpan<byte> picture)
    {
        if (picture.Length != Bytes)
        {
            throw new ArgumentException($"Expected {Bytes} bytes.", nameof(picture));
        }

        byte min = byte.MaxValue, max = byte.MinValue;
        for (int y = Margin; y < Height - Margin; y++)
        {
            foreach (byte value in picture.Slice((y * Width) + Margin, Width - (2 * Margin)))
            {
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
        }

        return max - min <= FlatRange;
    }
}
