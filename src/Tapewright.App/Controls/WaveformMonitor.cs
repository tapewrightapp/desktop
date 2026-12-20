using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Tapewright.App.Live;

namespace Tapewright.App.Controls;

/// <summary>A waveform monitor: brightness from left to right, or red, green and blue side by side.</summary>
internal sealed class WaveformMonitor : Control
{
    private static readonly string[] Colours = ["R", "G", "B"];
    private static readonly IBrush[] Inks = [Plot.Alarm, Plot.Good, new SolidColorBrush(Color.Parse("#7FA8FF"))];
    private static readonly Pen Limit = new(new SolidColorBrush(Color.Parse("#FFD02E"), 0.55), 1, new DashStyle([3, 4], 0));

    private readonly PixelSurface _trace = new(LivePicture.ScopeWidth, LivePicture.ScopeHeight, AlphaFormat.Premul);

    /// <summary>Gets or sets a value indicating whether to show each colour by itself.</summary>
    public bool IsParade { get; set; }

    public void Show(LivePicture picture)
    {
        _trace.Write(IsParade ? picture.Parade : picture.Scope);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using DrawingContext.PushedState clip = context.PushClip(new RoundedRect(area, 10));
        context.FillRectangle(Plot.Back, area);
        if (area.Height < 60 || area.Width < 80)
        {
            return;
        }

        var plot = new Rect(30, 14, area.Width - 38, area.Height - 26);
        for (int level = 0; level <= 100; level += 20)
        {
            double y = plot.Bottom - (plot.Height * level / 100);
            context.DrawLine(level is 0 or 100 ? Limit : Plot.Grid, new(plot.X, y), new(plot.Right, y));
            Plot.Write(context, level.ToString(), new(7, y - 7), size: 10);
        }

        context.DrawImage(_trace.Bitmap, plot);
        if (!IsParade)
        {
            return;
        }

        for (int i = 0; i < 3; i++)
        {
            Plot.Write(context, Colours[i], new(plot.X + (plot.Width * i / 3) + 4, 1), Inks[i], 10);
        }
    }
}
