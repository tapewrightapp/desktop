using System.Diagnostics;

namespace Tapewright.Core.Conversion;

/// <summary>Thrown when ffmpeg locked up each time it was tried.</summary>
public sealed class FrozenException(string message) : IOException(message);

/// <summary>Writes input to ffmpeg.</summary>
/// <param name="to">Where to write it.</param>
/// <param name="waiting">Told when there is nothing to write yet, so that nobody thinks ffmpeg froze.</param>
/// <param name="cancel">Stops writing.</param>
public delegate Task Feeder(Stream to, Action<bool> waiting, CancellationToken cancel);

/// <summary>Runs ffmpeg quietly in the background, always giving way to a recording.</summary>
public sealed class Ffmpeg(string program, Action<string>? say = null)
{
    /// <summary>How often a command that freezes is tried.</summary>
    public const int MostTries = 3;

    private const long MostMicroseconds = 7L * 24 * 60 * 60 * 1_000_000; // A week.

    private static readonly TimeSpan Frozen = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The start of every command: says nothing but problems, and reports progress. It may replace files, so
    /// commands must only write to a work folder.
    /// </summary>
    public static IReadOnlyList<string> Quiet { get; } =
        ["-hide_banner", "-nostats", "-loglevel", "error", "-progress", "pipe:1", "-y"];

    /// <summary>Runs one command, and starts it again if it freezes, which some versions of ffmpeg can do.</summary>
    /// <param name="step">What it does, for error messages.</param>
    /// <param name="arguments">The command, after <see cref="Quiet"/>.</param>
    /// <param name="progress">Told how much of the tape is done.</param>
    /// <param name="follow">A file to send to standard input while it is still being written.</param>
    /// <param name="idle">Uses only what nothing else needs, for while a tape is recording.</param>
    /// <param name="tries">How often to try it. Use 1 if other steps read its output while it is made.</param>
    /// <param name="feed">Writes the input to the command, instead of <paramref name="follow"/>.</param>
    /// <param name="cancel">Stops the command.</param>
    /// <exception cref="InvalidDataException">ffmpeg reported a problem.</exception>
    public async Task RunAsync(
        string step,
        IEnumerable<string> arguments,
        Action<TimeSpan>? progress = null,
        string? follow = null,
        bool idle = false,
        int tries = MostTries,
        Feeder? feed = null,
        CancellationToken cancel = default)
    {
        Feeder? feeder = feed is not null ? feed
            : follow is not null ? (to, waiting, stop) => GrowingFile.CopyToAsync(follow, to, waiting, stop)
            : null;
        string[] command = [.. arguments];
        for (int attempt = 1; !await TryAsync(step, command, progress, feeder, idle, cancel); attempt++)
        {
            if (attempt == tries)
            {
                throw new FrozenException($"{step} failed. ffmpeg stopped responding.");
            }

            say?.Invoke($"{step}: ffmpeg stopped responding, so it is being started again.");
        }
    }

    /// <summary>Returns whether this ffmpeg has an encoder. Builds differ.</summary>
    public async Task<bool> HasEncoderAsync(string encoder, CancellationToken cancel = default)
    {
        using Process asking = Process.Start(new ProcessStartInfo(program, ["-hide_banner", "-encoders"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        }) ?? throw new InvalidOperationException("ffmpeg did not start.");
        _ = asking.StandardError.ReadToEndAsync(cancel);
        string all = await asking.StandardOutput.ReadToEndAsync(cancel);
        await asking.WaitForExitAsync(cancel);
        return all.Contains($" {encoder} ", StringComparison.Ordinal);
    }

    // Returns false if ffmpeg froze.
    private async Task<bool> TryAsync(
        string step, string[] arguments, Action<TimeSpan>? progress, Feeder? feeder, bool idle, CancellationToken cancel)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(program, Quiet.Concat(arguments))
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        process.StartInfo.Environment["SVT_LOG"] = "1"; // This encoder would otherwise chat, and all it says counts as a problem.
        process.Start();
        using var feeding = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        bool waiting = false, froze = false;
        try
        {
            process.PriorityClass = idle ? ProcessPriorityClass.Idle : ProcessPriorityClass.BelowNormal;
            Task feed = FeedAsync(process, feeder, w => Volatile.Write(ref waiting, w), feeding.Token);
            Task watch = WatchAsync();
            Task<string> problems = process.StandardError.ReadToEndAsync(cancel);
            while (await process.StandardOutput.ReadLineAsync(cancel) is { } line)
            {
                // Until the first frame is out, ffmpeg can report a time far beyond any tape.
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && long.TryParse(line.AsSpan(12), out long done) && done < MostMicroseconds)
                {
                    progress?.Invoke(TimeSpan.FromMicroseconds(Math.Max(0, done)));
                }
            }

            await process.WaitForExitAsync(cancel);
            await feeding.CancelAsync();
            await feed;
            await watch;
            if (froze)
            {
                return false;
            }

            // A recording cut short by a crash or a power cut lacks its ending. Everything before it is fine.
            string[] lines = (await problems).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            string problem = string.Join('\n', lines.Where(l => !l.EndsWith("File ended prematurely", StringComparison.Ordinal)).Take(5)); // The rest repeats.
            if (problem.Length == 0 && lines.Length > 0)
            {
                say?.Invoke($"{step}: the file was cut short, and everything up to there was used.");
            }

            if (process.ExitCode != 0 || problem.Length > 0)
            {
                if (Explain(problem) is { } plain)
                {
                    say?.Invoke($"{step} failed. {problem}");
                    throw new InvalidDataException(plain);
                }

                throw new InvalidDataException($"{step} failed. {(problem.Length > 0 ? problem : $"ffmpeg ended with code 0x{process.ExitCode:X}.")}");
            }

            return true;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }

        // A working ffmpeg always uses some processor time. One that has locked up uses none at all.
        async Task WatchAsync()
        {
            TimeSpan used = TimeSpan.Zero;
            var still = Stopwatch.StartNew();
            while (!feeding.IsCancellationRequested)
            {
                await Task.Delay(1000, feeding.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                try
                {
                    process.Refresh();
                    TimeSpan now = process.TotalProcessorTime;
                    if (now != used || Volatile.Read(ref waiting))
                    {
                        used = now;
                        still.Restart();
                    }
                    else if (still.Elapsed > Frozen)
                    {
                        froze = true;
                        process.Kill();
                        return;
                    }
                }
                catch (InvalidOperationException)
                {
                    return; // It has just finished.
                }
            }
        }
    }

    /// <summary>Returns what a common problem means, or null if it is not one of those.</summary>
    internal static string? Explain(string problem) =>
        problem.Contains("matches no streams", StringComparison.Ordinal) ? "This file does not have both video and audio, so it cannot be converted."
        : problem.Contains("Invalid data found when processing input", StringComparison.Ordinal) || problem.Contains("moov atom not found", StringComparison.Ordinal)
            ? "This file cannot be read. It is damaged, or not a recording."
        : problem.Contains("No space left on device", StringComparison.Ordinal) ? "The disk is full. Make room, and then try again."
        : null;

    private static async Task FeedAsync(Process process, Feeder? feeder, Action<bool> waiting, CancellationToken cancel)
    {
        try
        {
            if (feeder is not null)
            {
                await feeder(process.StandardInput.BaseStream, waiting, cancel);
            }

            process.StandardInput.Close();
        }
        catch (Exception problem) when (problem is IOException or OperationCanceledException)
        {
            // ffmpeg ended first. Its exit code says whether that was a problem.
        }
    }
}
