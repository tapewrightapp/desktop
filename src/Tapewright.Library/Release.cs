namespace Tapewright.Library;

/// <summary>One edition of a film on VHS, as one or more online sources describe it.</summary>
/// <param name="Title">The film's title, without what shops add to it.</param>
/// <param name="Year">The year this edition came out, if known.</param>
/// <param name="Barcode">Its barcode, if known.</param>
/// <param name="Label">The company that released it, if known.</param>
/// <param name="Country">The country it was sold in, if known.</param>
/// <param name="Details">How the source itself describes it.</param>
/// <param name="Sources">Who knows about it.</param>
public sealed record Release(
    string Title,
    int? Year,
    string? Barcode,
    string? Label,
    string? Country,
    string Details,
    IReadOnlyList<string> Sources)
{
    public string Facts => string.Join(
        "  ·  ",
        new[] { Year?.ToString(System.Globalization.CultureInfo.InvariantCulture), Label, Country, Barcode }.Where(f => !string.IsNullOrEmpty(f)));

    public string From => string.Join(", ", Sources);
}

/// <summary>An online service that knows VHS releases. Asked only when the user wants it.</summary>
public interface IReleaseSource
{
    string Name { get; }

    /// <summary>Gets a value indicating whether it mostly lists tapes from outside the US.</summary>
    bool International { get; }

    Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel);

    Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel);
}
