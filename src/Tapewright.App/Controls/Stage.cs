using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App.Controls;

/// <summary>The live picture, lit by its own colours, with sound levels beside it.</summary>
internal sealed class Stage : Control
{
    private const double MeterSpace = 46;
    private static readonly IBrush Base = new SolidColorBrush(Color.Parse("#131417"));
    private static readonly IBrush Shade = new SolidColorBrush(Color.Parse("#0D0E10"), 0.42);
    private static readonly IBrush Off = new SolidColorBrush(Colors.White, 0.13);
    private static readonly IBrush On = new SolidColorBrush(Color.Parse("#F8F1E0"));
    private static readonly IBrush Quiet = new SolidColorBrush(Color.Parse("#A5A7AB"));
    private static readonly IBrush Hot = new SolidColorBrush(Color.Parse("#FF5414"));
    private static readonly RenderOptions Smooth = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    private readonly PixelSurface _picture = new(LiveFeed.Width, LiveFeed.Height);
    private readonly PixelSurface _glow = new(LivePicture.GlowWidth, LivePicture.GlowHeight);
    private bool _hasPicture;
    private readonly double[] _level = new double[2];
    private readonly double[] _peak = new double[2];

    public void Show(LivePicture picture, double left, double right)
    {
        _hasPicture = true;
        _picture.Write(picture.Pixels);
        _glow.Write(picture.Glow);
        Follow(0, left);
        Follow(1, right);
        InvalidateVisual();
    }

    public void Clear()
    {
        _hasPicture = false;
        Array.Clear(_level);
        Array.Clear(_peak);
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
            if (_hasPicture)
            {
                context.DrawImage(_picture.Bitmap, screen);
            }
        }

        if (!_hasPicture)
        {
            var face = new Typeface("fonts:Inter#Inter");
            var words = new FormattedText(
                "The tape will appear here", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 16, Quiet);
            context.DrawText(words, screen.Center - new Point(words.Width / 2, words.Height / 2));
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
