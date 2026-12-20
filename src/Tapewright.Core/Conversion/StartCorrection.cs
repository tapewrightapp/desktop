using System.Globalization;

namespace Tapewright.Core.Conversion;

/// <summary>Moves where the movie starts in finished copies, without encoding anything again.</summary>
/// <param name="ffmpeg">Runs the commands.</param>
/// <param name="work">A folder for unfinished files.</param>
/// <param name="cancel">Stops it. The old copies stay until every new one has passed its check.</param>
internal sealed class StartCorrection(Ffmpeg ffmpeg, string work, CancellationToken cancel)
{
    /// <summary>A copy to make.</summary>
    /// <param name="Path">Where it goes.</param>
    /// <param name="Source">A finished copy that holds everything it needs.</param>
    /// <param name="OnlyMovie">Whether it starts with the movie. If not, only its chapter mark moves.</param>
    internal sealed record Target(string Path, string Source, bool OnlyMovie);

    /// <summary>Decides what to make from the copies there are.</summary>
    /// <param name="copies">Which copies the user wants.</param>
    /// <param name="start">Where the movie starts on the tape.</param>
    /// <param name="starts">Where each copy that still exists starts on the tape, by path.</param>
    /// <param name="whole">The copy with the previews.</param>
    /// <param name="movie">The copy without them.</param>
    /// <param name="large">The upscaled copy.</param>
    /// <returns>Null if a copy would need pictures that no finished copy has.</returns>
    internal static IReadOnlyList<Target>? Plan(
        ViewingCopies copies, TimeSpan start, IReadOnlyDictionary<string, TimeSpan> starts, string whole, string movie, string large)
    {
        var targets = new List<Target>();
        if (copies.HasFlag(ViewingCopies.MovieOnly))
        {
            if (new[] { whole, movie }.FirstOrDefault(Reaches) is not { } source)
            {
                return null;
            }

            targets.Add(new(movie, source, true));
        }

        if (copies.HasFlag(ViewingCopies.WholeTape) && starts.ContainsKey(whole))
        {
            targets.Add(new(whole, whole, false));
        }

        if (starts.ContainsKey(large))
        {
            bool onlyMovie = copies == ViewingCopies.MovieOnly;
            if (onlyMovie && !Reaches(large))
            {
                return null;
            }

            targets.Add(new(large, large, onlyMovie));
        }

        return targets.Count > 0 ? targets : null;

        bool Reaches(string path) => starts.TryGetValue(path, out TimeSpan from) && from <= start;
    }

    /// <summary>Makes every target, proves them, and only then replaces the old copies.</summary>
    /// <returns>Where each new copy starts on the tape, by path.</returns>
    /// <exception cref="InvalidDataException">A new copy differs from the old one. Nothing was replaced.</exception>
    public async Task<IReadOnlyDictionary<string, TimeSpan>> ApplyAsync(
        IReadOnlyList<Target> targets, TimeSpan movie, TimeSpan end, IReadOnlyDictionary<string, TimeSpan> starts)
    {
        var made = new List<(string From, string To, TimeSpan Start)>();
        foreach (Target target in targets)
        {
            string file = Path.Combine(work, $"moved{made.Count}{Path.GetExtension(target.Source)}");
            TimeSpan from = starts[target.Source];
            if (target.OnlyMovie)
            {
                from += TimeSpan.FromSeconds(await CutAsync(target.Source, (movie - from).TotalSeconds, file));
            }
            else
            {
                await MarkAsync(target.Source, movie - from, end - from, file);
            }

            made.Add((file, target.Path, from));
        }

        foreach ((string from, string to, _) in made)
        {
            File.Move(from, to, overwrite: true);
        }

        return made.ToDictionary(m => m.To, m => m.Start);
    }

    /// <summary>Checks that a copy has exactly the last packets of another, all moved by the same time.</summary>
    /// <returns>How many seconds were cut off, or null if anything differs.</returns>
    internal static double? CutOff(IReadOnlyList<Packet> source, IReadOnlyList<Packet> copy)
    {
        double? cut = null;
        foreach (int stream in source.Select(p => p.Stream).Distinct())
        {
            Packet[] before = [.. source.Where(p => p.Stream == stream)], after = [.. copy.Where(p => p.Stream == stream)];
            if (after.Length == 0 || after.Length > before.Length)
            {
                return null;
            }

            before = before[^after.Length..];
            cut ??= before[0].Time - after[0].Time;
            if (before.Zip(after).Any(p => p.First.Data != p.Second.Data || Math.Abs(p.First.Time - p.Second.Time - cut.Value) > 0.0015))
            {
                return null;
            }
        }

        return cut;
    }

    // Cuts on a whole picture, which can be up to about two seconds before the place that was asked for.
    private async Task<double> CutAsync(string source, double at, string file)
    {
        string list = Path.Combine(work, "moved.txt");
        await ffmpeg.RunAsync(
            "Finding a place to cut",
            ["-seek_timestamp", "1", "-ss", Number(Math.Max(0, at)), "-copyts", "-i", source, "-map", "0:v", "-c", "copy", "-frames:v", "1", "-f", "framecrc", list],
            cancel: cancel);
        double start = (await PacketsAsync(list))[0].Time;
        await ffmpeg.RunAsync(
            "Cutting the copy",
            [
                "-copyts", "-seek_timestamp", "1", "-ss", Number(start + 0.14), "-i", source,
                "-seek_timestamp", "1", "-ss", Number(start), "-i", source,
                "-map", "0:v", "-map", "1:a", "-map_chapters", "-1", "-c", "copy", "-copypriorss:a", "0",
                "-output_ts_offset", Number(-start), .. Muxing(file), file,
            ],
            cancel: cancel);
        await ProveAsync(source, file, start);
        return start;
    }

    private async Task MarkAsync(string source, TimeSpan movie, TimeSpan end, string file)
    {
        string[] marks = ["-map_chapters", "-1"];
        if (movie.TotalSeconds > 5)
        {
            string chapters = Path.Combine(work, "moved-chapters.txt");
            await File.WriteAllTextAsync(chapters, TapeConverter.PreviewChapters(TimeSpan.Zero, movie, end), cancel);
            marks = ["-f", "ffmetadata", "-i", chapters, "-map_chapters", "1"];
        }

        await ffmpeg.RunAsync(
            "Moving the chapter mark",
            ["-i", source, .. marks, "-map", "0:v", "-map", "0:a", "-c", "copy", .. Muxing(file), file],
            cancel: cancel);
        await ProveAsync(source, file, 0);
    }

    private static string[] Muxing(string file) => file.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase) ? [] : ["-movflags", "+faststart"];

    private async Task ProveAsync(string source, string file, double cut)
    {
        string before = Path.Combine(work, "moved-before.txt"), after = Path.Combine(work, "moved-after.txt");
        await Task.WhenAll(ListAsync(source, before), ListAsync(file, after));
        if (CutOff(await PacketsAsync(before), await PacketsAsync(after)) is not { } found || Math.Abs(found - cut) > 0.0015)
        {
            throw new InvalidDataException("The new copy does not match the old one, so the old one was kept.");
        }

        Task ListAsync(string from, string to) => ffmpeg.RunAsync(
            "Comparing the copies", ["-copyts", "-i", from, "-map", "0:v", "-map", "0:a", "-c", "copy", "-f", "framecrc", to], cancel: cancel);
    }

    private async Task<IReadOnlyList<Packet>> PacketsAsync(string list) => Packet.Read(await File.ReadAllLinesAsync(list, cancel));

    private static string Number(double time) => time.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>One encoded picture or piece of sound.</summary>
    /// <param name="Stream">0 for the picture, 1 for the sound.</param>
    /// <param name="Time">When it is shown, in seconds.</param>
    /// <param name="Data">Stands for its contents.</param>
    internal readonly record struct Packet(int Stream, double Time, string Data)
    {
        /// <summary>Reads ffmpeg's "framecrc" format.</summary>
        public static IReadOnlyList<Packet> Read(IEnumerable<string> lines)
        {
            var units = new Dictionary<int, double>();
            var packets = new List<Packet>();
            foreach (string line in lines)
            {
                if (line.StartsWith("#tb ", StringComparison.Ordinal))
                {
                    string[] parts = line[4..].Split(':', '/');
                    units[int.Parse(parts[0], CultureInfo.InvariantCulture)] =
                        double.Parse(parts[1], CultureInfo.InvariantCulture) / double.Parse(parts[2], CultureInfo.InvariantCulture);
                }
                else if (!line.StartsWith('#') && line.Split(',', StringSplitOptions.TrimEntries) is { Length: > 5 } row)
                {
                    int stream = int.Parse(row[0], CultureInfo.InvariantCulture);
                    packets.Add(new(stream, long.Parse(row[2], CultureInfo.InvariantCulture) * units[stream], row[4] + " " + row[5]));
                }
            }

            return packets;
        }
    }
}
