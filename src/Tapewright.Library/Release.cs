using System.Globalization;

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

    /// <summary>Gets who to credit, for sources that ask for it.</summary>
    public string? Source { get; init; }

    /// <summary>Gets how many separate listings or sources agree on this barcode and film.</summary>
    public int Mentions { get; init; } = 1;

    /// <summary>
    /// Gets how much speaks for this being a real edition. A known studio counts most. Agreement between
    /// listings, and a name or year, add a little. An unknown company is not held against it.
    /// </summary>
    public int Evidence =>
        (Studio is null ? 0 : 5) + Math.Min(Mentions - 1, 3) + (Edition is null ? 0 : 1) + (Year is null ? 0 : 1);

    public bool IsLikely => Evidence >= 5;

    /// <summary>Gets a word of caution for editions that little is known about.</summary>
    public string? Caution =>
        Barcode.Length == 0 ? "Barcode not known. Compare the box." : IsLikely ? null : "Possible match. Compare the barcode carefully.";

    public string Name => Edition ?? "Standard or unnamed edition";

    public string Facts => string.Join(
        "  ·  ", new[] { Studio ?? "Unknown distributor", Country, Year?.ToString(CultureInfo.InvariantCulture) }.Where(f => !string.IsNullOrEmpty(f)));
}

/// <summary>An online service that knows the barcodes of VHS releases.</summary>
public interface IReleaseSource
{
    string Name { get; }

    /// <summary>Gets a value indicating whether it knows tapes sold outside the US, which are searched only if asked for.</summary>
    bool IsAbroad => false;

    Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel);

    Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel);
}

/// <summary>Thrown instead of asking a source that has said it will not answer yet.</summary>
public sealed class LimitReachedException(DateTimeOffset until) : Exception($"The limit was reached until {until:u}.")
{
    public DateTimeOffset Until { get; } = until;
}
