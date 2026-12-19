using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Tapewright.App.Controls;

/// <summary>A bitmap whose pixels are replaced for every frame.</summary>
internal sealed class PixelSurface(int width, int height, AlphaFormat alpha = AlphaFormat.Opaque)
{
    public WriteableBitmap Bitmap { get; } =
        new(new PixelSize(width, height), new Vector(96, 96), PixelFormats.Bgra8888, alpha);

    public unsafe void Write(byte[] pixels)
    {
        using ILockedFramebuffer buffer = Bitmap.Lock();
        for (int y = 0; y < height; y++)
        {
            pixels.AsSpan(y * width * 4, width * 4)
                .CopyTo(new Span<byte>((byte*)buffer.Address + (y * buffer.RowBytes), width * 4));
        }
    }
}
