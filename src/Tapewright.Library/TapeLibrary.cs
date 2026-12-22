using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Tapewright.Library;

/// <summary>Remembers which tapes the user owns, has recorded and has verified.</summary>
/// <remarks>Everything is in one file, with a copy of it made at most once a day.</remarks>
public sealed class TapeLibrary : IAnswerStore, IDisposable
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

        // Allows several copies of one film, and tapes the user only wants.
        """
        CREATE TABLE new_tape (
            id INTEGER PRIMARY KEY,
            title TEXT NOT NULL,
            year INTEGER,
            minutes INTEGER,
            wikidata INTEGER,
            imdb TEXT,
            tmdb INTEGER,
            owned INTEGER NOT NULL DEFAULT 1 CHECK (owned IN (0, 1)),
            released INTEGER,
            barcode TEXT,
            shelf TEXT,
            added_utc TEXT NOT NULL,
            recorded_utc TEXT,
            verified_utc TEXT CHECK (verified_utc IS NULL OR recorded_utc IS NOT NULL)
        ) STRICT;
        INSERT INTO new_tape (id, title, year, minutes, wikidata, imdb, tmdb, added_utc, recorded_utc, verified_utc)
            SELECT id, title, year, minutes, wikidata, imdb, tmdb, added_utc, recorded_utc, verified_utc FROM tape;
        DROP TABLE tape;
        ALTER TABLE new_tape RENAME TO tape;
        CREATE INDEX tape_barcode ON tape (barcode);
        """,

        "ALTER TABLE tape ADD COLUMN edition TEXT;",

        // What the checks of a tape's files found. Each check is kept, newest last.
        """
        CREATE TABLE evidence (
            id INTEGER PRIMARY KEY,
            tape_id INTEGER NOT NULL REFERENCES tape (id) ON DELETE CASCADE,
            saved_utc TEXT NOT NULL,
            report TEXT NOT NULL
        ) STRICT;
        CREATE INDEX evidence_tape ON evidence (tape_id);
        """,

        // Answers from sources whose licence allows keeping them, and how useful every source was.
        """
        CREATE TABLE answer (
            source TEXT NOT NULL,
            question TEXT NOT NULL,
            saved_utc TEXT NOT NULL,
            releases TEXT NOT NULL,
            PRIMARY KEY (source, question)
        ) STRICT;
        CREATE TABLE source_use (
            id INTEGER PRIMARY KEY,
            source TEXT NOT NULL,
            ms INTEGER NOT NULL,
            found INTEGER NOT NULL,
            only_here INTEGER NOT NULL,
            failed INTEGER NOT NULL
        ) STRICT;
        """,

        "ALTER TABLE tape ADD COLUMN backed_up_utc TEXT;",
    ];

    // Old tapes do not change, but catalogues still grow.
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(90);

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
            Upgrade(path);
        }
        catch
        {
            _db.Dispose();
            throw;
        }
    }

    /// <summary>Makes a complete copy of a library, even one that is open.</summary>
    public static void Copy(string from, string to)
    {
        using var library = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = from, Pooling = false }.ToString());
        library.Open();
        using SqliteCommand copy = library.CreateCommand();
        copy.CommandText = "VACUUM INTO $to";
        copy.Parameters.AddWithValue("$to", to);
        copy.ExecuteNonQuery();
    }

    /// <summary>Returns every tape, in title order and ignoring a leading "The", "A" or "An".</summary>
    public IReadOnlyList<Tape> All()
    {
        using SqliteCommand command = Command(
            """
            SELECT id, title, year, minutes, imdb, wikidata, owned, released, barcode, edition, shelf, recorded_utc, verified_utc, backed_up_utc
            FROM tape
            """);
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
                row.IsDBNull(5) ? null : row.GetInt64(5),
                row.GetBoolean(6),
                row.IsDBNull(7) ? null : row.GetInt32(7),
                row.IsDBNull(8) ? null : row.GetString(8),
                row.IsDBNull(9) ? null : row.GetString(9),
                row.IsDBNull(10) ? null : row.GetString(10),
                Time(row, 11),
                Time(row, 12),
                Time(row, 13)));
        }

        return [.. tapes.OrderBy(t => SortTitle(t.Title), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => t.Year).ThenBy(t => t.Id)];
    }

    /// <summary>Adds a copy of a film and returns the tape's number.</summary>
    public long Add(Film film, string? barcode = null)
    {
        ArgumentNullException.ThrowIfNull(film);

        using SqliteCommand command = Command(
            """
            INSERT INTO tape (title, year, minutes, wikidata, imdb, tmdb, barcode, added_utc)
            VALUES ($title, $year, $minutes, $wikidata, $imdb, $tmdb, $barcode, $now) RETURNING id
            """,
            ("$title", film.Title), ("$year", film.Year), ("$minutes", film.Minutes), ("$wikidata", film.Id),
            ("$imdb", film.Imdb), ("$tmdb", film.Tmdb), ("$barcode", barcode), ("$now", Now()));
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Adds something the catalogue does not have, and returns its number.</summary>
    public long Add(string title, int? year, string? barcode = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        using SqliteCommand command = Command(
            "INSERT INTO tape (title, year, barcode, added_utc) VALUES ($title, $year, $barcode, $now) RETURNING id",
            ("$title", title.Trim()), ("$year", year), ("$barcode", barcode), ("$now", Now()));
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Saves what the user wrote about a tape: whether they own it, its edition, barcode and shelf.</summary>
    public void SaveDetails(Tape tape)
    {
        ArgumentNullException.ThrowIfNull(tape);

        Run(
            "UPDATE tape SET owned = $owned, released = $released, barcode = $barcode, edition = $edition, shelf = $shelf WHERE id = $id",
            ("$id", tape.Id), ("$owned", tape.Owned ? 1 : 0), ("$released", tape.Released),
            ("$barcode", tape.Barcode), ("$edition", tape.Edition), ("$shelf", tape.Shelf));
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

    /// <summary>Remembers that a tape's master was just copied somewhere else, and that the copy was checked.</summary>
    public void SetBackedUp(long id) => Run("UPDATE tape SET backed_up_utc = $now WHERE id = $id", ("$id", id), ("$now", Now()));

    /// <summary>Takes a tape out of the library. Recordings on disk are not touched.</summary>
    public void Remove(long id) => Run("DELETE FROM tape WHERE id = $id", ("$id", id));

    /// <summary>Returns the user's own cover picture, or null.</summary>
    public byte[]? Cover(long id)
    {
        using SqliteCommand command = Command("SELECT image FROM cover WHERE tape_id = $id", ("$id", id));
        return command.ExecuteScalar() as byte[];
    }

    public void RemoveCover(long id) => Run("DELETE FROM cover WHERE tape_id = $id", ("$id", id));

    public void SetCover(long id, byte[] image) => Run(
        "INSERT INTO cover VALUES ($id, $image) ON CONFLICT (tape_id) DO UPDATE SET image = excluded.image",
        ("$id", id), ("$image", image));

    /// <summary>Keeps what the checks of a tape's files found.</summary>
    public void AddEvidence(long id, string report) => Run(
        "INSERT INTO evidence (tape_id, saved_utc, report) VALUES ($id, $now, $report)",
        ("$id", id), ("$now", Now()), ("$report", report));

    /// <summary>Returns the newest report about a tape's files, or null.</summary>
    public string? Evidence(long id)
    {
        using SqliteCommand command = Command("SELECT report FROM evidence WHERE tape_id = $id ORDER BY id DESC LIMIT 1", ("$id", id));
        return command.ExecuteScalar() as string;
    }

    /// <inheritdoc />
    public IReadOnlyList<Release>? Answer(string source, string question)
    {
        using SqliteCommand command = Command(
            "SELECT releases FROM answer WHERE source = $source AND question = $question AND saved_utc > $oldest",
            ("$source", source), ("$question", question), ("$oldest", Text(_clock.GetUtcNow() - Fresh)));
        return command.ExecuteScalar() is string json ? JsonSerializer.Deserialize(json, ReleaseJson.Default.IReadOnlyListRelease) : null;
    }

    /// <inheritdoc />
    public void KeepAnswer(string source, string question, IReadOnlyList<Release> releases) => Run(
        "INSERT OR REPLACE INTO answer VALUES ($source, $question, $now, $releases)",
        ("$source", source), ("$question", question), ("$now", Now()), ("$releases", JsonSerializer.Serialize(releases, ReleaseJson.Default.IReadOnlyListRelease)));

    /// <inheritdoc />
    public void NoteUse(string source, int ms, int found, int onlyHere, bool failed)
    {
        Run(
            "INSERT INTO source_use (source, ms, found, only_here, failed) VALUES ($source, $ms, $found, $only, $failed)",
            ("$source", source), ("$ms", ms), ("$found", found), ("$only", onlyHere), ("$failed", failed ? 1 : 0));
        Run("DELETE FROM source_use WHERE id <= (SELECT max(id) FROM source_use) - 1000");
    }

    /// <summary>Returns how useful each source was in its last uses, the one with the most unique finds first.</summary>
    public IReadOnlyList<SourceFacts> Sources()
    {
        using SqliteCommand command = Command("SELECT source, ms, found, only_here, failed FROM source_use");
        var uses = new List<(string Source, int Ms, int Found, int OnlyHere, bool Failed)>();
        using SqliteDataReader row = command.ExecuteReader();
        while (row.Read())
        {
            uses.Add((row.GetString(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3), row.GetBoolean(4)));
        }

        return [.. uses.GroupBy(u => u.Source).Select(g =>
        {
            int[] times = [.. g.Where(u => !u.Failed).Select(u => u.Ms).Order()];
            int At(double part) => times.Length == 0 ? 0 : times[(int)((times.Length - 1) * part)];
            return new SourceFacts(g.Key, g.Count(), g.Count(u => u.Failed), At(0.5), At(0.95), g.Sum(u => u.Found), g.Sum(u => u.OnlyHere));
        }).OrderByDescending(f => f.OnlyHere)];
    }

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

    private static string Text(DateTimeOffset time) => time.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private string Now() => Text(_clock.GetUtcNow());

    private long Version()
    {
        using SqliteCommand command = Command("PRAGMA user_version");
        return (long)command.ExecuteScalar()!;
    }

    private void Upgrade(string path)
    {
        long version = Version();
        if (version > Steps.Length)
        {
            throw new InvalidDataException("This library was made by a newer version of Tapewright.");
        }

        // A copy in the old form, kept for good, so that going back to an older version loses nothing.
        string before = string.Create(CultureInfo.InvariantCulture, $"{path}.before-upgrade-{version}.backup");
        if (version > 0 && version < Steps.Length && !File.Exists(before))
        {
            string unfinished = before + ".new";
            File.Delete(unfinished);
            Run("VACUUM INTO $path", ("$path", unfinished));
            File.Move(unfinished, before);
        }

        // Rebuilding a table would otherwise delete the covers that belong to it.
        Run("PRAGMA foreign_keys = OFF");
        for (long step = version; step < Steps.Length; step++)
        {
            using SqliteTransaction change = _db.BeginTransaction();
            Run(Steps[step]);
            Run(string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {step + 1}"));
            change.Commit();
        }

        Run("PRAGMA foreign_keys = ON");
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
