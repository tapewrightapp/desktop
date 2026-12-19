using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tapewright.App.Demo;

namespace Tapewright.App;

public sealed partial class MainWindow : Window
{
    private readonly CancellationTokenSource _closing = new();
    private int _shown;
    private int _skipped;

    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            Timeline.Problems = Model.Problems;
            _ = Task.Run(() => PlayAsync(_closing.Token));
            _ = RunScreenshotAsync();
        };
        Closed += (_, _) => _closing.Cancel();
    }

    private RecordingViewModel Model => (RecordingViewModel)DataContext!;

    // Frames arrive on their own thread, like the real recorder's. A busy window skips
    // pictures instead of holding the recording up.
    private async Task PlayAsync(CancellationToken stop)
    {
        using var tape = new DemoTape();
        DemoFrame[] frames = [new(), new()];
        var clock = Stopwatch.StartNew();
        Task showing = Task.CompletedTask;
        TimeSpan last = TimeSpan.Zero;
        long due = 0;
        try
        {
            for (int n = 0; ; due++)
            {
                // Counting from the start keeps the average at exactly 29.97 pictures a second.
                TimeSpan wait = TimeSpan.FromSeconds(due * 1001 / 30000.0) - clock.Elapsed;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, stop);
                }

                stop.ThrowIfCancellationRequested();
                if (!showing.IsCompleted)
                {
                    _skipped++;
                    continue;
                }

                DemoFrame frame = frames[n++ % 2];
                TimeSpan now = clock.Elapsed, passed = now - last;
                last = now;
                tape.Render(now.TotalSeconds, frame);
                showing = Dispatcher.UIThread.InvokeAsync(() => Show(frame, passed)).GetTask();
            }
        }
        catch (OperationCanceledException)
        {
            // The window closed.
        }
    }

    private void Show(DemoFrame frame, TimeSpan passed)
    {
        _shown++;
        Picture.Show(frame);
        Scope.Show(frame);
        if (Model.IsRecording)
        {
            Model.Position += passed;
            Timing.Add(Model.Readings.Update(Model.Position, Model.MissingCount));
        }
    }

    // TAPEWRIGHT_SCREENSHOT=file.png saves a picture of the window after a few seconds, then exits.
    private async Task RunScreenshotAsync()
    {
        if (Environment.GetEnvironmentVariable("TAPEWRIGHT_SCREENSHOT") is not { Length: > 0 } path)
        {
            return;
        }

        int seconds = int.TryParse(Environment.GetEnvironmentVariable("TAPEWRIGHT_SCREENSHOT_AFTER"), out int s) ? s : 5;
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        string counts = $"{_shown} frames shown, {_skipped} skipped in {seconds} s";
        using var image = new RenderTargetBitmap(new PixelSize((int)Root.Bounds.Width, (int)Root.Bounds.Height));
        image.Render(Root);
        image.Save(path, PngBitmapEncoderOptions.Default);
        await File.WriteAllTextAsync(path + ".txt", counts);
        Close();
    }
}
