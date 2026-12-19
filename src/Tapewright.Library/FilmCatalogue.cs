using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Tapewright.Library;

/// <summary>Finds films by title in a read-only list that works offline.</summary>
/// <remarks>The list is made by tools/build-catalogue.py from public-domain Wikidata facts.</remarks>
public sealed class FilmCatalogue : IDisposable
{
    private readonly SqliteConnection _db;

    public FilmCatalogue(string path)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
        }.ToString());
        _db.Open();
    }

    /// <summary>Splits a year off the end, so "titanic 1997" means the film from that year.</summary>
    public static (string Title, int? Year) SplitYear(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string[] words = text.Split([' ', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 1 && words[^1].Length == 4
            && int.TryParse(words[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int year)
            && year is >= 1888 and <= 2100
            ? (string.Join(' ', words[..^1]), year)
            : (string.Join(' ', words), null);
    }

    /// <summary>Returns the best matches, exact titles first and then the best known.</summary>
    public IReadOnlyList<Film> Search(string text, int limit)
    {
        (string title, int? year) = SplitYear(text);
        List<Film> found = Match(title, year, limit);
        if (year is not null && found.Count < limit)
        {
            // The number may belong to the title, as in "Space 1999".
            found.AddRange(Match(text, null, limit).Where(f => !found.Contains(f)).Take(limit - found.Count).ToList());
        }

        return found;
    }

    public void Dispose() => _db.Dispose();

    private List<Film> Match(string title, int? year, int limit)
    {
        // Quoting each word stops punctuation from being read as search commands.
        string[] words = [.. title
            .Split([.. title.Where(c => !char.IsLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => $"\"{w}\"")];
        if (words.Length == 0)
        {
            return [];
        }

        using SqliteCommand command = _db.CreateCommand();
        command.CommandText = """
            SELECT f.id, f.title, f.year, f.kind, f.imdb, f.tmdb, f.minutes
            FROM film_search JOIN film f ON f.id = film_search.rowid
            WHERE film_search MATCH $words AND ($year IS NULL OR f.year = $year)
            ORDER BY f.title = $title COLLATE NOCASE DESC, f.fame DESC
            LIMIT $limit
            """;
        command.Parameters.AddWithValue("$words", string.Join(' ', words) + "*");
        command.Parameters.AddWithValue("$year", (object?)year ?? DBNull.Value);
        command.Parameters.AddWithValue("$title", title.Trim());
        command.Parameters.AddWithValue("$limit", limit);

        var films = new List<Film>();
        using SqliteDataReader row = command.ExecuteReader();
        while (row.Read())
        {
            films.Add(new Film(
                row.GetInt64(0), row.GetString(1), row.GetInt32(2), row.GetString(3), row.GetString(4),
                row.IsDBNull(5) ? null : row.GetInt64(5), row.IsDBNull(6) ? null : row.GetInt32(6)));
        }

        return films;
    }
}
