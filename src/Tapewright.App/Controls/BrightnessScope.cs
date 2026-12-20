using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Tapewright.App.Live;

namespace Tapewright.App.Controls;

/// <summary>Shows how bright each part of the picture is, and where detail would be lost.</summary>
internal sealed class BrightnessScope : Control
{
    private static readonly IBrush Back = new SolidColorBrush(Color.Parse("#131417"));
    private static readonly IBrush Plate = new SolidColorBrush(Color.Parse("#131417"), 0.88);
    private static readonly IBrush Label = new SolidColorBrush(Color.Parse("#A5A7AB"));
    private static readonly Pen Limit =
        new(new SolidColorBrush(Color.Parse("#FFD02E"), 0.6), 1, new DashStyle([3, 4], 0));

    private readonly PixelSurface _trace = new(LivePicture.ScopeWidth, LivePicture.ScopeHeight, AlphaFormat.Premul);

    public void Show(LivePicture picture)
    {
        _trace.Write(picture.Scope);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Height < 80)
        {
            return; // Too small to read.
        }

        var area = new Rect(Bounds.Size);
        using DrawingContext.PushedState clip = context.PushClip(new RoundedRect(area, 10));
        context.FillRectangle(Back, area);
        Rect plot = area.Deflate(new Thickness(0, 10));
        context.DrawImage(_trace.Bitmap, plot);
        double high = plot.Y + (plot.Height * (1 - (245 / 255.0)));
        double low = plot.Y + (plot.Height * (1 - (10 / 255.0)));
        context.DrawLine(Limit, new(0, high), new(area.Width, high));
        context.DrawLine(Limit, new(0, low), new(area.Width, low));
        Write(context, "Too bright", new(10, high + 4));
        Write(context, "Too dark", new(10, low - 19));
    }

    private static void Write(DrawingContext context, string text, Point at)
    {
        var face = new Typeface("fonts:Inter#Inter");
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 12, Label);

        // A dark plate keeps the words readable when the trace runs behind them.
        context.DrawRectangle(Plate, null, new Rect(at.X - 5, at.Y - 1, label.Width + 10, label.Height + 2), 4, 4);
        context.DrawText(label, at);
    }
}
