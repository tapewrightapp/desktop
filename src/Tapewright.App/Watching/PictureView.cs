using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using SkiaSharp;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Only the picture, in the size and style the user wants.</summary>
/// <remarks>
/// Pictures are chosen and drawn on the thread that draws the screen, each time the screen is drawn. Going
/// through the thread that handles buttons and text left out a third of them.
/// </remarks>
internal sealed class PictureView : Control
{
    private const int W = WatchArguments.Width, H = WatchArguments.Height;

    private readonly Counter _counter = new();
    private CompositionCustomVisual? _visual;
    private WatchSettings _settings = new();
    private Watcher? _source;
    private double? _compareAt;

    public WatchSettings Settings
    {
        get => _settings;
        set
        {
            _settings = value;
            Update();
        }
    }

    /// <summary>Gets or sets where pictures come from by themselves, or null for only those given to <see cref="Show"/>.</summary>
    public Watcher? Source
    {
        get => _source;
        set
        {
            _source = value;
            _counter.Clear();
            Update();
            if (value is null)
            {
                _visual?.SendHandlerMessage(new Nothing());
            }
        }
    }

    /// <summary>Gets or sets where the plain picture ends and the cleaned one starts, from 0 to 1, or null to show only one.</summary>
    public double? CompareAt
    {
        get => _compareAt;
        set
        {
            _compareAt = value;
            Update();
        }
    }

    /// <summary>Gets or sets a value indicating whether the area around the picture is black.</summary>
    public bool HasBackground { get; set; } = true;

    /// <summary>Gets where the picture is.</summary>
    public Rect Screen => Place(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, _settings.Size, _settings.HideEdges).To;

    /// <summary>Gets how many pictures were shown.</summary>
    public int Shown => Volatile.Read(ref _counter.Shown);

    /// <summary>Returns the longest time between two drawings of the screen since the last call, in milliseconds.</summary>
    public double LongestGap() => Interlocked.Exchange(ref _counter.Gap, 0);

    /// <summary>Returns the picture being shown as a PNG file in its right shape, or null if there is none.</summary>
    public async Task<byte[]?> TakePngAsync()
    {
        if (_visual is null || Shown == 0)
        {
            return null;
        }

        var wanted = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _visual.SendHandlerMessage(wanted);
        if (await wanted.Task.WaitAsync(TimeSpan.FromSeconds(2)).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null, TaskScheduler.Default) is not { } pixels)
        {
            return null;
        }

        bool hideEdges = _settings.HideEdges;
        return await Task.Run(() => MakePng(pixels, hideEdges));
    }

    /// <summary>Shows a copy of one picture.</summary>
    public void Show(byte[] pixels)
    {
        byte[] copy = PictureQueue.NewBuffer(pixels.Length);
        pixels.CopyTo(copy, 0);
        _visual?.SendHandlerMessage(copy);
    }

    public override void Render(DrawingContext context) => context.FillRectangle(HasBackground ? Brushes.Black : Brushes.Transparent, new Rect(Bounds.Size));

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ElementComposition.GetElementVisual(this)?.Compositor is { } compositor)
        {
            _visual = compositor.CreateCustomVisual(new Painter(_counter));
            ElementComposition.SetElementChildVisual(this, _visual);
            Update();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _visual?.SendHandlerMessage(new Nothing());
        ElementComposition.SetElementChildVisual(this, null);
        _visual = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Update();
    }

    /// <summary>Returns which part of the card's picture to show, and where.</summary>
    /// <param name="area">The window, in its own units.</param>
    /// <param name="scale">How many pixels of the screen one unit has.</param>
    /// <param name="size">The size the user wants.</param>
    /// <param name="hideEdges">Whether to leave out the black edges.</param>
    internal static (Rect From, Rect To) Place(Size area, double scale, PictureSize size, bool hideEdges)
    {
        // The same part that viewing copies keep. A pixel of the card is a little narrower than it is high.
        Rect from = hideEdges ? new Rect(10, 0, 700, 474) : new Rect(0, 0, W, H);
        double width, height;
        if (size is PictureSize.Original or PictureSize.Double)
        {
            double times = (size == PictureSize.Double ? 2 : 1) / scale;
            (width, height) = (from.Width * times, from.Height * times);
        }
        else
        {
            double shape = from.Width * 10 / 11 / from.Height, wide = area.Width / shape;
            height = size == PictureSize.Fill ? Math.Max(area.Height, wide) : Math.Min(area.Height, wide);
            width = height * shape;
        }

        // Starting on a whole pixel keeps exact sizes exact.
        double x = Math.Round((area.Width - width) / 2 * scale) / scale, y = Math.Round((area.Height - height) / 2 * scale) / scale;
        return (from, new Rect(x, y, width, height));
    }

    private static byte[] MakePng(byte[] pixels, bool hideEdges)
    {
        // A picture on a computer has square pixels, so this one gets a little higher.
        (Rect from, _) = Place(new Size(W, H), 1, PictureSize.Original, hideEdges);
        int all = pixels.Length / H / 4;
        using var picture = new SKBitmap(new SKImageInfo(all, H, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(pixels, 0, picture.GetPixels(), pixels.Length);
        using SKImage image = SKImage.FromBitmap(picture);
        using SKSurface surface = SKSurface.Create(new SKImageInfo((int)from.Width, (int)Math.Round(from.Height * 1.1), SKColorType.Bgra8888, SKAlphaType.Opaque));
        Rect part = all > W ? from.Translate(new Vector(W, 0)) : from;
        surface.Canvas.DrawImage(image, part.ToSKRect(), new SKRect(0, 0, (int)from.Width, (int)Math.Round(from.Height * 1.1)), new SKSamplingOptions(SKCubicResampler.CatmullRom));
        using SKImage result = surface.Snapshot();
        using SKData png = result.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private void Update()
    {
        if (_visual is not null)
        {
            _visual.Size = new Vector(Bounds.Width, Bounds.Height);
            _visual.SendHandlerMessage(new Look(_source, _settings, _compareAt, Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1));
        }
    }

    private sealed record Look(Watcher? Source, WatchSettings Settings, double? CompareAt, Size Area, double Scale);

    private sealed record Nothing;

    private sealed class Counter
    {
        public int Shown;
        public double Gap;

        public void Clear()
        {
            Volatile.Write(ref Shown, 0);
            Interlocked.Exchange(ref Gap, 0);
        }
    }

    /// <summary>Lives on the thread that draws the screen.</summary>
    private sealed class Painter(Counter counter) : CompositionCustomVisualHandler
    {
        // A television draws each half of a frame on 240 lines.
        private const int TubeLines = 240;

        private static readonly SKPaint Dark = new() { Color = new SKColor(0, 0, 0, 97), IsAntialias = true };
        private static readonly SKPaint Line = new() { Color = new SKColor(0xF8, 0xF1, 0xE0), IsAntialias = true };

        private Look? _look;
        private byte[]? _pixels;
        private SKImage? _image;
        private PictureQueue? _owner;
        private TimeSpan? _last;

        public override void OnMessage(object message)
        {
            switch (message)
            {
                case Look look:
                    bool starts = look.Source is not null && look.Source != _look?.Source;
                    _look = look;
                    if (starts)
                    {
                        _last = null;
                        RegisterForNextAnimationFrameUpdate();
                    }

                    break;
                case byte[] pixels:
                    Replace(pixels, null);
                    break;
                case TaskCompletionSource<byte[]?> wanted:
                    wanted.TrySetResult(_pixels?.ToArray());
                    return;
                case Nothing:
                    Replace(null, null);
                    break;
            }

            Invalidate();
        }

        public override void OnAnimationFrameUpdate()
        {
            if (_look?.Source is not { } source)
            {
                return;
            }

            if (_last is { } last)
            {
                counter.Gap = Math.Max(counter.Gap, (CompositionNow - last).TotalMilliseconds);
            }

            _last = CompositionNow;
            double heard = source.Sound.Heard();
            if (!double.IsNaN(heard) && source.Pictures.Take(heard - (_look.Settings.PictureDelay / 1000)) is { } pixels)
            {
                Replace(pixels, source.Pictures);
                Invalidate();
            }

            RegisterForNextAnimationFrameUpdate();
        }

        public override void OnRender(ImmediateDrawingContext context)
        {
            if (_image is null || _look is null || context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
            {
                return;
            }

            using ISkiaSharpApiLease lease = feature.Lease();
            SKCanvas canvas = lease.SkCanvas;
            (Rect from, Rect to) = Place(_look.Area, _look.Scale, _look.Settings.Size, _look.Settings.HideEdges);
            bool exact = _look.Settings.Size is PictureSize.Original or PictureSize.Double;
            SKSamplingOptions how = exact ? new SKSamplingOptions(SKFilterMode.Nearest)
                : to.Height * _look.Scale < from.Height ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
                : new SKSamplingOptions(SKCubicResampler.CatmullRom);
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, (float)_look.Area.Width, (float)_look.Area.Height));
            bool isDouble = _image.Width > W;
            canvas.DrawImage(_image, (isDouble ? from.Translate(new Vector(W, 0)) : from).ToSKRect(), to.ToSKRect(), how);
            if (isDouble && _look.CompareAt is { } at)
            {
                float x = (float)(to.X + (to.Width * at));
                canvas.Save();
                canvas.ClipRect(new SKRect((float)to.X, (float)to.Y, x, (float)to.Bottom));
                canvas.DrawImage(_image, from.ToSKRect(), to.ToSKRect(), how);
                canvas.Restore();
                canvas.DrawRect(x - 1, (float)to.Y, 2, (float)to.Height, Line);
                canvas.DrawCircle(x, (float)to.Center.Y, 11, Line);
            }

            double line = to.Height / from.Height * H / TubeLines;
            if (_look.Settings.ScanLines && line * _look.Scale >= 2)
            {
                double top = to.Y - (from.Y * to.Height / from.Height);
                for (int i = 0; i < TubeLines; i++)
                {
                    Rect dark = new Rect(to.X, top + ((i + 0.6) * line), to.Width, line * 0.4).Intersect(to);
                    canvas.DrawRect(dark.ToSKRect(), Dark);
                }
            }

            canvas.Restore();
        }

        private void Replace(byte[]? pixels, PictureQueue? owner)
        {
            _image?.Dispose();
            if (_pixels is not null)
            {
                _owner?.Return(_pixels);
            }

            (_pixels, _owner) = (pixels, owner);

            // Uses the memory where it is. It stays in place, and nothing writes to it until it is returned.
            _image = pixels is null ? null : SKImage.FromPixels(
                new SKImageInfo(pixels.Length / H / 4, H, SKColorType.Bgra8888, SKAlphaType.Opaque), Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0), pixels.Length / H);
            if (pixels is not null)
            {
                Interlocked.Increment(ref counter.Shown);
            }
        }
    }
}
