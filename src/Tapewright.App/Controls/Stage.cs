using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App.Controls;

/// <summary>Light around the live picture in its own colours, with sound levels beside it.</summary>
internal sealed class Stage : Control
{
    /// <summary>Room for the sound levels, to the right of the picture.</summary>
    public const double MeterSpace = 84;

    private static readonly IBrush Base = new SolidColorBrush(Color.Parse("#131417"));
    private static readonly IBrush Shade = new SolidColorBrush(Color.Parse("#0D0E10"), 0.42);
    private static readonly IBrush Off = new SolidColorBrush(Colors.White, 0.1);
    private static readonly IBrush Hot = new SolidColorBrush(Color.Parse("#FF5414"));
    private static readonly int[] Scale = [0, -6, -12, -18, -24, -36, -48, -60];
    private static readonly RenderOptions Smooth = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    private readonly PixelSurface _glow = new(LivePicture.GlowWidth, LivePicture.GlowHeight);
    private bool _hasPicture;
    private readonly double[] _peak = [SoundReading.Floor, SoundReading.Floor];
    private readonly double[] _average = [SoundReading.Floor, SoundReading.Floor];
    private readonly double[] _held = [SoundReading.Floor, SoundReading.Floor];
    private readonly int[] _heldFor = new int[2];
    private long _clipped;

    public void Show(LivePicture picture)
    {
        _hasPicture = true;
        _glow.Write(picture.Glow);
        InvalidateVisual();
    }

    /// <summary>Moves the meters. Call twenty times a second.</summary>
    public void Show(SoundReading sound)
    {
        Follow(0, sound.Peak.Left, sound.Average.Left);
        Follow(1, sound.Peak.Right, sound.Average.Right);
        _clipped = sound.Clipped;
        InvalidateVisual();
    }

    public void Clear()
    {
        _hasPicture = false;
        _peak.AsSpan().Fill(SoundReading.Floor);
        _average.AsSpan().Fill(SoundReading.Floor);
        _held.AsSpan().Fill(SoundReading.Floor);
        _clipped = 0;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using (context.PushClip(new RoundedRect(area, 18)))
        {
            context.FillRectangle(Base, area);
            using (context.PushOpacity(_hasPicture ? 0.5 : 0))
            using (context.PushRenderOptions(Smooth))
            {
                context.DrawImage(_glow.Bitmap, area.Inflate(40));
            }

            context.FillRectangle(Shade, area);
        }

        if (area.Height < 80)
        {
            return;
        }

        DrawMeters(context, area.Deflate(new Thickness(0, 14, MeterSpace, 14)));
    }

    // Rises at once and falls 20 dB in 1.5 seconds. The line above waits a second and a half before it falls.
    private void Follow(int side, double peak, double average)
    {
        _peak[side] = Math.Max(peak, _peak[side] - 0.67);
        _average[side] = average;
        _heldFor[side]++;
        if (_peak[side] >= _held[side])
        {
            (_held[side], _heldFor[side]) = (_peak[side], 0);
        }
        else if (_heldFor[side] > 30)
        {
            _held[side] -= 1;
        }
    }

    private void DrawMeters(DrawingContext context, Rect screen)
    {
        double top = screen.Top + 12, height = screen.Height - 12, left = screen.Right + 12;
        for (int side = 0; side < 2; side++)
        {
            double x = left + (side * 15);
            context.DrawRectangle(Off, null, new Rect(x, top, 11, height), 2, 2);
            Fill(x, _peak[side], Plot.Good, -18, SoundReading.Floor, 0.45);
            Fill(x, _peak[side], Plot.Warn, -6, -18, 0.45);
            Fill(x, _peak[side], Hot, 0, -6, 0.6);
            Fill(x, _average[side], Plot.Good, -18, SoundReading.Floor, 1);
            Fill(x, _average[side], Plot.Warn, -6, -18, 1);
            Fill(x, _average[side], Hot, 0, -6, 1);
            if (_held[side] > -60)
            {
                context.FillRectangle(_held[side] > -6 ? Hot : Plot.Text, new Rect(x, Y(_held[side]) - 1, 11, 2));
            }

            // Stays on, so that clipping is noticed later too.
            context.DrawRectangle(_clipped > 0 ? Hot : Off, null, new Rect(x, screen.Top, 11, 7), 2, 2);
        }

        foreach (int level in Scale)
        {
            Plot.Write(context, level.ToString(), new(left + 33, Math.Min(Y(level) - 7, screen.Bottom - 12)), size: 10);
        }

        double Y(double level) => top + (height * -Math.Clamp(level, -60, 0) / 60);

        void Fill(double x, double level, IBrush brush, double most, double least, double strength)
        {
            if (Math.Min(level, most) is double end && end > Math.Max(least, -60))
            {
                using (context.PushOpacity(strength))
                {
                    context.FillRectangle(brush, new Rect(x, Y(end), 11, Y(least) - Y(end)));
                }
            }
        }
    }
}
