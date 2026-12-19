using Microsoft.Data.Sqlite;

namespace Tapewright.Library.Tests;

public sealed class FilmCatalogueTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();
    private readonly FilmCatalogue _films;

    public FilmCatalogueTests()
    {
        // The same tables as tools/build-catalogue.py makes.
        using (var db = new SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            db.Open();
            using SqliteCommand command = db.CreateCommand();
            command.CommandText = """
                CREATE TABLE film (id INTEGER PRIMARY KEY, title TEXT, year INTEGER, kind TEXT,
                    imdb TEXT, tmdb INTEGER, minutes INTEGER, fame INTEGER);
                CREATE VIRTUAL TABLE film_search USING fts5(title, content='film', content_rowid='id',
                    tokenize='unicode61 remove_diacritics 2', prefix='2 3');
                INSERT INTO film VALUES
                    (1, 'Titanic', 1997, 'film', 'tt1', 1, 194, 100), (2, 'Titanic', 1953, 'film', 'tt2', 2, 98, 20),
                    (3, 'Raise the Titanic', 1980, 'film', 'tt3', NULL, NULL, 200), (4, 'Amélie', 2001, 'film', 'tt4', 4, 122, 90),
                    (5, 'Space: 1999', 1975, 'tv', 'tt5', NULL, NULL, 30);
                INSERT INTO film_search (film_search) VALUES ('rebuild');
                """;
            command.ExecuteNonQuery();
        }

        _films = new FilmCatalogue(_path);
    }

    public void Dispose()
    {
        _films.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    [Theory]
    [InlineData("titanic", "tt1 tt2 tt3")]
    [InlineData("Titanic (1953)", "tt2")]
    [InlineData("tita", "tt3 tt1 tt2")]
    [InlineData("amelie", "tt4")]
    [InlineData("space 1999", "tt5")]
    [InlineData("\"; DROP TABLE film; *", "")]
    [InlineData("?!", "")]
    public void Finds_films_best_match_first(string typed, string expected) =>
        Assert.Equal(expected, string.Join(' ', _films.Search(typed, 6).Select(f => f.Imdb)));
}
