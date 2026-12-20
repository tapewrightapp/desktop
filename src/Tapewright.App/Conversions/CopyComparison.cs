using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.App.Live;
using Tapewright.Core.Conversion;

namespace Tapewright.App.Conversions;

/// <summary>A copy that can be compared with the tape.</summary>
public sealed record ComparedCopy(string Path, TimeSpan Start)
{
    public override string ToString() => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>Shows the same moment before and after it was cleaned up.</summary>
public sealed partial class CopyComparison : ObservableObject, IDisposable
{
    // One film frame lasts up to three fields. A few more allow for a copy's timing.
    private const int Fields = 10, GridWidth = 64, GridHeight = 48;

    private readonly string _tape;
    private readonly CropArea? _crop;
    private readonly CancellationTokenSource _closed = new();
    private int _shown;

    /// <param name="tape">The recording or master.</param>
    /// <param name="copies">The finished copies.</param>
    /// <param name="first">Where the movie starts on the tape.</param>
    /// <param name="last">Where the tape's picture ends.</param>
    /// <param name="crop">What the copies show of the picture, if it is not the usual part.</param>
    public CopyComparison(string tape, IReadOnlyList<ComparedCopy> copies, TimeSpan first, TimeSpan last, CropArea? crop = null)
    {
        _crop = crop;
        (_tape, Copies, First, Last) = (tape, copies, first.TotalSeconds, last.TotalSeconds - 1);
        Copy = copies[^1];
        Position = First + ((Last - First) / 4);
    }

    public IReadOnlyList<ComparedCopy> Copies { get; }

    public double First { get; }

    public double Last { get; }

    [ObservableProperty]
    public partial ComparedCopy Copy { get; set; }

    /// <summary>Gets or sets the moment on the tape, in seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Time))]
    public partial double Position { get; set; }

    public string Time => StartPicker.Write(TimeSpan.FromSeconds(Position));

    [ObservableProperty]
    public partial Bitmap? Before { get; set; }

    [ObservableProperty]
    public partial Bitmap? After { get; set; }

    [ObservableProperty]
    public partial bool IsReading { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>Gets or sets how much closer to look.</summary>
    [ObservableProperty]
    public partial double Zoom { get; set; } = 1;

    public void Dispose() => _closed.Cancel();

    /// <summary>Returns which of some pictures is most like another, comparing only brightness.</summary>
    internal static int MostAlike(IReadOnlyList<byte[]> pictures, byte[] wanted) =>
        Enumerable.Range(0, pictures.Count).MinBy(i => pictures[i].Zip(wanted).Sum(p => Math.Abs(p.First - p.Second)));

    /// <summary>Returns the part of the tape's picture that a copy of this size shows.</summary>
    internal static PixelRect PartOfTape(PixelSize copy, CropArea? crop = null)
    {
        int times = copy.Width > 720 ? 2 : 1, width = copy.Width / times, height = copy.Height / times;
        crop ??= width == 700 ? new(10, 0, 700, 474) : new(0, 0, 720, 480);
        return new PixelRect(crop.Left + ((crop.Width - width) / 2), crop.Top + ((crop.Height - height) / 2), width, height);
    }

    partial void OnCopyChanged(ComparedCopy value) => _ = ShowAsync();

    partial void OnPositionChanged(double value) => _ = ShowAsync();

    [RelayCommand]
    private void Move(string seconds) => Position = Math.Clamp(Position + double.Parse(seconds, CultureInfo.InvariantCulture), First, Last);

    [RelayCommand]
    private void Look(string zoom) => Zoom = double.Parse(zoom, CultureInfo.InvariantCulture);

    private async Task ShowAsync()
    {
        int turn = ++_shown;
        await Task.Delay(200); // While the slider moves, only the last place matters.
        if (turn != _shown || _closed.IsCancellationRequested)
        {
            return;
        }

        IsReading = true;
        (ComparedCopy copy, double at) = (Copy, Math.Max(Position, Copy.Start.TotalSeconds));
        (Bitmap Before, Bitmap After)? found = await Task.Run(() => ReadAsync(copy, at));
        if (turn == _shown)
        {
            IsReading = false;
            Problem = found is null ? "These frames could not be read." : null;
            if (found is { } pictures)
            {
                (Before, After) = pictures;
            }
        }
    }

    private async Task<(Bitmap Before, Bitmap After)?> ReadAsync(ComparedCopy copy, double at)
    {
        if (RecorderLauncher.Ffmpeg.Find() is not { } ffmpeg)
        {
            return null;
        }

        string N(double seconds) => Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture);
        byte[]? file = await TapePictures.GrabAsync(
            ffmpeg,
            ["-ss", N(at - copy.Start.TotalSeconds), "-i", copy.Path, "-map", "0:v:0", "-frames:v", "1", "-c:v", "png", "-f", "image2pipe", "pipe:1"],
            _closed.Token);
        if (file is not { Length: > 0 })
        {
            return null;
        }

        var after = new Bitmap(new MemoryStream(file));
        PixelRect part = PartOfTape(after.PixelSize, _crop);
        int size = part.Width * part.Height * 4;
        byte[]? fields = await TapePictures.GrabAsync(
            ffmpeg,
            [
                "-ss", N(at - 0.09), "-i", _tape, "-map", "0:v:0",
                "-vf", $"setfield=tff,bwdif=mode=send_field:parity=tff,crop={part.Width}:{part.Height}:{part.X}:{part.Y},scale=in_color_matrix=smpte170m:in_range=tv:flags=accurate_rnd+full_chroma_int,format=bgra",
                "-frames:v", $"{Fields}", "-f", "rawvideo", "pipe:1",
            ],
            _closed.Token);
        if (fields is null || fields.Length < size)
        {
            return null;
        }

        byte[][] pictures = [.. fields.Chunk(size).Where(f => f.Length == size)];
        int best = MostAlike([.. pictures.Select(p => Grid(p, part.Width, part.Height))], Grid(Pixels(after), after.PixelSize.Width, after.PixelSize.Height));
        var before = new Controls.PixelSurface(part.Width, part.Height);
        before.Write(pictures[best]);
        return (before.Bitmap, after);
    }

    private static unsafe byte[] Pixels(Bitmap picture)
    {
        using var copy = new WriteableBitmap(picture.PixelSize, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using ILockedFramebuffer buffer = copy.Lock();
        picture.CopyPixels(new PixelRect(picture.PixelSize), buffer.Address, buffer.RowBytes * picture.PixelSize.Height, buffer.RowBytes);
        byte[] pixels = new byte[picture.PixelSize.Width * picture.PixelSize.Height * 4];
        for (int y = 0; y < picture.PixelSize.Height; y++)
        {
            new ReadOnlySpan<byte>((byte*)buffer.Address + (y * buffer.RowBytes), picture.PixelSize.Width * 4).CopyTo(pixels.AsSpan(y * picture.PixelSize.Width * 4));
        }

        return pixels;
    }

    private static byte[] Grid(byte[] pixels, int width, int height)
    {
        byte[] grid = new byte[GridWidth * GridHeight];
        for (int y = 0; y < GridHeight; y++)
        {
            for (int x = 0; x < GridWidth; x++)
            {
                int i = ((((2 * y) + 1) * height / (2 * GridHeight) * width) + (((2 * x) + 1) * width / (2 * GridWidth))) * 4;
                grid[(y * GridWidth) + x] = (byte)(((pixels[i] * 29) + (pixels[i + 1] * 150) + (pixels[i + 2] * 77)) >> 8);
            }
        }

        return grid;
    }
}
