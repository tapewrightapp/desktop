using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tapewright.App.Demo;

namespace Tapewright.App.Controls;

/// <summary>The whole tape at a glance: pictures, sound, and places that need attention.</summary>
internal sealed class TapeTimeline : Control
{
    public static readonly StyledProperty<TimeSpan> PositionProperty =
        AvaloniaProperty.Register<TapeTimeline, TimeSpan>(nameof(Position));

    private const int Shrink = 4;
    private const double StripTop = 30, StripHeight = 66, WaveTop = 104, WaveHeight = 30;
    private static readonly TimeSpan Tape = TimeSpan.FromMinutes(120);
    private static readonly IBrush Empty = new SolidColorBrush(Color.Parse("#16181B"));
    private static readonly IBrush Soft = new SolidColorBrush(Color.Parse("#A5A7AB"));
    private static readonly IBrush Text = new SolidColorBrush(Color.Parse("#F8F1E0"));
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#FFD02E"));
    private static readonly IBrush Head = new SolidColorBrush(Color.Parse("#FF5414"));
    private static readonly IBrush Wave = new SolidColorBrush(Color.Parse("#6E7278"));

    private readonly Dictionary<int, Bitmap> _thumbs = [];
    private readonly DemoTape _source = new();
    private Point? _pointer;

    static TapeTimeline() => AffectsRender<TapeTimeline>(PositionProperty);

    public TimeSpan Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>Gets or sets the places where frames went missing, and how many.</summary>
    public IReadOnlyList<(TimeSpan At, int Frames)> Problems { get; set; } = [];

    public override void Render(DrawingContext context)
    {
        double width = Bounds.Width, now = X(Position);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // Lets the pointer register anywhere.

        var strip = new Rect(0, StripTop, width, StripHeight);
        using (context.PushClip(new RoundedRect(strip, 10)))
        {
            context.FillRectangle(Empty, strip);
            using (context.PushClip(new Rect(0, StripTop, now, StripHeight)))
            {
                const double step = StripHeight * 4 / 3;
                for (int i = 0; i * step < now; i++)
                {
                    context.DrawImage(Thumb(i), new Rect(i * step, StripTop, step - 1, StripHeight));
                }
            }
        }

        for (double x = 0; x < width; x += 4)
        {
            double n = x * 0.11;
            double loud = Math.Abs((Math.Sin(n) * 0.5) + (Math.Sin(n * 2.31) * 0.3) + (Math.Sin(n * 7.7) * 0.2));
            double h = x < now ? (0.2 + (0.8 * loud)) * WaveHeight : 2;
            context.DrawRectangle(
                x < now ? Wave : Empty, null, new Rect(x, WaveTop + ((WaveHeight - h) / 2), 2, h), 1, 1);
        }

        for (int minute = 0; minute < 120; minute += 15)
        {
            string label = minute == 0 ? "0" : $"{minute} min";
            Write(context, label, new(X(TimeSpan.FromMinutes(minute)), WaveTop + WaveHeight + 8), Soft);
        }

        foreach ((TimeSpan at, int frames) in Problems.Where(p => p.At <= Position))
        {
            double x = X(at);
            bool near = _pointer is { } p && Math.Abs(p.X - x) < 10;
            double size = near ? 6 : 4.5;
            context.DrawRectangle(Warn, null, new Rect(x - 1, StripTop - 8, 2, StripHeight + 8));
            context.DrawEllipse(Warn, null, new Point(x, StripTop - 10), size, size);
            if (near)
            {
                string unit = frames == 1 ? "frame" : "frames";
                Write(context, $"{frames} missing {unit} at {at:h\\:mm\\:ss}", new(x + 12, 2), Text);
            }
        }

        context.DrawRectangle(
            Head, null, new Rect(now - 1, StripTop - 8, 2.5, WaveTop + WaveHeight - StripTop + 12), 1, 1);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointer = null;
        InvalidateVisual();
    }

    private static void Write(DrawingContext context, string text, Point at, IBrush brush)
    {
        var face = new Typeface("fonts:Inter#Inter");
        context.DrawText(
            new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 13, brush), at);
    }

    // Averages each block of pixels, which also hides the tape noise at this size.
    private static byte[] Reduce(byte[] picture)
    {
        const int width = DemoFrame.Width / Shrink, height = DemoFrame.Height / Shrink;
        byte[] small = new byte[width * height * 4];
        for (int i = 0; i < small.Length; i++)
        {
            int pixel = i / 4, channel = i % 4, sum = 0;
            int start = ((pixel / width * Shrink * DemoFrame.Width) + (pixel % width * Shrink)) * 4;
            for (int k = 0; k < Shrink * Shrink; k++)
            {
                sum += picture[start + (((k / Shrink * DemoFrame.Width) + (k % Shrink)) * 4) + channel];
            }

            small[i] = (byte)(sum / (Shrink * Shrink));
        }

        return small;
    }

    private double X(TimeSpan time) => time / Tape * Bounds.Width;

    private Bitmap Thumb(int index)
    {
        if (_thumbs.TryGetValue(index, out Bitmap? ready))
        {
            return ready;
        }

        var frame = new DemoFrame();
        _source.Render((index * 13.7) + (index * index * 0.61), frame);
        var small = new PixelSurface(DemoFrame.Width / Shrink, DemoFrame.Height / Shrink);
        small.Write(Reduce(frame.Picture));
        return _thumbs[index] = small.Bitmap;
    }
}
