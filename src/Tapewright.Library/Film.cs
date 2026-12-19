namespace Tapewright.Library;

/// <summary>A film, short or programme from the catalogue.</summary>
/// <param name="Id">Its number in Wikidata.</param>
/// <param name="Title">Its English title.</param>
/// <param name="Year">The year it first came out.</param>
/// <param name="Kind">"film", "short" or "tv".</param>
/// <param name="Imdb">Its IMDb ID.</param>
/// <param name="Tmdb">Its TMDB number, if known.</param>
/// <param name="Minutes">How long it runs, if known.</param>
public sealed record Film(long Id, string Title, int Year, string Kind, string Imdb, long? Tmdb, int? Minutes);
