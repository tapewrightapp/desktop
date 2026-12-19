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
    public void Adding_a_film_twice_keeps_one_and_its_progress()
    {
        using var library = new TapeLibrary(Database);
        long id = library.Add(LionKing);
        library.SetRecorded(id, true);

        Assert.Equal(id, library.Add(LionKing));
        Assert.NotNull(Assert.Single(library.All()).Recorded);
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
        Assert.Equal(expected, new Tape(1, title, year, null, imdb, null, null).PlexName);

    [Theory]
    [InlineData("titanic 1997", "titanic", 1997)]
    [InlineData("Titanic (1997)", "Titanic", 1997)]
    [InlineData("1984", "1984", null)]
    [InlineData("blade runner 2", "blade runner 2", null)]
    public void Reads_a_year_after_a_title(string text, string title, int? year) =>
        Assert.Equal((title, year), FilmCatalogue.SplitYear(text));
}
