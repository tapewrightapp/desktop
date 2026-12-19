using System.Diagnostics;

namespace Tapewright.Core;

/// <summary>The result of making a master.</summary>
/// <param name="Frames">How many frames the master has.</param>
/// <param name="Bytes">How large it is.</param>
public sealed record Master(long Frames, long Bytes);

/// <summary>Turns a recording into a smaller lossless master, proves that nothing changed, and makes viewing copies.</summary>
public sealed class MasterMaker(string ffmpeg)
{
    /// <summary>Makes <paramref name="master"/>, which appears only once it has passed the check.</summary>
    /// <param name="recording">The recording. It is only read.</param>
    /// <param name="master">The file to make. It must not exist yet.</param>
    /// <param name="length">Where to stop, or null to keep everything.</param>
    /// <param name="progress">Told the step and how much of the tape it has done.</param>
    /// <param name="cancel">Stops the work and removes what was made so far.</param>
    /// <exception cref="InvalidDataException">The master does not match, or ffmpeg reported a problem.</exception>
    public async Task<Master> MakeAsync(
        string recording, string master, TimeSpan? length, Action<string, TimeSpan>? progress = null, CancellationToken cancel = default)
    {
        if (!File.Exists(recording))
        {
            throw new FileNotFoundException("The recording was not found.", recording);
        }

        if (File.Exists(master))
        {
            throw new IOException($"{master} already exists. Nothing was changed.");
        }

        string work = Directory.CreateDirectory(master + ".making").FullName;
        try
        {
            string At(string name) => Path.Combine(work, name);
            string made = At("master.mkv");
            await RunAsync(FfmpegMasterArguments.Make(recording, length, made, At("before.txt"), At("before-sound.txt")), "Making the master", progress, cancel);
            await RunAsync(FfmpegMasterArguments.Check(made, At("after.txt"), At("after-sound.txt")), "Checking the master", progress, cancel);

            long frames = Compare(At("before.txt"), At("after.txt"));
            if (Compare(At("before-sound.txt"), At("after-sound.txt")) != 1)
            {
                throw new InvalidDataException("The recording should have exactly one sound track.");
            }

            File.Move(made, master);
            return new Master(frames, new FileInfo(master).Length);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>Makes a movie's viewing copy, which appears only once it is complete.</summary>
    /// <param name="master">The master. It is only read.</param>
    /// <param name="copy">The MP4 file to make. It must not exist yet.</param>
    /// <param name="from">Where the copy starts on the tape.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="movie">Where the movie starts, if the copy keeps the previews before it.</param>
    /// <param name="useNvidia">Uses an NVIDIA graphics card for the video.</param>
    /// <param name="progress">Told the step and how much of the copy is done.</param>
    /// <param name="cancel">Stops the work and removes what was made so far.</param>
    /// <exception cref="InvalidDataException">ffmpeg reported a problem.</exception>
    public async Task MakePlexCopyAsync(
        string master, string copy, TimeSpan from, TimeSpan to, TimeSpan? movie, bool useNvidia, Action<string, TimeSpan>? progress = null, CancellationToken cancel = default)
    {
        if (File.Exists(copy))
        {
            throw new IOException($"{copy} already exists. Nothing was changed.");
        }

        string work = Directory.CreateDirectory(copy + ".making").FullName;
        try
        {
            string made = Path.Combine(work, "copy.mp4");
            string? chapters = null;
            if (movie is { } start)
            {
                chapters = Path.Combine(work, "chapters.txt");
                await File.WriteAllTextAsync(chapters, FfmpegPlexArguments.PreviewChapters(from, start, to), cancel);
            }

            await RunAsync(FfmpegPlexArguments.Build(master, made, from, to, useNvidia, chapters), "Plex copy", progress, cancel);
            File.Move(made, copy);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>Compares two lists of fingerprints and returns how many there are.</summary>
    internal static long Compare(string before, string after)
    {
        // Lines starting with # describe the file. The rest are time and fingerprint.
        static IEnumerable<string> Read(string path) => File.ReadLines(path).Where(l => !l.StartsWith('#'));

        long count = 0;
        using IEnumerator<string> made = Read(after).GetEnumerator();
        foreach (string expected in Read(before))
        {
            if (!made.MoveNext() || made.Current != expected)
            {
                throw new InvalidDataException($"The master differs from the recording, starting at item {count + 1}.");
            }

            count++;
        }

        return !made.MoveNext() && count > 0
            ? count
            : throw new InvalidDataException("The master and the recording have different lengths.");
    }

    private async Task RunAsync(IReadOnlyList<string> arguments, string step, Action<string, TimeSpan>? progress, CancellationToken cancel)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(ffmpeg, arguments)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        process.Start();
        process.StandardInput.Close();
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal; // A recording may be running.
            Task<string> problems = process.StandardError.ReadToEndAsync(cancel);
            while (await process.StandardOutput.ReadLineAsync(cancel) is { } line)
            {
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && long.TryParse(line.AsSpan(12), out long done))
                {
                    progress?.Invoke(step, TimeSpan.FromMicroseconds(done));
                }
            }

            await process.WaitForExitAsync(cancel);
            string problem = (await problems).Trim();
            if (process.ExitCode != 0 || problem.Length > 0)
            {
                throw new InvalidDataException($"{step} failed. {problem}");
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }
}
