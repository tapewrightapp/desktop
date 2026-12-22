using Microsoft.Data.Sqlite;

namespace Tapewright.Library.Tests;

public sealed class TapeLibraryTests : IDisposable
{
    private static readonly Film LionKing = new(36479, "The Lion King", 1994, "film", "tt0110357", 8587, 88);
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;

    private string Database => Path.Combine(_folder, "library.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Remembers_tapes_after_closing()
    {
        using (var library = new TapeLibrary(Database))
        {
            library.SetVerified(library.Add(LionKing), true);
            library.Add("Our wedding", 1991);
        }

        using var again = new TapeLibrary(Database);
        IReadOnlyList<Tape> tapes = again.All();

        Assert.Equal(["The Lion King", "Our wedding"], tapes.Select(t => t.Title));
        Assert.NotNull(tapes[0].Verified);
        Assert.Null(tapes[1].Recorded);
    }

    [Fact]
    public void Copies_of_one_film_keep_their_own_progress_and_details()
    {
        using var library = new TapeLibrary(Database);
        long first = library.Add(LionKing);
        long second = library.Add(LionKing, "786936000000");
        library.SetRecorded(first, true);
        library.SaveDetails(library.All()[1] with { Owned = false, Released = 1995, Shelf = "Box 3" });

        IReadOnlyList<Tape> tapes = library.All();

        Assert.Equal([first, second], tapes.Select(t => t.Id));
        Assert.NotNull(tapes[0].Recorded);
        Assert.Null(tapes[1].Recorded);
        Assert.Equal((false, 1995, "Box 3", "786936000000"), (tapes[1].Owned, tapes[1].Released, tapes[1].Shelf, tapes[1].Barcode));
    }

    [Fact]
    public void Upgrades_a_first_version_library_without_losing_anything()
    {
        using (var db = new SqliteConnection($"Data Source={Database};Pooling=False"))
        {
            db.Open();
            using SqliteCommand command = db.CreateCommand();
            command.CommandText = """
                CREATE TABLE tape (id INTEGER PRIMARY KEY, title TEXT NOT NULL, year INTEGER, minutes INTEGER,
                    wikidata INTEGER UNIQUE, imdb TEXT, tmdb INTEGER, added_utc TEXT NOT NULL, recorded_utc TEXT,
                    verified_utc TEXT CHECK (verified_utc IS NULL OR recorded_utc IS NOT NULL)) STRICT;
                CREATE TABLE cover (tape_id INTEGER PRIMARY KEY REFERENCES tape (id) ON DELETE CASCADE, image BLOB NOT NULL) STRICT;
                INSERT INTO tape VALUES (7, 'Aladdin', 1992, 90, 1, 'tt0103639', 812, '2026-12-19T00:00:00Z', '2026-12-19T00:00:00Z', NULL);
                INSERT INTO cover VALUES (7, x'0102');
                PRAGMA user_version = 1;
                """;
            command.ExecuteNonQuery();
        }

        using var library = new TapeLibrary(Database);
        Tape tape = Assert.Single(library.All());

        Assert.Equal((7, "Aladdin", true), (tape.Id, tape.Title, tape.Owned));
        Assert.NotNull(tape.Recorded);
        Assert.Equal([1, 2], library.Cover(7));
        library.Remove(7);
        Assert.Null(library.Cover(7));

        // The old form is kept, for going back to an older version, and a new library makes no such copy.
        using (var before = new SqliteConnection($"Data Source={Database}.before-upgrade-1.backup;Pooling=False"))
        {
            before.Open();
            using SqliteCommand command = before.CreateCommand();
            command.CommandText = "SELECT (SELECT user_version FROM pragma_user_version), (SELECT title FROM tape)";
            using SqliteDataReader row = command.ExecuteReader();
            row.Read();
            Assert.Equal((1L, "Aladdin"), (row.GetInt64(0), row.GetString(1)));
        }

        using (new TapeLibrary(Path.Combine(Path.GetDirectoryName(Database)!, "new.db")))
        {
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(Database)!, "*before-upgrade*"));
        }
    }

    [Fact]
    public void Exports_a_spreadsheet()
    {
        using var text = new StringWriter();
        TapeList.WriteCsv([new Tape(1, "The \"Best\" of, 1", 1990, Shelf: "A")], text);

        Assert.Equal("\"The \"\"Best\"\" of, 1\",\"1990\",\"\",\"\",\"Yes\",\"\",\"\",\"A\",\"\",\"\"", text.ToString().Split("\r\n")[1]);
    }

    [Fact]
    public void Verified_always_means_recorded()
    {
        using var library = new TapeLibrary(Database);
        long id = library.Add(LionKing);

        library.SetVerified(id, true);
        Assert.NotNull(library.All()[0].Recorded);

        library.SetRecorded(id, false);
        Assert.Null(library.All()[0].Verified);
    }

    [Fact]
    public void Removing_a_tape_removes_its_cover()
    {
        using var library = new TapeLibrary(Database);
        long id = library.Add(LionKing);
        library.SetCover(id, [1, 2, 3]);
        Assert.Equal([1, 2, 3], library.Cover(id));

        library.Remove(id);

        Assert.Empty(library.All());
        Assert.Null(library.Cover(id));
    }

    [Fact]
    public void Keeps_a_backup_that_opens()
    {
        using (var library = new TapeLibrary(Database))
        {
            library.Add(LionKing);
        }

        new TapeLibrary(Database).Dispose();

        using var backup = new TapeLibrary(Database + ".backup");
        Assert.Equal("The Lion King", Assert.Single(backup.All()).Title);
    }

    [Theory]
    [InlineData("The Lion King", 1994, "tt0110357", "The Lion King (1994) {imdb-tt0110357}")]
    [InlineData("Star Trek: First Contact", 1996, null, "Star Trek - First Contact (1996)")]
    [InlineData("Who Framed Roger Rabbit?", null, null, "Who Framed Roger Rabbit")]
    public void Names_files_so_Plex_can_match_them(string title, int? year, string? imdb, string expected) =>
        Assert.Equal(expected, new Tape(1, title, year, Imdb: imdb).PlexName);

    [Theory]
    [InlineData("titanic 1997", "titanic", 1997)]
    [InlineData("Titanic (1997)", "Titanic", 1997)]
    [InlineData("1984", "1984", null)]
    [InlineData("blade runner 2", "blade runner 2", null)]
    public void Reads_a_year_after_a_title(string text, string title, int? year) =>
        Assert.Equal((title, year), FilmCatalogue.SplitYear(text));
}
