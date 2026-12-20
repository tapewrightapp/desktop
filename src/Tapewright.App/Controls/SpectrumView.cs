using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tapewright.Core;

namespace Tapewright.App.Controls;

/// <summary>How strong each frequency is, from 20 Hz to 24 kHz, for left and right.</summary>
internal sealed class SpectrumView : Control
{
    private const double Lowest = 20, Highest = 24000, Top = 0, Bottom = -100;

    /// <summary>How often a colour NTSC signal draws a line. Televisions and cables can leak it into the sound.</summary>
    private const double LineRate = 4_500_000 / 286.0;

    private static readonly (double Hertz, string Label)[] Marks =
        [(50, "50"), (100, "100"), (200, "200"), (500, "500"), (1000, "1k"), (2000, "2k"), (5000, "5k"), (10000, "10k")];

    private static readonly Pen LeftPen = new(Plot.Good, 1.2), RightPen = new(Plot.Right, 1.2);
    private static readonly Pen Whistle = new(new SolidColorBrush(Color.Parse("#FFD02E"), 0.5), 1, new DashStyle([3, 4], 0));

    private readonly float[] _left = new float[SoundAnalyser.SpectrumSamples / 2], _right = new float[SoundAnalyser.SpectrumSamples / 2];

    public bool IsHeld { get; set; }

    public void Show(SoundAnalyser sound)
    {
        if (IsHeld)
        {
            return;
        }

        (float[] left, float[] right) = sound.Spectrum();
        for (int i = 0; i < left.Length; i++)
        {
            // Rises at once and falls slowly, so short sounds can be seen.
            _left[i] = Math.Max(left[i], _left[i] - 2.5f);
            _right[i] = Math.Max(right[i], _right[i] - 2.5f);
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        using DrawingContext.PushedState clip = context.PushClip(new RoundedRect(area, 10));
        context.FillRectangle(Plot.Back, area);
        var plot = new Rect(30, 8, Math.Max(1, area.Width - 38), Math.Max(1, area.Height - 26));
        for (int level = -20; level > Bottom; level -= 20)
        {
            double y = Y(level);
            context.DrawLine(Plot.Grid, new(plot.X, y), new(plot.Right, y));
            Plot.Write(context, level.ToString(), new(5, y - 7), size: 10);
        }

        double before = 0;
        foreach ((double hertz, string label) in Marks)
        {
            double x = X(hertz);
            context.DrawLine(Plot.Grid, new(x, plot.Y), new(x, plot.Bottom));
            if (x - before > 24)
            {
                Plot.Write(context, label, new(x - 6, area.Height - 16), size: 10);
                before = x;
            }
        }

        context.DrawLine(Whistle, new(X(LineRate), plot.Y), new(X(LineRate), plot.Bottom));
        Draw(_right, RightPen);
        Draw(_left, LeftPen);
        Plot.Write(context, "dBFS", new(5, 4), size: 10);
        Plot.Write(context, "L", new(plot.X + 6, 5), Plot.Good);
        Plot.Write(context, "R", new(plot.X + 18, 5), Plot.Right);

        double X(double hertz) => plot.X + (plot.Width * Math.Log(hertz / Lowest) / Math.Log(Highest / Lowest));
        double Y(double level) => plot.Y + (plot.Height * (Top - Math.Clamp(level, Bottom, Top)) / (Top - Bottom));

        void Draw(float[] levels, Pen pen)
        {
            if (levels[1] == 0)
            {
                return; // Nothing has been heard yet.
            }

            var line = new StreamGeometry();
            using (StreamGeometryContext to = line.Open())
            {
                const double width = SoundAnalyser.SampleRate / (double)SoundAnalyser.SpectrumSamples;
                for (int x = 0; x <= (int)plot.Width; x++)
                {
                    double from = Lowest * Math.Pow(Highest / Lowest, x / plot.Width) / width;
                    double until = Lowest * Math.Pow(Highest / Lowest, (x + 1) / plot.Width) / width;
                    int first = Math.Min((int)from, levels.Length - 2);
                    double level = levels[first] + ((levels[first + 1] - levels[first]) * Math.Min(1, from - first));
                    for (int i = first + 1; i < until && i < levels.Length; i++)
                    {
                        level = Math.Max(level, levels[i]);
                    }

                    var at = new Point(plot.X + x, Y(level));
                    if (x == 0)
                    {
                        to.BeginFigure(at, false);
                    }
                    else
                    {
                        to.LineTo(at);
                    }
                }

                to.EndFigure(false);
            }

            context.DrawGeometry(null, pen, line);
        }
    }
}
