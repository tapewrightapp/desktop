using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Tapewright.App.Live;

namespace Tapewright.App.Controls;

/// <summary>A vectorscope: the direction is the hue, and the distance from the middle is the saturation.</summary>
internal sealed class Vectorscope : Control
{
    // Cb and Cr of the colour bars at 75%, as SMPTE test patterns have them, from -0.5 to 0.5.
    private static readonly (string Name, double Blue, double Red)[] Targets =
    [
        ("R", -0.127, 0.375), ("Mg", 0.248, 0.314), ("B", 0.375, -0.061),
        ("Cy", 0.127, -0.375), ("G", -0.248, -0.314), ("Yl", -0.375, 0.061),
    ];

    private static readonly Pen Box = new(new SolidColorBrush(Colors.White, 0.4), 1);

    private readonly PixelSurface _trace = new(LivePicture.VectorSize, LivePicture.VectorSize, AlphaFormat.Premul);

    public void Show(LivePicture picture)
    {
        _trace.Write(picture.Vector);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using DrawingContext.PushedState clip = context.PushClip(new RoundedRect(area, 10));
        context.FillRectangle(Plot.Back, area);
        double size = Math.Min(area.Width, area.Height) - 12;
        if (size < 50)
        {
            return;
        }

        Point middle = area.Center;
        var plot = new Rect(middle.X - (size / 2), middle.Y - (size / 2), size, size);
        context.DrawEllipse(null, Plot.Grid, middle, size / 2, size / 2);
        context.DrawEllipse(null, Plot.Grid, middle, size / 4, size / 4);
        context.DrawLine(Plot.Grid, new(plot.X, middle.Y), new(plot.Right, middle.Y));
        context.DrawLine(Plot.Grid, new(middle.X, plot.Y), new(middle.X, plot.Bottom));

        // Skin of every shade lies near this line, which is 123 degrees round from blue.
        double angle = 123 * Math.PI / 180;
        context.DrawLine(Plot.Axis, middle, middle + new Point(Math.Cos(angle) * size / 2, -Math.Sin(angle) * size / 2));
        context.DrawImage(_trace.Bitmap, plot);
        foreach ((string name, double blue, double red) in Targets)
        {
            var at = new Point(middle.X + (blue * size), middle.Y - (red * size));
            context.DrawRectangle(null, Box, new Rect(at.X - 4, at.Y - 4, 8, 8));
            Plot.Write(context, name, new(at.X + (blue < 0 ? -18 : 7), at.Y - 7), size: 9);
        }
    }
}
