using Avalonia;
using Avalonia.Media.Imaging;
using Tapewright.App.Library;
using Tapewright.Library;

namespace Tapewright.App.Tests;

public sealed class LibraryViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tapewright-tests-").FullName;
    private LibraryViewModel _screen;

    public LibraryViewModelTests() => _screen = Open();

    public void Dispose()
    {
        _screen.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void A_scanned_barcode_is_remembered_for_next_time()
    {
        Scan("012345678905");
        Assert.Contains("012345678905", _screen.Notice);

        Add("Aladdin 1992");
        Assert.Null(_screen.Notice);
        Add("Mulan 1998");
        Scan("012345678905");

        Assert.Equal("Aladdin", _screen.Selected?.Title);
        Assert.Null(_screen.Notice);
    }

    [Fact]
    public async Task An_unknown_barcode_explains_itself_and_is_kept()
    {
        Scan("012345678905");
        await _screen.IdentifyAsync("012345678905");

        Assert.Contains("Shop could not be reached", _screen.Notice);
        Assert.Equal("012345678905", _screen.NewBarcode);
    }

    [Fact]
    public async Task Choosing_an_edition_fills_in_the_tape()
    {
        Add("Toy Story 1995");
        TapeItem tape = _screen.Selected!;
        await _screen.ShowEditionsAsync(tape, TimeSpan.Zero);
        _screen.ChooseEditionCommand.Execute(Assert.Single(_screen.Editions));
        Assert.Empty(_screen.Editions);

        Reopen();
        tape = _screen.Selected!;
        Assert.Equal(("786936670332", "Special Edition", "2000"), (tape.Barcode, tape.Edition, tape.Released));
        await _screen.ShowEditionsAsync(tape, TimeSpan.Zero);
        Assert.Null(_screen.EditionStatus); // Nothing to ask once the barcode is known.
    }

    [Fact]
    public void Each_list_shows_the_right_tapes()
    {
        Add("Wanted");
        _screen.Selected!.Owned = false;
        Add("Waiting");
        Add("Recorded");
        _screen.ToggleRecordedCommand.Execute(null);
        Add("Checked");
        _screen.ToggleVerifiedCommand.Execute(null);

        Assert.Equal(["Waiting"], Titles(TapeFilter.ToRecord));
        Assert.Equal(["Recorded"], Titles(TapeFilter.ToVerify));
        Assert.Equal(["Checked"], Titles(TapeFilter.Verified));
        Assert.Equal(["Wanted"], Titles(TapeFilter.WishList));
        Assert.StartsWith("1 of 3 verified", _screen.Progress);
    }

    [Fact]
    public void A_large_collection_is_shown_in_parts()
    {
        for (int i = 0; i < 130; i++)
        {
            Add($"Tape {i}");
        }

        Assert.Equal((120, "Show more (10 left)"), (_screen.Tapes.Count, _screen.MoreText));
        _screen.ShowMoreCommand.Execute(null);
        Assert.Equal((130, (string?)null), (_screen.Tapes.Count, _screen.MoreText));
    }

    [Fact]
    public void A_new_tape_is_the_one_to_record()
    {
        var wanted = new List<(string, bool)>();
        _screen.RecordWanted += (tape, now) => wanted.Add((tape.Title, now));
        Add("Mulan 1998");
        _screen.Selected!.Owned = false;
        _screen.RecordCommand.Execute(null);

        Assert.Equal([("Mulan", false), ("Mulan", true)], wanted);
        Assert.True(_screen.Selected.Owned);
    }

    [Fact]
    public void Details_are_saved_at_once()
    {
        Add("Aladdin 1992");
        _screen.Selected!.Shelf = " Box 3 ";
        _screen.Selected.Released = "1993";

        Reopen();

        Assert.Equal("Box 3", _screen.Selected?.Shelf);
        Assert.Equal("1993", _screen.Selected?.Released);
    }

    [Fact]
    public void Removing_needs_a_second_press()
    {
        Add("Aladdin 1992");

        _screen.RemoveCommand.Execute(null);
        Assert.Single(_screen.Tapes);
        _screen.RemoveCommand.Execute(null);
        Assert.Empty(_screen.Tapes);
    }

    [Fact]
    public void Own_pictures_become_covers_and_bad_files_are_refused()
    {
        AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();
        Add("Aladdin 1992");
        Assert.ThrowsAny<Exception>(() => _screen.SetCover(new MemoryStream([1, 2, 3])));
        Assert.Null(_screen.Selected!.Picture);

        using (FileStream logo = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "logo.png")))
        {
            _screen.SetCover(logo);
        }

        Reopen();
        Assert.Equal(900, _screen.Selected!.Picture!.PixelSize.Height);

        // A pasted picture is kept the same way, and removing it brings back the drawn cover.
        using (var pasted = new WriteableBitmap(new PixelSize(300, 450), new Vector(96, 96)))
        {
            _screen.SetCover(pasted);
        }

        Assert.True(_screen.Selected!.HasPicture);
        _screen.RemoveCoverCommand.Execute(null);
        Assert.False(_screen.Selected.HasPicture);
        Reopen();
        Assert.Null(_screen.Selected!.Picture);
    }

    private LibraryViewModel Open() => new(Path.Combine(_folder, "library.db"), "no film list", new Shop());

    private void Reopen()
    {
        _screen.Dispose();
        _screen = Open();
    }

    private void Add(string title)
    {
        _screen.Query = title;
        _screen.AddTypedCommand.Execute(null);
    }

    private void Scan(string barcode)
    {
        _screen.Query = barcode;
        _screen.SubmitCommand.Execute(null);
    }

    private sealed class Shop : IReleaseSource
    {
        public string Name => "Shop";

        public Task<IReadOnlyList<Release>> FindTitleAsync(string title, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<Release>>([new("Toy Story", "Special Edition", 2000, "786936670332", "Disney")]);

        public Task<IReadOnlyList<Release>> FindBarcodeAsync(string barcode, CancellationToken cancel) =>
            throw new HttpRequestException("No internet");
    }

    private List<string> Titles(TapeFilter filter)
    {
        _screen.Filter = filter;
        return [.. _screen.Tapes.Select(t => t.Title)];
    }
}
