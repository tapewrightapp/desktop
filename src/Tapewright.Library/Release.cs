using System.Globalization;
using System.Text.Json.Serialization;

namespace Tapewright.Library;

/// <summary>One edition of a film on VHS.</summary>
/// <param name="Title">The film's title.</param>
/// <param name="Edition">What the edition is called, such as "Platinum Edition", if it has a name.</param>
/// <param name="Year">The year this edition came out, if known.</param>
/// <param name="Barcode">Its barcode, or an empty text if it is not known.</param>
/// <param name="Studio">The company that released it.</param>
public sealed record Release(string Title, string? Edition, int? Year, string Barcode, string? Studio)
{
    /// <summary>Gets where the tape was sold, if it was not the US.</summary>
    public string? Country { get; init; }

    /// <summary>Gets the film's Wikidata number, from sources that know it.</summary>
    public long? FilmId { get; init; }

    /// <summary>Gets the studio's stock number printed on the box, if known.</summary>
    public string? CatalogNumber { get; init; }

    /// <summary>Gets a value indicating whether a person checked this edition against the box.</summary>
    public bool IsChecked { get; init; }

    /// <summary>Gets who to credit, for sources that ask for it.</summary>
    public string? Source { get; init; }

    /// <summary>Gets how many separate listings or sources agree on this barcode and film.</summary>
    public int Mentions { get; init; } = 1;

    /// <summary>Gets a value indicating whether the listing's catalogue number is part of its barcode.</summary>
    public bool NumberAgrees { get; init; }

    /// <summary>Gets a value indicating whether the title is exactly the one asked for.</summary>
    public bool TitleAgrees { get; init; }

    /// <summary>Gets a value indicating whether a catalogue, which has no extra words in its titles, gives it another title.</summary>
    public bool TitleDiffers { get; init; }

    /// <summary>Gets a value indicating whether it claims to be older than the film itself.</summary>
    public bool IsTooEarly { get; init; }

    /// <summary>
    /// Gets how much speaks for this being a real edition. A known studio counts most. An unknown company is
    /// not held against it, and other evidence can make up for it.
    /// </summary>
    [JsonIgnore]
    public int Evidence =>
        (IsChecked ? 10 : 0) + (Studio is null ? 0 : 5) + (NumberAgrees ? 3 : 0) + Math.Min(Mentions - 1, 3) + (TitleAgrees ? 1 : 0)
        + (Edition is null ? 0 : 1) + (Year is null ? 0 : 1) - (TitleDiffers ? 4 : 0) - (IsTooEarly ? 6 : 0);

    [JsonIgnore]
    public bool IsLikely => Evidence >= 5;

    /// <summary>Gets a word of caution for editions that little is known about.</summary>
    [JsonIgnore]
    public string? Caution =>
        Barcode.Length == 0 ? "Barcode not known. Compare the box." : IsLikely ? null : "Possible match. Compare the barcode carefully.";

    [JsonIgnore]
    public string Name => Edition ?? "Standard or unnamed edition";

    [JsonIgnore]
    public string Facts => string.Join(
        "  ·  ", new[] { Studio ?? "Unknown distributor", CatalogNumber is null ? null : $"No. {CatalogNumber}", Country, Year?.ToString(CultureInfo.InvariantCulture) }.Where(f => !string.IsNullOrEmpty(f)));
}

/// <summary>A list or online service that knows the barcodes of VHS releases.</summary>
public interface IReleaseSource
{
    string Name { get; }

    /// <summary>Gets a value indicating whether it knows tapes sold outside the US, which are searched only if asked for.</summary>
    bool IsAbroad => false;

    /// <summary>Gets a value indicating whether it is on this computer, so that it is asked even when lookups online are off.</summary>
    bool IsOffline => false;

    /// <summary>Gets a value indicating whether its titles have no extra words, unlike those of shops.</summary>
    bool HasCleanTitles => false;

    /// <summary>Gets a value indicating whether its licence lets answers be kept after the app closes.</summary>
    bool MayBeKept => false;

    Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel);

    Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel);
}

/// <summary>Thrown instead of asking a source that has said it will not answer yet.</summary>
public sealed class LimitReachedException(DateTimeOffset until) : Exception($"The limit was reached until {until:u}.")
{
    public DateTimeOffset Until { get; } = until;
}
