using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tapewright.App.Demo;

namespace Tapewright.App.Controls;

/// <summary>The live picture, lit by its own colours, with sound levels beside it.</summary>
internal sealed class Stage : Control
{
    private const double MeterSpace = 46;
    private static readonly IBrush Base = new SolidColorBrush(Color.Parse("#131417"));
    private static readonly IBrush Shade = new SolidColorBrush(Color.Parse("#0D0E10"), 0.42);
    private static readonly IBrush Off = new SolidColorBrush(Colors.White, 0.13);
    private static readonly IBrush On = new SolidColorBrush(Color.Parse("#F8F1E0"));
    private static readonly IBrush Hot = new SolidColorBrush(Color.Parse("#FF5414"));
    private static readonly RenderOptions Smooth = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    private readonly PixelSurface _picture = new(DemoFrame.Width, DemoFrame.Height);
    private readonly PixelSurface _glow = new(DemoFrame.GlowWidth, DemoFrame.GlowHeight);
    private readonly double[] _level = new double[2];
    private readonly double[] _peak = new double[2];

    public void Show(DemoFrame frame)
    {
        _picture.Write(frame.Picture);
        _glow.Write(frame.Glow);
        Follow(0, frame.Left);
        Follow(1, frame.Right);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using (context.PushClip(new RoundedRect(area, 18)))
        {
            context.FillRectangle(Base, area);
            using (context.PushOpacity(0.5))
            using (context.PushRenderOptions(Smooth))
            {
                context.DrawImage(_glow.Bitmap, area.Inflate(40));
            }

            context.FillRectangle(Shade, area);
        }

        double height = Math.Min(area.Height - 56, (area.Width - 56 - MeterSpace) * 3 / 4);
        if (height < 60)
        {
            return;
        }

        double width = height * 4 / 3;
        var screen = new Rect((area.Width - width - MeterSpace) / 2, (area.Height - height) / 2, width, height);
        var corners = new RoundedRect(screen, 8);
        var shadow = new BoxShadow { OffsetY = 18, Blur = 60, Color = Color.FromArgb(150, 0, 0, 0) };
        context.DrawRectangle(Brushes.Black, null, corners, new BoxShadows(shadow));
        using (context.PushClip(corners))
        using (context.PushRenderOptions(Smooth))
        {
            context.DrawImage(_picture.Bitmap, screen);
        }

        DrawMeters(context, screen);
    }

    private void Follow(int channel, double value)
    {
        double level = _level[channel];
        _level[channel] = value > level ? value : level + ((value - level) * 0.22);
        _peak[channel] = Math.Max(_level[channel], _peak[channel] - 0.006);
    }

    private void DrawMeters(DrawingContext context, Rect screen)
    {
        const int steps = 48;
        double pitch = screen.Height / steps;
        for (int channel = 0; channel < 2; channel++)
        {
            double x = screen.Right + 20 + (channel * 14);
            int lit = (int)(_level[channel] * steps), peak = (int)(_peak[channel] * steps);
            for (int i = 0; i < steps; i++)
            {
                bool shown = i < lit || i == peak;
                IBrush brush = !shown ? Off : i >= steps - 5 ? Hot : On;
                var bar = new Rect(x, screen.Bottom - ((i + 1) * pitch) + 1, 9, pitch - 2.5);
                context.DrawRectangle(brush, null, bar, 1.5, 1.5);
            }
        }
    }
}
