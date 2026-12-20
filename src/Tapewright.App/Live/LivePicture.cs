using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>One picture, with what the meters need to know about it.</summary>
internal sealed class LivePicture
{
    public const int ScopeWidth = 180, ScopeHeight = 100;
    public const int VectorSize = 128;
    public const int GlowWidth = 16, GlowHeight = 12;
    private const int W = LiveFeed.Width, H = LiveFeed.Height;

    private readonly float[] _glow = new float[GlowWidth * GlowHeight * 3];
    private readonly int[] _hits = new int[ScopeWidth * ScopeHeight];
    private readonly int[] _sums = new int[GlowWidth * GlowHeight * 4];
    private readonly int[] _levels = new int[256];
    private readonly int[] _parade = new int[ScopeWidth * ScopeHeight];
    private readonly int[] _vector = new int[VectorSize * VectorSize];

    /// <summary>Gets the picture, as blue, green, red and an unused byte for each pixel.</summary>
    public byte[] Pixels { get; } = new byte[LiveFeed.PictureBytes];

    /// <summary>Gets a plot of brightness from left to right.</summary>
    public byte[] Scope { get; } = new byte[ScopeWidth * ScopeHeight * 4];

    /// <summary>Gets a plot of red, green and blue, each from left to right, side by side.</summary>
    public byte[] Parade { get; } = new byte[ScopeWidth * ScopeHeight * 4];

    /// <summary>Gets a plot of every colour: blue difference across, red difference upwards.</summary>
    public byte[] Vector { get; } = new byte[VectorSize * VectorSize * 4];

    /// <summary>Gets a tiny, slowly changing copy that lights the area around the picture.</summary>
    public byte[] Glow { get; } = new byte[GlowWidth * GlowHeight * 4];

    /// <summary>Gets the darkest brightness, from 0 to 255, ignoring the odd stray pixel.</summary>
    public int Darkest { get; private set; }

    /// <summary>Gets the highest brightness, from 0 to 255, ignoring the odd stray pixel.</summary>
    public int Brightest { get; private set; }

    /// <summary>Gets the average brightness, from 0 to 255.</summary>
    public double Average { get; private set; }

    /// <summary>Gets how much of the picture is as dark as the preview can show, from 0 to 1.</summary>
    public double Crushed { get; private set; }

    /// <summary>Gets how much of the picture is as bright as the preview can show, from 0 to 1.</summary>
    public double Clipped { get; private set; }

    public void Load(byte[] pixels)
    {
        pixels.CopyTo(Pixels, 0);
        Count();
        Draw(_hits, Scope, 22, _ => (214, 232, 236));
        Draw(_parade, Parade, 12, x => (x / (ScopeWidth / 3)) switch { 0 => (117, 128, 255), 1 => (162, 225, 140), _ => (255, 168, 127) });
        Draw(_vector, Vector, 60, _ => (162, 225, 140));
        MixGlow();
    }

    private void Count()
    {
        Array.Clear(_hits);
        Array.Clear(_sums);
        Array.Clear(_levels);
        Array.Clear(_parade);
        Array.Clear(_vector);
        byte[] p = Pixels;

        // The last lines hold the VCR's head-switching noise, not picture.
        for (int y = 0; y < H - 8; y += 3)
        {
            for (int x = 0; x < W; x += 2)
            {
                int i = ((y * W) + x) * 4;
                int luma = ((p[i] * 29) + (p[i + 1] * 150) + (p[i + 2] * 77)) >> 8;
                _levels[luma]++;
                _hits[((ScopeHeight - 1 - (luma * (ScopeHeight - 1) / 255)) * ScopeWidth) + (x * ScopeWidth / W)]++;
                int third = x * (ScopeWidth / 3) / W;
                for (int c = 0; c < 3; c++)
                {
                    _parade[((ScopeHeight - 1 - (p[i + 2 - c] * (ScopeHeight - 1) / 255)) * ScopeWidth) + (c * (ScopeWidth / 3)) + third]++;
                }

                // The colour differences of BT.601, from 0 to 255 with grey at 128.
                int blue = 128 + ((((p[i] - luma) * 144) + 128) >> 8), red = 128 + ((((p[i + 2] - luma) * 183) + 128) >> 8);
                _vector[((VectorSize - 1 - (Math.Clamp(red, 0, 255) * VectorSize / 256)) * VectorSize) + (Math.Clamp(blue, 0, 255) * VectorSize / 256)]++;
                int g = ((y * GlowHeight / H * GlowWidth) + (x * GlowWidth / W)) * 4;
                _sums[g] += p[i];
                _sums[g + 1] += p[i + 1];
                _sums[g + 2] += p[i + 2];
                _sums[g + 3]++;
            }
        }

        int all = _levels.Sum(), few = all / 500, low = 0, high = 255;
        double sum = 0;
        for (int i = 0; i < 256; i++)
        {
            sum += (double)_levels[i] * i;
        }

        (Average, Crushed, Clipped) = (sum / all, (_levels[0] + _levels[1]) / (double)all, (_levels[254] + _levels[255]) / (double)all);
        for (int seen = 0; low < 255 && (seen += _levels[low]) <= few; low++)
        {
        }

        for (int seen = 0; high > 0 && (seen += _levels[high]) <= few; high--)
        {
        }

        (Darkest, Brightest) = (low, high);
    }

    private static void Draw(int[] hits, byte[] to, double many, Func<int, (int Blue, int Green, int Red)> ink)
    {
        for (int i = 0; i < hits.Length; i++)
        {
            (int blue, int green, int red) = ink(i % ScopeWidth);
            double a = Math.Pow(Math.Min(1, hits[i] / many), 0.6);
            to[i * 4] = (byte)(blue * a);
            to[(i * 4) + 1] = (byte)(green * a);
            to[(i * 4) + 2] = (byte)(red * a);
            to[(i * 4) + 3] = (byte)(255 * a);
        }
    }

    private void MixGlow()
    {
        for (int i = 0; i < GlowWidth * GlowHeight; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                float value = _sums[(i * 4) + c] / (float)Math.Max(1, _sums[(i * 4) + 3]);
                _glow[(i * 3) + c] += (value - _glow[(i * 3) + c]) * 0.12f;
                Glow[(i * 4) + c] = (byte)_glow[(i * 3) + c];
            }

            Glow[(i * 4) + 3] = 255;
        }
    }
}
