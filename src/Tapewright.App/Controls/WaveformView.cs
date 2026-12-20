using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tapewright.Core;

namespace Tapewright.App.Controls;

/// <summary>The latest sound, left above right, with clipping, clicks and dropouts marked.</summary>
internal sealed class WaveformView : Control
{
    private static readonly Pen Click = new(Plot.Warn, 1.5);
    private static readonly Pen Cut = new(Plot.Alarm, 2);
    private static readonly IBrush Gap = new SolidColorBrush(Color.Parse("#7FA8FF"), 0.45);
    private static readonly double[] Lines = [-6, -18];

    private readonly SoundColumn[] _columns = new SoundColumn[SoundAnalyser.Columns];
    private long _last;

    /// <summary>Gets or sets how much to show, in seconds.</summary>
    public int Seconds { get; set; } = 10;

    /// <summary>Gets or sets a value indicating whether to keep the picture still.</summary>
    public bool IsHeld { get; set; }

    public void Show(SoundAnalyser sound)
    {
        if (!IsHeld)
        {
            _last = sound.CopyColumns(_columns);
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using DrawingContext.PushedState clip = context.PushClip(new RoundedRect(area, 10));
        context.FillRectangle(Plot.Back, area);
        const double bottom = 18;
        double lane = (area.Height - bottom) / 2;
        if (lane < 20)
        {
            return;
        }

        // Each bar covers the same columns from one moment to the next, or the wave would shimmer.
        int wanted = Math.Min(Seconds * 100, _columns.Length), each = Math.Max(1, (int)Math.Ceiling(wanted / area.Width));
        int bars = wanted / each, over = (int)(_last % each);
        double pitch = area.Width / bars;
        for (int side = 0; side < 2; side++)
        {
            double middle = (lane * side) + (lane / 2), half = (lane / 2) - 3;
            foreach (double line in Lines)
            {
                double y = half * Math.Pow(10, line / 20);
                context.DrawLine(Plot.Grid, new(0, middle - y), new(area.Width, middle - y));
                context.DrawLine(Plot.Grid, new(0, middle + y), new(area.Width, middle + y));
                Plot.Write(context, line.ToString("0"), new(area.Width - 24, middle - y - 7), size: 10);
            }

            context.DrawLine(Plot.Axis, new(0, middle), new(area.Width, middle));
            var wave = new StreamGeometry();
            using (StreamGeometryContext pen = wave.Open())
            {
                for (int bar = 0; bar < bars; bar++)
                {
                    (float low, float high) = (0, 0);
                    foreach (SoundColumn column in Covered(bar, bars, each, over))
                    {
                        low = Math.Min(low, side == 0 ? column.LeftLow : column.RightLow);
                        high = Math.Max(high, side == 0 ? column.LeftHigh : column.RightHigh);
                    }

                    double top = middle - (high * half) - 0.5, end = middle - (low * half) + 0.5, x = bar * pitch;
                    pen.BeginFigure(new(x, top), true);
                    pen.LineTo(new(x + pitch, top));
                    pen.LineTo(new(x + pitch, end));
                    pen.LineTo(new(x, end));
                    pen.EndFigure(true);
                }
            }

            context.DrawGeometry(side == 0 ? Plot.Good : Plot.Right, null, wave);
            Plot.Write(context, side == 0 ? "L" : "R", new(8, (lane * side) + 4), Plot.Text);
        }

        for (int bar = 0; bar < bars; bar++)
        {
            SoundMarks marks = SoundMarks.None;
            foreach (SoundColumn column in Covered(bar, bars, each, over))
            {
                marks |= column.Marks;
            }

            double x = (bar + 0.5) * pitch;
            if (marks.HasFlag(SoundMarks.Gap))
            {
                context.FillRectangle(Gap, new Rect(x - 2, 0, 4, lane * 2));
            }

            if (marks.HasFlag(SoundMarks.Click))
            {
                context.DrawLine(Click, new(x, 0), new(x, lane * 2));
            }

            if (marks.HasFlag(SoundMarks.Clip))
            {
                context.DrawLine(Cut, new(x, 0), new(x, 9));
                context.DrawLine(Cut, new(x, (lane * 2) - 9), new(x, lane * 2));
            }
        }

        for (int i = 0; i < 4; i++)
        {
            double ago = Seconds * (1 - (i / 4.0));
            Plot.Write(context, $"−{ago:0.#} s", new((area.Width * i / 4) + 6, area.Height - 16), size: 10);
        }

        string now = IsHeld ? "held" : "now";
        Plot.Write(context, now, new(area.Width - 32, area.Height - 16), IsHeld ? Plot.Warn : null, 10);
    }

    private ReadOnlySpan<SoundColumn> Covered(int bar, int bars, int each, int over)
    {
        int from = _columns.Length - over - ((bars - bar) * each);
        return from < 0 ? default : _columns.AsSpan(from, each);
    }
}
