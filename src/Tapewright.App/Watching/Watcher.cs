using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Tapewright.App.Live;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Shows what the card sends, without recording it.</summary>
internal sealed partial class Watcher : IAsyncDisposable
{
    private const uint KeepGoing = 0x80000000, System = 1, Display = 2;

    private readonly Process _ffmpeg;
    private readonly IDisposable? _card;
    private readonly NamedPipeServerStream _soundPipe;
    private readonly CancellationTokenSource _closing = new();
    private readonly SoundRing _ring = new();
    private readonly Task _reading;
    private double _left, _right;

    /// <param name="input">The card, or a simulated tape.</param>
    /// <param name="isCard">Whether the input is the real card, which only one program can use.</param>
    /// <param name="originalLines">Whether to show the tape's own lines instead of 59.94 whole pictures.</param>
    /// <exception cref="InvalidOperationException">FFmpeg is missing, or the card is in use.</exception>
    public Watcher(IReadOnlyList<string> input, bool isCard, bool originalLines)
    {
        string program = RecorderLauncher.Ffmpeg.Find() ?? throw new InvalidOperationException("FFmpeg is missing. Set it up below first.");
        _card = isCard ? TakeCard() : null;
        string pipe = $"tapewright-watch-{Guid.NewGuid():N}";
        Pictures = new PictureQueue(WatchArguments.PicturesPerSecond(originalLines));
        _soundPipe = new NamedPipeServerStream(
            pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 1 << 16, 1 << 16);
        _ffmpeg = new Process
        {
            StartInfo = new ProcessStartInfo(program, WatchArguments.Build(input, originalLines, @"\\.\pipe\" + pipe))
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        try
        {
            _ffmpeg.Start();
            _ffmpeg.PriorityClass = ProcessPriorityClass.High;
        }
        catch
        {
            _soundPipe.Dispose();
            _card?.Dispose();
            throw;
        }

        Sound = new Speakers(_ring, () => Pictures.Arrived);
        _ = SetThreadExecutionState(KeepGoing | System | Display);
        _reading = Task.WhenAll(
            Task.Factory.StartNew(ReadPictures, TaskCreationOptions.LongRunning), Task.Run(ReadSoundAsync), Task.Run(ReadProblemsAsync));
    }

    public PictureQueue Pictures { get; }

    public Speakers Sound { get; }

    /// <summary>Gets what ffmpeg said went wrong, if anything.</summary>
    public string? Problem { get; private set; }

    /// <summary>Gets a value indicating whether nothing more will come.</summary>
    public bool HasEnded => _reading.IsCompleted;

    /// <summary>Returns the loudest moment on each side since the last call, from 0 to 1.</summary>
    public (double Left, double Right) Levels()
    {
        (double left, double right) = (_left, _right);
        (_left, _right) = (0, 0);
        return (left, right);
    }

    public async ValueTask DisposeAsync()
    {
        _ = SetThreadExecutionState(KeepGoing);
        await _closing.CancelAsync();
        try
        {
            // Lets go of the card properly. It can refuse to open again after being cut off.
            await _ffmpeg.StandardInput.WriteAsync('q');
            await _ffmpeg.StandardInput.FlushAsync();
        }
        catch (Exception problem) when (problem is IOException or InvalidOperationException)
        {
            // It has already ended.
        }

        using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
        {
            try
            {
                await _ffmpeg.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                _ffmpeg.Kill();
            }
        }

        await _reading;
        Sound.Dispose();
        await _soundPipe.DisposeAsync();
        _ffmpeg.Dispose();
        _card?.Dispose();
        _closing.Dispose();
    }

    // A recording that has just ended needs a moment to let go.
    private static IDisposable TakeCard()
    {
        for (int i = 0; i < 60; i++)
        {
            if (CaptureCard.Take() is { } card)
            {
                return card;
            }

            Thread.Sleep(250);
        }

        throw new InvalidOperationException("The capture card is already in use by Tapewright.");
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);

    // Never waits for the screen: a full pipe would hold up the card.
    private void ReadPictures()
    {
        Stream from = _ffmpeg.StandardOutput.BaseStream;
        while (true)
        {
            byte[] pixels = Pictures.Rent(WatchArguments.PictureBytes);
            if (from.ReadAtLeast(pixels, pixels.Length, throwOnEndOfStream: false) < pixels.Length)
            {
                return;
            }

            Pictures.Add(pixels);
        }
    }

    private async Task ReadSoundAsync()
    {
        try
        {
            await _soundPipe.WaitForConnectionAsync(_closing.Token);
            byte[] block = new byte[WatchArguments.SampleRate / 100 * 4];
            while (await _soundPipe.ReadAtLeastAsync(block, block.Length, throwOnEndOfStream: false) == block.Length)
            {
                ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(block);
                int left = 0, right = 0;
                for (int i = 0; i < samples.Length; i += 2)
                {
                    left = Math.Max(left, Math.Abs((int)samples[i]));
                    right = Math.Max(right, Math.Abs((int)samples[i + 1]));
                }

                (_left, _right) = (Math.Max(_left, left / 32768.0), Math.Max(_right, right / 32768.0));
                _ring.Write(samples);
            }
        }
        catch (Exception problem) when (problem is IOException or OperationCanceledException)
        {
            // The card was let go.
        }
    }

    private async Task ReadProblemsAsync()
    {
        while (await _ffmpeg.StandardError.ReadLineAsync() is { } line)
        {
            Problem ??= line;
        }
    }
}
