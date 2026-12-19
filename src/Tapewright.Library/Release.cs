using System.Globalization;

namespace Tapewright.Library;

/// <summary>One edition of a film on VHS.</summary>
/// <param name="Title">The film's title.</param>
/// <param name="Edition">What the edition is called, such as "Platinum Edition", if it has a name.</param>
/// <param name="Year">The year this edition came out, if known.</param>
/// <param name="Barcode">Its barcode.</param>
/// <param name="Studio">The company that released it.</param>
public sealed record Release(string Title, string? Edition, int? Year, string Barcode, string? Studio)
{
    public string Name => Edition ?? "Standard or unnamed edition";

    public string Facts => string.Join(
        "  ·  ", new[] { Studio, Year?.ToString(CultureInfo.InvariantCulture) }.Where(f => !string.IsNullOrEmpty(f)));
}

/// <summary>An online service that knows the barcodes of VHS releases.</summary>
public interface IReleaseSource
{
    string Name { get; }

    Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel);

    Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel);
}
