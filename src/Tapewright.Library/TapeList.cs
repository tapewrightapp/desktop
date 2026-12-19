using System.Globalization;

namespace Tapewright.Library;

/// <summary>Writes the collection as a table that any spreadsheet can open.</summary>
public static class TapeList
{
    public static void WriteCsv(IEnumerable<Tape> tapes, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(tapes);
        ArgumentNullException.ThrowIfNull(output);

        Row(output, "Title", "Year", "Edition", "Tape released", "Owned", "Recorded", "Verified", "Shelf", "Barcode", "IMDb");
        foreach (Tape t in tapes)
        {
            Row(
                output, t.Title, Number(t.Year), t.Edition, Number(t.Released), t.Owned ? "Yes" : "No",
                Day(t.Recorded), Day(t.Verified), t.Shelf, t.Barcode, t.Imdb);
        }
    }

    private static string? Number(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string? Day(DateTimeOffset? time) =>
        time?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void Row(TextWriter output, params ReadOnlySpan<string?> cells)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            output.Write(i == 0 ? "\"" : ",\"");
            output.Write(cells[i]?.Replace("\"", "\"\"", StringComparison.Ordinal));
            output.Write('"');
        }

        output.Write("\r\n");
    }
}
