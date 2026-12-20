using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Tapewright.App.Controls;

/// <summary>Two versions of one picture, with a line to drag between them.</summary>
public sealed class CompareImage : Control
{
    public static readonly StyledProperty<Bitmap?> BeforeProperty = AvaloniaProperty.Register<CompareImage, Bitmap?>(nameof(Before));
    public static readonly StyledProperty<Bitmap?> AfterProperty = AvaloniaProperty.Register<CompareImage, Bitmap?>(nameof(After));
    public static readonly StyledProperty<double> ZoomProperty = AvaloniaProperty.Register<CompareImage, double>(nameof(Zoom), 1);
    public static readonly StyledProperty<double> AtProperty =
        AvaloniaProperty.Register<CompareImage, double>(nameof(At), 0.5, coerce: (_, v) => Math.Clamp(v, 0, 1));

    // A pixel of a tape is a little narrower than it is high.
    private const double PixelShape = 10 / 11.0;

    private static readonly IBrush Line = new SolidColorBrush(Color.Parse("#F8F1E0"));
    private static readonly RenderOptions Smooth = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    private Point _middle = new(0.5, 0.5), _from;
    private bool _isPanning;

    static CompareImage()
    {
        AffectsRender<CompareImage>(BeforeProperty, AfterProperty, ZoomProperty, AtProperty);
        AffectsMeasure<CompareImage>(AfterProperty);
        FocusableProperty.OverrideDefaultValue<CompareImage>(true);
    }

    public CompareImage() => (ClipToBounds, Cursor) = (true, new Cursor(StandardCursorType.SizeWestEast));

    public Bitmap? Before
    {
        get => GetValue(BeforeProperty);
        set => SetValue(BeforeProperty, value);
    }

    public Bitmap? After
    {
        get => GetValue(AfterProperty);
        set => SetValue(AfterProperty, value);
    }

    /// <summary>Gets or sets how much closer to look, where 1 shows the whole picture.</summary>
    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>Gets or sets where the line is, from 0 to 1.</summary>
    public double At
    {
        get => GetValue(AtProperty);
        set => SetValue(AtProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Black, area);
        if (Before is not { } before || After is not { } after)
        {
            return;
        }

        double x = area.Width * At;
        using (context.PushRenderOptions(Smooth))
        {
            context.DrawImage(after, Part(after), area);
            using (context.PushClip(new Rect(0, 0, x, area.Height)))
            {
                context.DrawImage(before, Part(before), area);
            }
        }

        context.FillRectangle(Line, new Rect(x - 1, 0, 2, area.Height));
        context.DrawEllipse(Line, null, new Point(x, area.Height / 2), 11, 11);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double shape = After is { } after ? after.PixelSize.Width * PixelShape / after.PixelSize.Height : 4 / 3.0;
        double width = double.IsInfinity(availableSize.Width) ? 640 : availableSize.Width;
        double height = Math.Min(width / shape, availableSize.Height);
        return new Size(height * shape, height);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _isPanning = !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        _from = e.GetPosition(this);
        Move(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Move(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = e.Key switch { Key.Left => -0.02, Key.Right => 0.02, _ => 0 };
        At += step;
        e.Handled |= step != 0;
    }

    private void Move(PointerEventArgs e)
    {
        Point to = e.GetPosition(this);
        PointerPointProperties buttons = e.GetCurrentPoint(this).Properties;
        if (buttons.IsLeftButtonPressed)
        {
            At = to.X / Math.Max(1, Bounds.Width);
        }
        else if (_isPanning && buttons.IsRightButtonPressed)
        {
            Vector moved = to - _from;
            _middle -= new Vector(moved.X / Bounds.Width / Zoom, moved.Y / Bounds.Height / Zoom);
            _from = to;
            InvalidateVisual();
        }
    }

    private Rect Part(Bitmap picture)
    {
        double half = 0.5 / Math.Max(1, Zoom);
        _middle = new Point(Math.Clamp(_middle.X, half, 1 - half), Math.Clamp(_middle.Y, half, 1 - half));
        Size all = picture.Size;
        return new Rect((_middle.X - half) * all.Width, (_middle.Y - half) * all.Height, all.Width * half * 2, all.Height * half * 2);
    }
}
