using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Tapewright.Core;

/// <summary>A copy of FFmpeg on this computer, and whether Tapewright can use it.</summary>
/// <param name="Program">Where it is.</param>
/// <param name="Name">Its version, as it calls itself.</param>
/// <param name="Codecs">The version of its codec library, which also tells development builds apart.</param>
/// <param name="Missing">What Tapewright needs but it does not have.</param>
/// <param name="Encoders">Every encoder it has.</param>
public sealed partial record InstalledFfmpeg(string Program, string Name, Version Codecs, IReadOnlyList<string> Missing, IReadOnlySet<string> Encoders)
{
    // FFmpeg 5.1, the first one with -fps_mode.
    private static readonly Version Oldest = new(59, 37);
    private static readonly string[] Needed = ["ffv1", "utvideo", "flac", "aac", "libx264"];
    private static readonly string[] Filters = ["bwdif", "hqdn3d", "fieldmatch", "decimate", "idet", "aresample"];
    private static readonly (string Encoder, string Name)[] Useful =
    [
        ("libsvtav1", "fast AV1 (SVT-AV1)"), ("libx265", "H.265 on the processor (x265)"), ("libopus", "Opus"), ("hevc_nvenc", "H.265 on NVIDIA cards"),
        ("av1_nvenc", "AV1 on NVIDIA cards"), ("h264_nvenc", "H.264 on NVIDIA cards"),
    ];

    /// <summary>Gets a value indicating whether Tapewright can work with it.</summary>
    public bool IsUsable => Codecs >= Oldest && Missing.Count == 0;

    /// <summary>Gets a value indicating whether it is older than any version that works.</summary>
    public bool IsTooOld => Codecs < Oldest;

    /// <summary>Gets what Tapewright could also use but this copy does not have, in words.</summary>
    public IEnumerable<string> Lacks => Useful.Where(u => !Has(u.Encoder)).Select(u => u.Name);

    /// <summary>Returns whether it has at least one of these encoders. They are written as "one|other".</summary>
    public bool Has(string encoders) => encoders.Split('|').Any(Encoders.Contains);

    /// <summary>Returns the best usable copy: the one with the most useful encoders, and of those the newest.</summary>
    public static InstalledFfmpeg? Best(IEnumerable<InstalledFfmpeg> copies) =>
        copies.Where(c => c.IsUsable).OrderBy(c => c.Lacks.Count()).ThenByDescending(c => c.Codecs).FirstOrDefault();

    /// <summary>Asks every copy that can be found what it can do.</summary>
    public static async Task<IReadOnlyList<InstalledFfmpeg>> FindAllAsync(CancellationToken cancel = default)
    {
        string[] programs = await Task.Run(() => Search(Folders()), cancel);
        return [.. (await Task.WhenAll(programs.Select(p => CheckAsync(p, cancel)))).OfType<InstalledFfmpeg>()];
    }

    /// <summary>Asks one copy what it can do. Returns null if it is not a working FFmpeg.</summary>
    public static async Task<InstalledFfmpeg?> CheckAsync(string program, CancellationToken cancel = default)
    {
        string?[] answers = await Task.WhenAll(
            AskAsync(program, "-version", cancel), AskAsync(program, "-encoders", cancel), AskAsync(program, "-filters", cancel), AskAsync(program, "-devices", cancel));
        return answers is [{ } version, { } encoders, { } filters, { } devices] ? Read(program, version, encoders, filters, devices) : null;
    }

    internal static InstalledFfmpeg? Read(string program, string version, string encoders, string filters, string devices)
    {
        Match name = VersionLine().Match(version), codecs = CodecLine().Match(version);
        if (!name.Success || !codecs.Success)
        {
            return null;
        }

        HashSet<string> has = [.. Names(encoders)], can = [.. Names(filters)];
        return new InstalledFfmpeg(
            program,
            name.Groups[1].Value,
            new Version(int.Parse(codecs.Groups[1].ValueSpan), int.Parse(codecs.Groups[2].ValueSpan)),
            [.. Needed.Where(e => !has.Contains(e)), .. Filters.Where(f => !can.Contains(f)), .. Names(devices).Contains("dshow") ? [] : new[] { "dshow" }],
            has);
    }

    /// <summary>Returns each ffmpeg.exe in these folders once.</summary>
    internal static string[] Search(IEnumerable<(string Folder, int Depth)> folders)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string folder, int depth) in folders)
        {
            try
            {
                // Only whole paths. One like "." would mean a different folder each time.
                if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
                {
                    continue;
                }

                var options = new EnumerationOptions { RecurseSubdirectories = depth > 0, MaxRecursionDepth = depth, IgnoreInaccessible = true };
                foreach (string file in Directory.EnumerateFiles(folder, "ffmpeg.exe", options))
                {
                    found.Add(File.ResolveLinkTarget(file, returnFinalTarget: true)?.FullName ?? Path.GetFullPath(file));
                }
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A folder that cannot be read has nothing for us.
            }
        }

        return [.. found];
    }

    // Where Windows looks for programs, and where WinGet, Scoop, Chocolatey and people by hand put FFmpeg.
    private static IEnumerable<(string Folder, int Depth)> Folders()
    {
        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return (folder.Trim('"'), 0);
        }

        string system = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return (Path.Combine(system, "Tools"), 0);
        yield return (Path.Combine(user, "scoop", "apps", "ffmpeg", "current"), 2);
        yield return (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "lib", "ffmpeg"), 4);
        foreach ((string parent, int depth) in new[]
        {
            (system, 2), (Path.Combine(system, "Tools"), 2), (programs, 2),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages"), 3),
            (Path.Combine(programs, "WinGet", "Packages"), 3),
        })
        {
            foreach (string folder in Named(parent))
            {
                yield return (folder, depth);
            }
        }
    }

    private static string[] Named(string parent)
    {
        try
        {
            return Directory.Exists(parent) ? Directory.GetDirectories(parent, "*ffmpeg*") : [];
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // Each line starts with flags, and then has the name.
    private static IEnumerable<string> Names(string list) =>
        list.Split('\n').Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(words => words.Length > 1).Select(words => words[1]);

    private static async Task<string?> AskAsync(string program, string question, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using Process asking = Process.Start(new ProcessStartInfo(program, ["-hide_banner", question])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            })!;
            try
            {
                _ = asking.StandardError.ReadToEndAsync(limit.Token);
                string answer = await asking.StandardOutput.ReadToEndAsync(limit.Token);
                await asking.WaitForExitAsync(limit.Token);
                return asking.ExitCode == 0 ? answer : null;
            }
            catch (OperationCanceledException)
            {
                asking.Kill();
                cancel.ThrowIfCancellationRequested();
                return null;
            }
        }
        catch (Exception problem) when (problem is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^ffmpeg version (\S+)", RegexOptions.Multiline)]
    private static partial Regex VersionLine();

    [GeneratedRegex(@"^libavcodec\s+(\d+)\.\s*(\d+)\.", RegexOptions.Multiline)]
    private static partial Regex CodecLine();
}
