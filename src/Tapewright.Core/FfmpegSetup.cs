using System.IO.Compression;
using System.Security.Cryptography;

namespace Tapewright.Core;

/// <summary>One exact version of FFmpeg that Tapewright has been tested with.</summary>
/// <param name="Address">Where its publisher keeps it.</param>
/// <param name="Sha256">The checksum of that file. Anything else is refused.</param>
/// <param name="Megabytes">How much there is to download.</param>
/// <param name="HasLibraries">Whether the program needs the libraries that come beside it.</param>
public sealed record FfmpegPackage(Uri Address, string Sha256, int Megabytes, bool HasLibraries = false)
{
    /// <summary>
    /// Gets the same version with more codecs, such as SVT-AV1. It is also smaller, because its parts share libraries.
    /// </summary>
    public static FfmpegPackage MoreCodecs { get; } = new(
        new Uri("https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-full_build-shared.zip"),
        "d010a19b78d5eae62dca8d4c7f195acd56dae8ed6fb85f72821edd9437da2898",
        105,
        HasLibraries: true);

    public static FfmpegPackage Tested { get; } = new(
        new Uri("https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip"),
        "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd",
        119);
}

/// <summary>Finds FFmpeg, or gets it once the user has agreed.</summary>
/// <param name="folder">Where Tapewright keeps its own copy.</param>
public sealed class FfmpegSetup(string folder)
{
    private readonly string _own = Path.Combine(folder, "ffmpeg.exe");
    private readonly string _more = Path.Combine(folder, "more", "ffmpeg.exe");
    private readonly string _choice = Path.Combine(folder, "chosen.txt");

    /// <summary>Returns the program to use, or null if there is none.</summary>
    /// <remarks>
    /// A copy named in TAPEWRIGHT_FFMPEG wins, then the one the user chose, Tapewright's own with more codecs or without, and the one in
    /// the project folder for developers. Whatever else Windows can find may be far too old.
    /// </remarks>
    public string? Find()
    {
        if (Environment.GetEnvironmentVariable("TAPEWRIGHT_FFMPEG") is { Length: > 0 } named)
        {
            return named;
        }

        if (File.Exists(_choice) && File.ReadAllText(_choice) is var chosen && File.Exists(chosen))
        {
            return chosen;
        }

        return File.Exists(_more) ? _more : File.Exists(_own) ? _own : InProject();
    }

    /// <summary>Remembers a copy the user already has.</summary>
    public void Choose(string program)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(_choice, program);
    }

    /// <summary>Downloads a package, checks it, and keeps the program and its licence.</summary>
    /// <param name="http">Used to download it.</param>
    /// <param name="package">What to download.</param>
    /// <param name="progress">Told how much is done, from 0 to 1.</param>
    /// <param name="cancel">Stops downloading.</param>
    /// <exception cref="InvalidDataException">The file is not the expected one. Nothing from it was kept or run.</exception>
    public async Task InstallAsync(HttpClient http, FfmpegPackage package, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(package);

        Directory.CreateDirectory(folder);
        string download = Path.Combine(folder, "download.zip");
        try
        {
            using (HttpResponseMessage answer = await http.GetAsync(package.Address, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                answer.EnsureSuccessStatusCode();
                double length = answer.Content.Headers.ContentLength ?? package.Megabytes * 1e6;
                await using Stream from = await answer.Content.ReadAsStreamAsync(cancel);
                await using FileStream to = File.Create(download);
                byte[] buffer = new byte[1 << 17];
                for (int read; (read = await from.ReadAsync(buffer, cancel)) > 0;)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), cancel);
                    progress?.Report(Math.Min(1, to.Length / length));
                }
            }

            await using (FileStream file = File.OpenRead(download))
            {
                if (!Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancel)).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("The download was damaged or is not the expected file, so it was thrown away.");
                }
            }

            using ZipArchive zip = ZipFile.OpenRead(download);
            ZipArchiveEntry program = zip.Entries.FirstOrDefault(e => e.Name == "ffmpeg.exe")
                ?? throw new InvalidDataException("The download does not contain FFmpeg.");
            string target = Path.GetDirectoryName(package.HasLibraries ? _more : _own)!;
            Directory.CreateDirectory(target);
            zip.Entries.FirstOrDefault(e => e.Name == "LICENSE")?.ExtractToFile(Path.Combine(target, "LICENSE"), overwrite: true);
            foreach (ZipArchiveEntry library in zip.Entries.Where(e => package.HasLibraries && e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                library.ExtractToFile(Path.Combine(target, library.Name), overwrite: true);
            }

            // The program comes last, because it is what Find looks for.
            string own = Path.Combine(target, "ffmpeg.exe");
            program.ExtractToFile(own + ".new", overwrite: true);
            File.Move(own + ".new", own, overwrite: true);
            if (package.HasLibraries)
            {
                File.Delete(_choice); // Whoever asks for more codecs wants to use them.
            }
        }
        finally
        {
            File.Delete(download);
        }
    }

    private static string? InProject()
    {
        for (DirectoryInfo? parent = new(AppContext.BaseDirectory); parent is not null; parent = parent.Parent)
        {
            string local = Path.Combine(parent.FullName, ".local");
            if (File.Exists(Path.Combine(parent.FullName, "Tapewright.slnx")) && Directory.Exists(local))
            {
                return Directory.EnumerateFiles(local, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault();
            }
        }

        return null;
    }
}
