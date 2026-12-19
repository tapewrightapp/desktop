using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App.Controls;

/// <summary>The whole tape at a glance: pictures, sound, and places that need attention.</summary>
internal sealed class TapeTimeline : Control
{
    public static readonly StyledProperty<TimeSpan> PositionProperty =
        AvaloniaProperty.Register<TapeTimeline, TimeSpan>(nameof(Position));

    private const int Shrink = 4;
    private const double StripTop = 30, StripHeight = 66, WaveTop = 104, WaveHeight = 30;
    private const int MostThumbs = 120;

    // The scale grows with the recording, so short and long tapes both fill the strip.
    private static readonly int[] SpanMinutes = [2, 5, 15, 30, 60, 120, 180, 240, 360];
    private static readonly IBrush Empty = new SolidColorBrush(Color.Parse("#16181B"));
    private static readonly IBrush Soft = new SolidColorBrush(Color.Parse("#A5A7AB"));
    private static readonly IBrush Text = new SolidColorBrush(Color.Parse("#F8F1E0"));
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#FFD02E"));
    private static readonly IBrush Head = new SolidColorBrush(Color.Parse("#FF5414"));
    private static readonly IBrush Wave = new SolidColorBrush(Color.Parse("#6E7278"));

    private readonly List<(TimeSpan At, WriteableBitmap Picture)> _thumbs = [];
    private readonly List<(TimeSpan At, double Level)> _sound = [];
    private TimeSpan _thumbEvery = TimeSpan.FromSeconds(2);
    private Point? _pointer;

    static TapeTimeline() => AffectsRender<TapeTimeline>(PositionProperty);

    public TimeSpan Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>Gets or sets the places worth checking.</summary>
    public IReadOnlyList<Problem> Problems { get; set; } = [];

    private TimeSpan Span => TimeSpan.FromMinutes(
        SpanMinutes.FirstOrDefault(m => m > Position.TotalMinutes, (int)Math.Ceiling(Position.TotalMinutes) + 1));

    /// <summary>Remembers how the tape looks and sounds at this moment.</summary>
    public void Add(TimeSpan at, LivePicture picture, double level)
    {
        _sound.Add((at, level));
        if (_thumbs.Count > 0 && at - _thumbs[^1].At < _thumbEvery)
        {
            return;
        }

        var small = new PixelSurface(LiveFeed.Width / Shrink, LiveFeed.Height / Shrink);
        small.Write(Reduce(picture.Pixels));
        _thumbs.Add((at, small.Bitmap));
        if (_thumbs.Count > MostThumbs)
        {
            // Keep every other one, so memory stays small however long the tape is.
            for (int i = _thumbs.Count - 1; i > 0; i -= 2)
            {
                _thumbs[i - 1].Picture.Dispose();
                _thumbs.RemoveAt(i - 1);
            }

            _thumbEvery *= 2;
        }
    }

    public void Clear()
    {
        _thumbs.ForEach(t => t.Picture.Dispose());
        _thumbs.Clear();
        _sound.Clear();
        _thumbEvery = TimeSpan.FromSeconds(2);
        Problems = [];
        InvalidateVisual();
    }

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
                for (int i = 0; i * step < now && _thumbs.Count > 0; i++)
                {
                    TimeSpan middle = Span * ((i + 0.5) * step / width);
                    WriteableBitmap picture = _thumbs.MinBy(t => (t.At - middle).Duration()).Picture;
                    context.DrawImage(picture, new Rect(i * step, StripTop, step - 1, StripHeight));
                }
            }
        }

        var loudness = new double[(int)(width / 4) + 1];
        foreach ((TimeSpan at, double level) in _sound)
        {
            int column = Math.Clamp((int)(X(at) / 4), 0, loudness.Length - 1);
            loudness[column] = Math.Max(loudness[column], level);
        }

        for (double x = 0; x < width; x += 4)
        {
            double h = Math.Max(2, loudness[(int)(x / 4)] * WaveHeight);
            context.DrawRectangle(
                x < now ? Wave : Empty, null, new Rect(x, WaveTop + ((WaveHeight - h) / 2), 2, h), 1, 1);
        }

        for (int i = 0; i < 8; i++)
        {
            TimeSpan time = Span * (i / 8.0);
            string label = i == 0 ? "0" : time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
            Write(context, label, new(X(time), WaveTop + WaveHeight + 8), Soft);
        }

        foreach (Problem problem in Problems)
        {
            double x = X(problem.At);
            bool near = _pointer is { } p && Math.Abs(p.X - x) < 10;
            double size = near ? 6 : 4.5;
            context.DrawRectangle(Warn, null, new Rect(x - 1, StripTop - 8, 2, StripHeight + 8));
            context.DrawEllipse(Warn, null, new Point(x, StripTop - 10), size, size);
            if (near)
            {
                string what = problem.MissingFrames != 0
                    ? $"{problem.MissingFrames} missing {(problem.MissingFrames == 1 ? "frame" : "frames")}"
                    : $"{problem.MissingSoundMs:0} ms of sound missing";
                Write(context, $"{what} at {problem.At:h\\:mm\\:ss}", new(x + 12, 2), Text);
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
        const int width = LiveFeed.Width / Shrink, height = LiveFeed.Height / Shrink;
        byte[] small = new byte[width * height * 4];
        for (int i = 0; i < small.Length; i++)
        {
            int pixel = i / 4, channel = i % 4, sum = 0;
            int start = ((pixel / width * Shrink * LiveFeed.Width) + (pixel % width * Shrink)) * 4;
            for (int k = 0; k < Shrink * Shrink; k++)
            {
                sum += picture[start + (((k / Shrink * LiveFeed.Width) + (k % Shrink)) * 4) + channel];
            }

            small[i] = (byte)(sum / (Shrink * Shrink));
        }

        return small;
    }

    private double X(TimeSpan time) => time / Span * Bounds.Width;
}
