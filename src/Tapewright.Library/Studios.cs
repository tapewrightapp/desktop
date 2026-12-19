namespace Tapewright.Library;

/// <summary>Knows which barcodes were issued by which home video company.</summary>
/// <remarks>
/// The first digits of a barcode belong to one company, so they show whether a barcode was really
/// issued by a studio. Each entry was checked against several of that company's products.
/// </remarks>
public static class Studios
{
    private static readonly (string Prefix, string Name)[] Known =
    [
        ("012257", "Walt Disney Home Video"),
        ("717951", "Walt Disney Home Video"),
        ("765362", "Walt Disney Home Video"),
        ("786936", "Buena Vista Home Entertainment"),
        ("043396", "Columbia TriStar Home Video"),
        ("086162", "20th Century Fox Home Entertainment"),
        ("09736", "Paramount Home Video"),
        ("096898", "Universal Home Video"),
        ("085391", "Warner Home Video"),
        ("794043", "New Line Home Video"),
    ];

    /// <summary>Returns the company that issued a US barcode, or null if it is not a known one or has a typing error.</summary>
    public static string? Issuer(string? barcode)
    {
        if (barcode?.TrimStart('0').PadLeft(12, '0') is not { Length: 12 } code || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        int sum = 0;
        for (int i = 0; i < 12; i++)
        {
            sum += (code[i] - '0') * (i % 2 == 0 ? 3 : 1);
        }

        return sum % 10 == 0
            ? Known.FirstOrDefault(s => code.StartsWith(s.Prefix, StringComparison.Ordinal)).Name
            : null;
    }
}
