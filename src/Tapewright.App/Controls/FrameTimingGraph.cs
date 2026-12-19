using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Tapewright.App.Controls;

/// <summary>How early or late each recent frame was. A missing frame would stand out as a tall bar.</summary>
internal sealed class FrameTimingGraph : Control
{
    private const int Count = 150; // About five seconds.
    private const double Range = 1; // Milliseconds above and below the middle.
    private static readonly IBrush Back = new SolidColorBrush(Color.Parse("#131417"));
    private static readonly IBrush Label = new SolidColorBrush(Color.Parse("#A5A7AB"));
    private static readonly IBrush Bar = new SolidColorBrush(Color.Parse("#7CCBA2"));
    private static readonly IBrush Late = new SolidColorBrush(Color.Parse("#FFD02E"));
    private static readonly Pen Middle = new(new SolidColorBrush(Colors.White, 0.16), 1);

    private readonly double[] _offsets = new double[Count];
    private int _next;

    public void Add(double milliseconds)
    {
        _offsets[_next] = milliseconds;
        _next = (_next + 1) % Count;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using DrawingContext.PushedState clip = context.PushClip(new RoundedRect(area, 10));
        context.FillRectangle(Back, area);
        double middle = area.Height / 2, pitch = area.Width / Count;
        context.DrawLine(Middle, new(0, middle), new(area.Width, middle));
        for (int i = 0; i < Count; i++)
        {
            double offset = _offsets[(_next + i) % Count];
            double height = Math.Clamp(Math.Abs(offset) / Range, 0.02, 1) * (middle - 6);
            double top = offset > 0 ? middle - height : middle;
            IBrush brush = Math.Abs(offset) > Range / 2 ? Late : Bar;
            context.FillRectangle(brush, new Rect(i * pitch, top, Math.Max(1, pitch - 0.8), height));
        }

        Write(context, "1 ms late", new(10, 6));
        Write(context, "1 ms early", new(10, area.Height - 21));
    }

    private static void Write(DrawingContext context, string text, Point at)
    {
        var face = new Typeface("fonts:Inter#Inter");
        context.DrawText(
            new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 12, Label), at);
    }
}
