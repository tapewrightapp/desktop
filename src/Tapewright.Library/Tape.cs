namespace Tapewright.Library;

/// <summary>One physical tape. Two copies of the same film are two tapes.</summary>
/// <param name="Id">Its number in the library.</param>
/// <param name="Title">What is on it.</param>
/// <param name="Year">The year the film came out, if known.</param>
/// <param name="Minutes">How long the film runs, if known.</param>
/// <param name="Imdb">The film's IMDb ID, if known.</param>
/// <param name="FilmId">The film's number in the catalogue, or null if the title was typed in.</param>
/// <param name="Owned">False for a tape on the wish list.</param>
/// <param name="Released">The year this tape was released, which is often later than the film.</param>
/// <param name="Barcode">The number under the barcode on its box.</param>
/// <param name="Edition">What this edition is called, such as "Platinum Edition".</param>
/// <param name="Shelf">Where the tape is kept.</param>
/// <param name="Recorded">When it was recorded, or null.</param>
/// <param name="Verified">When the recording was confirmed to be good, or null.</param>
/// <param name="BackedUp">When its master was last copied somewhere else and checked, or null.</param>
public sealed record Tape(
    long Id,
    string Title,
    int? Year = null,
    int? Minutes = null,
    string? Imdb = null,
    long? FilmId = null,
    bool Owned = true,
    int? Released = null,
    string? Barcode = null,
    string? Edition = null,
    string? Shelf = null,
    DateTimeOffset? Recorded = null,
    DateTimeOffset? Verified = null,
    DateTimeOffset? BackedUp = null)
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
