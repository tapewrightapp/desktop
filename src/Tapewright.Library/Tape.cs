namespace Tapewright.Library;

/// <summary>A tape in the user's collection.</summary>
/// <param name="Id">Its number in the library.</param>
/// <param name="Title">What is on it.</param>
/// <param name="Year">The year the film came out, if known.</param>
/// <param name="Minutes">How long the film runs, if known.</param>
/// <param name="Imdb">The film's IMDb ID, if known.</param>
/// <param name="Recorded">When it was recorded, or null.</param>
/// <param name="Verified">When the recording was confirmed to be good, or null.</param>
public sealed record Tape(
    long Id, string Title, int? Year, int? Minutes, string? Imdb, DateTimeOffset? Recorded, DateTimeOffset? Verified)
{
    /// <summary>Gets a name Plex can match exactly, so that Plex finds the poster and details itself.</summary>
    public string PlexName
    {
        get
        {
            string title = string.Concat(Title.Replace(": ", " - ", StringComparison.Ordinal)
                .Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim(' ', '.');
            string year = Year is { } y ? $" ({y})" : string.Empty;
            string id = Imdb is null ? string.Empty : $" {{imdb-{Imdb}}}";
            return title + year + id;
        }
    }
}
