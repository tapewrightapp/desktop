namespace Tapewright.Core.Conversion;

/// <summary>Tells tapes of films from those of camcorders and television, which need different viewing copies.</summary>
/// <remarks>
/// Film has 24 pictures a second and a tape has 59.94 fields, so every fifth frame of a film repeats a field
/// exactly. Nothing else does. Noise hides many of the repeats: on 14 tapes of films, ffmpeg's "idet" filter
/// found them in at least 5% of frames, and in none of the frames of video.
/// </remarks>
internal static class FilmCheck
{
    /// <summary>How many places on the tape are looked at.</summary>
    public const int Places = 8;

    private const int FewestVotes = 3;

    /// <summary>Gets the filters that measure a piece of tape. They write to a file called "name".</summary>
    public static string Filter(string name) => $"setfield=tff,crop=640:400:40:40,idet,metadata=print:file={name}";

    /// <summary>Returns whether one place shows film (true) or video (false), or null if too little moves there.</summary>
    /// <param name="lines">What the filters wrote.</param>
    public static bool? IsFilm(IEnumerable<string> lines)
    {
        int frames = 0, moving = 0, repeated = 0;
        foreach (string line in lines)
        {
            frames += line.StartsWith("frame:", StringComparison.Ordinal) ? 1 : 0;
            moving += line is "lavfi.idet.single.current_frame=tff" or "lavfi.idet.single.current_frame=bff" ? 1 : 0;
            repeated += line is "lavfi.idet.repeated.current_frame=top" or "lavfi.idet.repeated.current_frame=bottom" ? 1 : 0;
        }

        return repeated >= Math.Max(2, frames / 100) ? true : frames >= 100 && moving >= frames / 4 ? false : null;
    }

    /// <summary>Returns whether most of a tape is video. When in doubt it is film, as most tapes are.</summary>
    public static bool IsVideo(IEnumerable<bool?> places)
    {
        bool[] votes = [.. places.OfType<bool>()];
        return votes.Length >= FewestVotes && votes.Count(film => !film) >= votes.Length * 0.75;
    }
}
