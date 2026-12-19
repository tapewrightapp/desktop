using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>One picture, with what the meters need to know about it.</summary>
internal sealed class LivePicture
{
    public const int ScopeWidth = 180, ScopeHeight = 100;
    public const int GlowWidth = 16, GlowHeight = 12;
    private const int W = LiveFeed.Width, H = LiveFeed.Height;

    private readonly float[] _glow = new float[GlowWidth * GlowHeight * 3];
    private readonly int[] _hits = new int[ScopeWidth * ScopeHeight];
    private readonly int[] _sums = new int[GlowWidth * GlowHeight * 4];
    private readonly int[] _levels = new int[256];

    /// <summary>Gets the picture, as blue, green, red and an unused byte for each pixel.</summary>
    public byte[] Pixels { get; } = new byte[LiveFeed.PictureBytes];

    /// <summary>Gets a plot of brightness from left to right.</summary>
    public byte[] Scope { get; } = new byte[ScopeWidth * ScopeHeight * 4];

    /// <summary>Gets a tiny, slowly changing copy that lights the area around the picture.</summary>
    public byte[] Glow { get; } = new byte[GlowWidth * GlowHeight * 4];

    /// <summary>Gets the darkest brightness, from 0 to 255, ignoring the odd stray pixel.</summary>
    public int Darkest { get; private set; }

    /// <summary>Gets the highest brightness, from 0 to 255, ignoring the odd stray pixel.</summary>
    public int Brightest { get; private set; }

    public void Load(byte[] pixels)
    {
        pixels.CopyTo(Pixels, 0);
        Count();
        DrawScope();
        MixGlow();
    }

    private void Count()
    {
        Array.Clear(_hits);
        Array.Clear(_sums);
        Array.Clear(_levels);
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
                int g = ((y * GlowHeight / H * GlowWidth) + (x * GlowWidth / W)) * 4;
                _sums[g] += p[i];
                _sums[g + 1] += p[i + 1];
                _sums[g + 2] += p[i + 2];
                _sums[g + 3]++;
            }
        }

        int few = _levels.Sum() / 500, low = 0, high = 255;
        for (int seen = 0; low < 255 && (seen += _levels[low]) <= few; low++)
        {
        }

        for (int seen = 0; high > 0 && (seen += _levels[high]) <= few; high--)
        {
        }

        (Darkest, Brightest) = (low, high);
    }

    private void DrawScope()
    {
        for (int i = 0; i < _hits.Length; i++)
        {
            double a = Math.Pow(Math.Min(1, _hits[i] / 22.0), 0.6);
            Scope[i * 4] = (byte)(214 * a);
            Scope[(i * 4) + 1] = (byte)(232 * a);
            Scope[(i * 4) + 2] = (byte)(236 * a);
            Scope[(i * 4) + 3] = (byte)(255 * a);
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
