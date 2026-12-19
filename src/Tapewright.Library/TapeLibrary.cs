using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Tapewright.Library;

/// <summary>Remembers which tapes the user owns, has recorded and has verified.</summary>
/// <remarks>Everything is in one file, with a copy of it made at most once a day.</remarks>
public sealed class TapeLibrary : IDisposable
{
    // Add steps to the end. Never change one that has been released.
    private static readonly string[] Steps =
    [
        """
        CREATE TABLE tape (
            id INTEGER PRIMARY KEY,
            title TEXT NOT NULL,
            year INTEGER,
            minutes INTEGER,
            wikidata INTEGER UNIQUE,
            imdb TEXT,
            tmdb INTEGER,
            added_utc TEXT NOT NULL,
            recorded_utc TEXT,
            verified_utc TEXT CHECK (verified_utc IS NULL OR recorded_utc IS NOT NULL)
        ) STRICT;
        CREATE TABLE cover (
            tape_id INTEGER PRIMARY KEY REFERENCES tape (id) ON DELETE CASCADE,
            image BLOB NOT NULL
        ) STRICT;
        """,
    ];

    private readonly SqliteConnection _db;
    private readonly TimeProvider _clock;

    public TapeLibrary(string path, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false,
        }.ToString());
        try
        {
            _db.Open();
            Run("PRAGMA journal_mode = WAL");
            BackUp(path + ".backup");
            Upgrade();
        }
        catch
        {
            _db.Dispose();
            throw;
        }
    }

    /// <summary>Returns every tape, in title order and ignoring a leading "The", "A" or "An".</summary>
    public IReadOnlyList<Tape> All()
    {
        using SqliteCommand command = Command(
            "SELECT id, title, year, minutes, imdb, recorded_utc, verified_utc FROM tape");
        var tapes = new List<Tape>();
        using SqliteDataReader row = command.ExecuteReader();
        while (row.Read())
        {
            tapes.Add(new Tape(
                row.GetInt64(0),
                row.GetString(1),
                row.IsDBNull(2) ? null : row.GetInt32(2),
                row.IsDBNull(3) ? null : row.GetInt32(3),
                row.IsDBNull(4) ? null : row.GetString(4),
                Time(row, 5),
                Time(row, 6)));
        }

        return [.. tapes.OrderBy(t => SortTitle(t.Title), StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Year)];
    }

    /// <summary>Adds a film and returns its number. A film already in the library is not added twice.</summary>
    public long Add(Film film)
    {
        ArgumentNullException.ThrowIfNull(film);

        Run(
            """
            INSERT INTO tape (title, year, minutes, wikidata, imdb, tmdb, added_utc)
            VALUES ($title, $year, $minutes, $wikidata, $imdb, $tmdb, $now)
            ON CONFLICT (wikidata) DO NOTHING
            """,
            ("$title", film.Title), ("$year", film.Year), ("$minutes", film.Minutes), ("$wikidata", film.Id),
            ("$imdb", film.Imdb), ("$tmdb", film.Tmdb), ("$now", Now()));
        using SqliteCommand command = Command("SELECT id FROM tape WHERE wikidata = $id", ("$id", film.Id));
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Adds something the catalogue does not have, and returns its number.</summary>
    public long Add(string title, int? year)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        using SqliteCommand command = Command(
            "INSERT INTO tape (title, year, added_utc) VALUES ($title, $year, $now) RETURNING id",
            ("$title", title.Trim()), ("$year", year), ("$now", Now()));
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Marks a tape as recorded or not. A tape that is not recorded cannot be verified.</summary>
    public void SetRecorded(long id, bool recorded) => Run(
        recorded
            ? "UPDATE tape SET recorded_utc = coalesce(recorded_utc, $now) WHERE id = $id"
            : "UPDATE tape SET recorded_utc = NULL, verified_utc = NULL WHERE id = $id",
        ("$id", id), ("$now", Now()));

    /// <summary>Marks a recording as verified or not. A verified tape is also recorded.</summary>
    public void SetVerified(long id, bool verified) => Run(
        verified
            ? "UPDATE tape SET recorded_utc = coalesce(recorded_utc, $now), verified_utc = $now WHERE id = $id"
            : "UPDATE tape SET verified_utc = NULL WHERE id = $id",
        ("$id", id), ("$now", Now()));

    /// <summary>Takes a tape out of the library. Recordings on disk are not touched.</summary>
    public void Remove(long id) => Run("DELETE FROM tape WHERE id = $id", ("$id", id));

    /// <summary>Returns the user's own cover picture, or null.</summary>
    public byte[]? Cover(long id)
    {
        using SqliteCommand command = Command("SELECT image FROM cover WHERE tape_id = $id", ("$id", id));
        return command.ExecuteScalar() as byte[];
    }

    public void SetCover(long id, byte[] image) => Run(
        "INSERT INTO cover VALUES ($id, $image) ON CONFLICT (tape_id) DO UPDATE SET image = excluded.image",
        ("$id", id), ("$image", image));

    public void Dispose() => _db.Dispose();

    private static string SortTitle(string title)
    {
        string? article = new[] { "The ", "A ", "An " }
            .FirstOrDefault(a => title.StartsWith(a, StringComparison.OrdinalIgnoreCase));
        return title[(article?.Length ?? 0)..];
    }

    private static DateTimeOffset? Time(SqliteDataReader row, int column) => row.IsDBNull(column)
        ? null
        : DateTimeOffset.Parse(row.GetString(column), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private string Now() => _clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private long Version()
    {
        using SqliteCommand command = Command("PRAGMA user_version");
        return (long)command.ExecuteScalar()!;
    }

    private void Upgrade()
    {
        long version = Version();
        if (version > Steps.Length)
        {
            throw new InvalidDataException("This library was made by a newer version of Tapewright.");
        }

        for (long step = version; step < Steps.Length; step++)
        {
            using SqliteTransaction change = _db.BeginTransaction();
            Run(Steps[step]);
            Run(string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {step + 1}"));
            change.Commit();
        }
    }

    private void BackUp(string path)
    {
        var last = new FileInfo(path);
        if (Version() == 0 || (last.Exists && _clock.GetUtcNow() - last.LastWriteTimeUtc < TimeSpan.FromDays(1)))
        {
            return;
        }

        // The old copy stays until the new one is complete.
        string unfinished = path + ".new";
        File.Delete(unfinished);
        Run("VACUUM INTO $path", ("$path", unfinished));
        File.Move(unfinished, path, overwrite: true);
    }

    private void Run(string sql, params ReadOnlySpan<(string Name, object? Value)> values)
    {
        using SqliteCommand command = Command(sql, values);
        command.ExecuteNonQuery();
    }

    private SqliteCommand Command(string sql, params ReadOnlySpan<(string Name, object? Value)> values)
    {
        SqliteCommand command = _db.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object? value) in values)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }
}
