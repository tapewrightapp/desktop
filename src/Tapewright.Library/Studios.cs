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
        return IsValid(barcode) && barcode!.TrimStart('0').PadLeft(12, '0') is { Length: 12 } code
            ? Known.FirstOrDefault(s => code.StartsWith(s.Prefix, StringComparison.Ordinal)).Name
            : null;
    }

    /// <summary>Checks a barcode's last digit, which catches typing errors.</summary>
    public static bool IsValid(string? barcode)
    {
        if (barcode?.TrimStart('0') is not { Length: >= 7 and <= 13 } digits || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        int sum = 0;
        string code = digits.PadLeft(14, '0');
        for (int i = 0; i < 14; i++)
        {
            sum += (code[i] - '0') * (i % 2 == 0 ? 3 : 1);
        }

        return sum % 10 == 0;
    }

    /// <summary>Checks for a barcode from the US or Canada, whose numbers have at most 12 digits.</summary>
    public static bool IsAmerican(string barcode)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        return barcode.TrimStart('0') is { Length: <= 12 } code && !(code.Length == 12 && code[0] is '2' or '4'); // Shops make up those that start with 2 or 4.
    }
}
