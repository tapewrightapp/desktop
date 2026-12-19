using System.Runtime.InteropServices;
using SkiaSharp;

namespace Tapewright.App.Demo;

/// <summary>Draws an invented home video, so the project never needs real footage.</summary>
internal sealed class DemoTape : IDisposable
{
    private const double SceneSeconds = 9;
    private const int W = DemoFrame.Width, H = DemoFrame.Height;

    private readonly SKBitmap _bitmap = new(W, H, SKColorType.Bgra8888, SKAlphaType.Opaque);
    private readonly SKCanvas _canvas;
    private readonly SKTypeface _stampFace = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold);
    private readonly float[] _glow = new float[DemoFrame.GlowWidth * DemoFrame.GlowHeight * 3];
    private uint _noise = 2463534242;

    public DemoTape() => _canvas = new SKCanvas(_bitmap);

    public void Dispose()
    {
        _canvas.Dispose();
        _bitmap.Dispose();
        _stampFace.Dispose();
    }

    public void Render(double time, DemoFrame frame)
    {
        _canvas.Save();
        _canvas.Scale(W / 640f, 1); // Tape pixels are not square.
        double t = time % SceneSeconds;
        switch ((int)(time / SceneSeconds) % 5)
        {
            case 0: Lake(t); break;
            case 1: Fireworks(t); break;
            case 2: Road(t); break;
            case 3: Birthday(t); break;
            default: Snow(t); break;
        }

        DateStamp();
        _canvas.Restore();
        _canvas.Flush();

        Marshal.Copy(_bitmap.GetPixels(), frame.Picture, 0, frame.Picture.Length);
        AddTapeNoise(frame.Picture);
        Measure(frame);
        double swell = 0.46 + (0.2 * Math.Sin(time * 1.7)) + (0.12 * Math.Sin(time * 5.3));
        frame.Left = Math.Clamp(swell + (0.16 * Random.Shared.NextDouble()), 0, 1);
        frame.Right = Math.Clamp((swell * 0.94) + (0.16 * Random.Shared.NextDouble()), 0, 1);
    }

    private static SKPath Polygon(params (double X, double Y)[] points)
    {
        var path = new SKPath();
        path.AddPoly([.. points.Select(p => new SKPoint((float)p.X, (float)p.Y))]);
        return path;
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private void Sky(params SKColor[] colors)
    {
        using var shader = SKShader.CreateLinearGradient(new(0, 0), new(0, H), colors, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        _canvas.DrawRect(0, 0, 640, H, paint);
    }

    private void Light(float x, float y, float radius, SKColor color)
    {
        using var shader = SKShader.CreateRadialGradient(
            new(x, y), radius, [color, color.WithAlpha(0)], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Screen };
        _canvas.DrawCircle(x, y, radius, paint);
    }

    private void Hills(float baseline, float height, float wave, double shift, SKColor color)
    {
        var points = new List<(double X, double Y)> { (0, H) };
        for (int x = 0; x <= 640; x += 4)
        {
            double p = (x + shift) / wave;
            points.Add((x, baseline - (height * (0.6 + (0.3 * Math.Sin(p)) + (0.18 * Math.Sin((p * 2.7) + 1))))));
        }

        points.Add((640, H));
        Fill(color, [.. points]);
    }

    private void Fill(SKColor color, params (double X, double Y)[] points)
    {
        using SKPath path = Polygon(points);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        _canvas.DrawPath(path, paint);
    }

    private void Circle(double x, double y, double r, SKColor color)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        _canvas.DrawCircle((float)x, (float)y, (float)r, paint);
    }

    private void Box(double x, double y, double w, double h, SKColor color)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        _canvas.DrawRect((float)x, (float)y, (float)w, (float)h, paint);
    }

    private void Lake(double t)
    {
        Sky(new(44, 50, 92), new(190, 88, 96), new(250, 170, 104), new(255, 214, 150));
        float sunY = (float)(196 + (t * 3));
        Light(410, sunY, 230, new(255, 190, 110, 190));
        Circle(410, sunY, 36, new(255, 240, 205));
        Hills(292, 92, 120, t * 2, new(104, 62, 92));
        Hills(300, 52, 74, 300 + (t * 5), new(62, 42, 74));
        Box(0, 298, 640, 182, new(112, 74, 104));
        for (int i = 0; i < 46; i++)
        {
            double y = 302 + (i * 3.9), sway = Math.Sin((t * 2.2) + (i * 1.3));
            double half = (14 + (i * 2.1)) * (0.65 + (0.35 * sway));
            Box(410 - half + (sway * 7), y, half * 2, 1.8, new(255, 204, 140, (byte)(205 - (i * 3))));
        }

        double boat = 120 + (t * 15), bob = 331 + (Math.Sin(t * 2) * 2);
        Fill(new(28, 22, 38), (boat, bob), (boat + 78, bob), (boat + 62, bob + 17), (boat + 14, bob + 17));
        Fill(new(248, 226, 204), (boat + 36, bob - 4), (boat + 36, bob - 92), (boat + 80, bob - 8));
        Fill(new(214, 176, 166), (boat + 31, bob - 4), (boat + 31, bob - 78), (boat + 4, bob - 8));
    }

    private void Fireworks(double t)
    {
        Sky(new(8, 10, 30), new(20, 24, 62), new(54, 42, 86));
        (double X, double Y, double Start, SKColor Color)[] bursts =
        [
            (190, 140, 0.2, new(255, 186, 90)), (430, 110, 1.6, new(120, 200, 255)),
            (310, 170, 3.1, new(255, 110, 130)), (500, 180, 4.6, new(180, 255, 170)),
            (150, 190, 6.0, new(240, 170, 255)), (360, 120, 7.2, new(255, 220, 140)),
        ];
        foreach ((double bx, double by, double start, SKColor color) in bursts)
        {
            double age = t - start;
            if (age is <= 0 or > 2.2)
            {
                continue;
            }

            double fade = 1 - (age / 2.2), reach = 150 * (1 - Math.Exp(-age * 2.4));
            Light((float)bx, (float)by, 210, color.WithAlpha((byte)(120 * fade)));
            for (int i = 0; i < 64; i++)
            {
                double angle = i * 2.399, r = reach * (0.45 + (0.55 * (i * 37 % 64) / 64));
                double x = bx + (Math.Cos(angle) * r), y = by + (Math.Sin(angle) * r) + (age * age * 16);
                Circle(x, y, 1.4 + (1.6 * fade), color.WithAlpha((byte)(255 * fade)));
            }
        }

        Hills(440, 62, 90, 60, new(10, 11, 26));
        for (int i = 0; i < 30; i++)
        {
            Circle(12 + (i * 21.4), 436 + (i * 53 % 26), 1.7, new(255, 206, 130, 200));
        }
    }

    private void Road(double t)
    {
        Sky(new(70, 136, 196), new(150, 198, 220), new(244, 224, 190));
        for (int i = 0; i < 5; i++)
        {
            double x = (((i * 160) + (t * 7)) % 800) - 90, y = 62 + (i * 37 % 78);
            foreach ((int dx, int r) in new[] { (0, 18), (24, 27), (54, 22), (80, 14) })
            {
                Circle(x + dx, y, r, new(255, 250, 240, 210));
            }
        }

        Hills(280, 74, 130, 90 + (t * 3), new(190, 118, 88));
        Hills(288, 34, 80, 400 + (t * 6), new(160, 88, 66));
        Box(0, 278, 640, 202, new(214, 160, 106));
        Fill(new(74, 72, 80), (304, 278), (336, 278), (560, 480), (80, 480));
        for (int i = 0; i < 9; i++)
        {
            double z = (i + (t * 2.6)) % 9 / 9, near = z * z, next = Math.Min(1, near + 0.02 + (near * 0.12));
            double y1 = 278 + (near * 202), y2 = 278 + (next * 202), w1 = 1 + (near * 7), w2 = 1 + (next * 7);
            Fill(new(250, 222, 130), (320 - w1, y1), (320 + w1, y1), (320 + w2, y2), (320 - w2, y2));
        }
    }

    private void Birthday(double t)
    {
        Sky(new(30, 16, 22), new(62, 30, 32), new(94, 48, 40));
        for (int i = 0; i < 16; i++)
        {
            SKColor color = (i % 3) switch
            {
                0 => new(255, 150, 90, 70),
                1 => new(255, 214, 140, 60),
                _ => new(220, 110, 130, 60),
            };
            Light((i * 97 % 640) + (float)(Math.Sin(t + i) * 4), 40 + (i * 61 % 190), 26 + (i * 7 % 30), color);
        }

        Box(0, 408, 640, 72, new(118, 60, 46));
        Box(176, 316, 288, 94, new(246, 222, 204));
        Box(176, 350, 288, 14, new(226, 108, 112));
        Box(216, 250, 208, 68, new(252, 236, 222));
        Box(216, 274, 208, 10, new(226, 108, 112));
        for (int i = 0; i < 7; i++)
        {
            float x = 238 + (i * 27.3f), flicker = (float)(Math.Sin((t * 11) + (i * 2)) * 1.6);
            Box(x - 3, 214, 6, 36, i % 2 == 0 ? new(126, 178, 206) : new(240, 190, 110));
            Light(x, 200, 74 + (flicker * 4), new(255, 186, 96, 120));
            Fill(new(255, 236, 170), (x - 5, 208), (x + flicker, 188), (x + 5, 208), (x, 214));
        }
    }

    private void Snow(double t)
    {
        Sky(new(58, 78, 112), new(128, 150, 178), new(216, 216, 218));
        Hills(330, 110, 140, 200, new(158, 174, 196));
        Hills(368, 52, 110, 40, new(224, 230, 238));
        for (int i = 0; i < 9; i++)
        {
            double x = 20 + (i * 77), y = 348 + (i * 29 % 26), size = 46 + (i * 17 % 30);
            for (int k = 0; k < 3; k++)
            {
                double top = y - (size * (1.5 - (k * 0.38))), half = size * (0.24 + (k * 0.13));
                double foot = top + (size * 0.74);
                Fill(new(44, 76, 78), (x, top), (x + half, foot), (x - half, foot));
            }
        }

        Box(0, 384, 640, 96, new(238, 242, 248));
        Box(364, 318, 132, 76, new(98, 60, 46));
        Fill(new(246, 250, 254), (346, 322), (430, 262), (514, 322));
        Light(398, 354, 64, new(255, 190, 100, 150));
        Box(384, 340, 26, 26, new(255, 220, 146));
        Box(446, 340, 26, 26, new(255, 220, 146));
        for (int i = 0; i < 130; i++)
        {
            double speed = 30 + (i % 5 * 16);
            double x = (((i * 73.7) + (Math.Sin(t + i) * 12)) % 660) - 5, y = ((i * 41.3) + (t * speed)) % 480;
            Circle(x, y, 1.2 + (i % 5 * 0.5), new(255, 255, 255, 220));
        }
    }

    private void DateStamp()
    {
        using var font = new SKFont(_stampFace, 25);
        using var shade = new SKPaint { Color = new(0, 0, 0, 170), IsAntialias = true };
        using var paint = new SKPaint { Color = new(246, 246, 236), IsAntialias = true };
        _canvas.DrawText("JUL  4 1994", 432, 428, font, shade);
        _canvas.DrawText("JUL  4 1994", 430, 426, font, paint);
    }

    private void AddTapeNoise(byte[] p)
    {
        for (int y = 0; y < H; y++)
        {
            int row = y * W * 4;

            // Real tapes have torn lines at the very bottom, where the VCR switches heads.
            int tear = y >= H - 7 ? (int)(Next() % 60) + ((y - H + 8) * 14) : 0;
            for (int x = 0; x < W; x++)
            {
                int i = row + (x * 4), grain = (int)(Next() % 15) - 7;
                if (tear > 0)
                {
                    int from = row + ((x + tear) % W * 4);
                    (p[i], p[i + 1], p[i + 2]) = (p[from], p[from + 1], p[from + 2]);
                    grain *= 3;
                }

                p[i] = Clamp(p[i] + grain);
                p[i + 1] = Clamp(p[i + 1] + grain);
                p[i + 2] = Clamp(p[i + 2] + grain);
            }
        }
    }

    private uint Next()
    {
        _noise ^= _noise << 13;
        _noise ^= _noise >> 17;
        return _noise ^= _noise << 5;
    }

    private void Measure(DemoFrame frame)
    {
        byte[] p = frame.Picture;
        const int sw = DemoFrame.ScopeWidth, sh = DemoFrame.ScopeHeight;
        const int gw = DemoFrame.GlowWidth, gh = DemoFrame.GlowHeight;
        int[] hits = new int[sw * sh], sums = new int[gw * gh * 4];
        for (int y = 0; y < H - 8; y += 3)
        {
            for (int x = 0; x < W; x += 2)
            {
                int i = ((y * W) + x) * 4;
                int luma = ((p[i] * 29) + (p[i + 1] * 150) + (p[i + 2] * 77)) >> 8;
                hits[((sh - 1 - (luma * (sh - 1) / 255)) * sw) + (x * sw / W)]++;
                int g = ((y * gh / H * gw) + (x * gw / W)) * 4;
                sums[g] += p[i];
                sums[g + 1] += p[i + 1];
                sums[g + 2] += p[i + 2];
                sums[g + 3]++;
            }
        }

        for (int i = 0; i < hits.Length; i++)
        {
            double a = Math.Pow(Math.Min(1, hits[i] / 22.0), 0.6);
            frame.Scope[i * 4] = (byte)(214 * a);
            frame.Scope[(i * 4) + 1] = (byte)(232 * a);
            frame.Scope[(i * 4) + 2] = (byte)(236 * a);
            frame.Scope[(i * 4) + 3] = (byte)(255 * a);
        }

        for (int i = 0; i < gw * gh; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                float value = sums[(i * 4) + c] / (float)Math.Max(1, sums[(i * 4) + 3]);
                _glow[(i * 3) + c] += (value - _glow[(i * 3) + c]) * 0.12f;
                frame.Glow[(i * 4) + c] = (byte)_glow[(i * 3) + c];
            }

            frame.Glow[(i * 4) + 3] = 255;
        }
    }
}
