using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.Library;

namespace Tapewright.App.Library;

/// <summary>Which tapes to show.</summary>
public enum TapeFilter
{
    All,
    ToRecord,
    ToVerify,
    Verified,
    WishList,
}

/// <summary>A film the user could add, and how many copies they already have.</summary>
public sealed record FilmMatch(Film Film, int Copies)
{
    public string Have => Copies switch { 0 => string.Empty, 1 => "You have this", _ => $"You have {Copies}" };

    public string AddText => Copies == 0 ? "Add" : "Add another copy";
}

/// <summary>The user's tapes, and the films they can add.</summary>
public sealed partial class LibraryViewModel : ObservableObject, IDisposable
{
    private const int MostMatches = 6;

    private readonly TapeLibrary _library;
    private readonly FilmCatalogue? _catalogue;
    private readonly List<TapeItem> _all;
    private readonly ReleaseSearch _online;
    private string? _scanned;
    private string? _picked;
    private string _searched = string.Empty;

    public LibraryViewModel(string libraryPath, string cataloguePath, ReleaseSearch online)
    {
        _online = online;
        _library = new TapeLibrary(libraryPath);
        _catalogue = File.Exists(cataloguePath) ? new FilmCatalogue(cataloguePath) : null;
        _all = [.. _library.All().Select(Load)];
        Refresh();
        Selected = Tapes.FirstOrDefault();
    }

    /// <summary>Gets or sets what is typed. It finds tapes already owned and films to add.</summary>
    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    [ObservableProperty]
    public partial TapeFilter Filter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial TapeItem? Selected { get; set; }

    /// <summary>Gets or sets a scanned barcode that is waiting for its film.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Notice), nameof(HasNewBarcode), nameof(CanLookUp))]
    public partial string? NewBarcode { get; set; }

    /// <summary>Gets or sets a value indicating whether Remove has been pressed once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsRemoving { get; set; }

    public ObservableCollection<TapeItem> Tapes { get; } = [];

    public ObservableCollection<FilmMatch> Matches { get; } = [];

    /// <summary>Gets the VHS editions found online.</summary>
    public ObservableCollection<Release> Releases { get; } = [];

    [ObservableProperty]
    public partial string? ReleaseStatus { get; set; }

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial bool CanSearchEverywhere { get; set; }

    public bool HasSelected => Selected is not null;

    public bool HasMatches => Matches.Count > 0;

    public bool CanAddTyped => Query.Trim().Length > 0;

    public string AddTypedText => $"Add “{Query.Trim()}” as typed";

    /// <summary>Gets or sets what went wrong with an online lookup, if anything.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Notice))]
    public partial string? LookupProblem { get; set; }

    public bool HasNewBarcode => NewBarcode is not null;

    public bool CanLookUp => _scanned is not null;

    public string? Notice => NewBarcode is null
        ? null
        : LookupProblem ?? (_scanned is null
            ? $"Barcode {NewBarcode} will be saved with the film you choose. Check that your tape has the same one."
            : $"New barcode {NewBarcode}. Find its film, and Tapewright will know this tape next time.");

    public string RemoveText => IsRemoving ? "Press again to remove" : "Remove from library";

    private IEnumerable<TapeItem> Owned => _all.Where(t => t.Owned);

    public string Progress => Owned.Any()
        ? string.Create(
            CultureInfo.CurrentCulture,
            $"{Owned.Count(t => t.IsVerified)} of {Owned.Count()} verified, {Owned.Count(t => t.NeedsVerifying)} to verify, {Owned.Count(t => !t.IsRecorded)} to record")
        : "Search for a film to add your first tape.";

    public string EmptyText => _all.Count == 0 ? "Your tapes will appear here" : "No tapes match";

    public bool IsEmpty => Tapes.Count == 0;

    public void Dispose()
    {
        _library.Dispose();
        _catalogue?.Dispose();
    }

    /// <summary>Uses the user's own picture as the cover. Throws if it is not a picture.</summary>
    internal void SetCover(Stream picture)
    {
        if (Selected is not { } item)
        {
            return;
        }

        // Small enough to keep in the library, sharp enough for a large screen.
        using Bitmap small = Bitmap.DecodeToHeight(picture, 900);
        using var bytes = new MemoryStream();
        small.Save(bytes, new JpegBitmapEncoderOptions { Quality = 88 });
        _library.SetCover(item.Tape.Id, bytes.ToArray());
        item.Picture = Picture(bytes.ToArray());
    }

    internal void Export(TextWriter output) => TapeList.WriteCsv(_library.All(), output);

    /// <summary>Handles Enter. Barcode scanners type the number and then press it.</summary>
    [RelayCommand]
    private void Submit()
    {
        string typed = Query.Trim();
        if (typed.Length is < 8 or > 14 || !typed.All(char.IsAsciiDigit))
        {
            return;
        }

        Query = string.Empty;
        TapeItem? known = _all.FirstOrDefault(t => t.Tape.Barcode == typed);
        LookupProblem = null;
        _scanned = known is null ? typed : null;
        NewBarcode = _scanned;
        if (known is not null)
        {
            Filter = TapeFilter.All;
            Selected = known;
        }
    }

    /// <summary>Asks online which film the scanned barcode belongs to, and searches for it.</summary>
    [RelayCommand]
    private async Task LookUpAsync()
    {
        if (_scanned is not { } barcode)
        {
            return;
        }

        LookupProblem = null;
        ReleaseResults results = await _online.FindBarcodeAsync(barcode);
        if (_scanned != barcode)
        {
            return; // Another tape was scanned in the meantime.
        }

        if (results.Releases.Count > 0)
        {
            Query = results.Releases[0].Title;
        }
        else
        {
            LookupProblem = results.Problems.Count > 0
                ? string.Join(" ", results.Problems) + " Type the film's title instead."
                : $"No source knows {barcode}. Type the film's title instead.";
        }
    }

    [RelayCommand]
    private Task FindReleasesAsync() => FindAsync(false);

    [RelayCommand]
    private Task FindEverywhereAsync() => FindAsync(true);

    /// <summary>Uses an edition found online: its barcode, and its title to find the film.</summary>
    [RelayCommand]
    private void PickRelease(Release release)
    {
        // Sellers add words like "Vintage", and tapes sold abroad are listed as "Le roi lion (The Lion King)".
        string title = _catalogue?.Search(release.Title, 1).Count > 0 ? release.Title : _searched;
        _picked = title;
        NewBarcode = _scanned ?? release.Barcode;
        ClearReleases();
        Query = title;
    }

    private async Task FindAsync(bool international)
    {
        string typed = Query;
        string title = FilmCatalogue.SplitYear(typed).Title;
        if (title.Length == 0)
        {
            return;
        }

        ClearReleases();
        IsSearching = true;
        ReleaseStatus = "Searching…";
        ReleaseResults results = await _online.FindTitleAsync(title, international);
        if (Query != typed)
        {
            return; // Typing something else has already cleared the list.
        }

        IsSearching = false;
        _searched = title;
        foreach (Release release in results.Releases)
        {
            Releases.Add(release);
        }

        string count = results.Releases.Count switch { 0 => "No VHS editions found", 1 => "1 VHS edition", int n => $"{n} VHS editions" };
        ReleaseStatus = string.Join(" ", [$"{count}. Asked {string.Join(", ", results.Asked)}.", .. results.Problems]);
        CanSearchEverywhere = !international;
    }

    private void ClearReleases()
    {
        Releases.Clear();
        ReleaseStatus = null;
        IsSearching = false;
        CanSearchEverywhere = false;
    }

    [RelayCommand]
    private void AddFilm(FilmMatch match) => Added(_library.Add(match.Film, NewBarcode));

    [RelayCommand]
    private void AddTyped()
    {
        if (CanAddTyped)
        {
            (string title, int? year) = FilmCatalogue.SplitYear(Query);
            Added(_library.Add(title, year, NewBarcode));
        }
    }

    [RelayCommand]
    private void ToggleRecorded()
    {
        if (Selected is { } item)
        {
            _library.SetRecorded(item.Tape.Id, !item.IsRecorded);
            Reload(item);
        }
    }

    [RelayCommand]
    private void ToggleVerified()
    {
        if (Selected is { } item)
        {
            _library.SetVerified(item.Tape.Id, !item.IsVerified);
            Reload(item);
        }
    }

    [RelayCommand]
    private void Remove()
    {
        if (Selected is not { } item)
        {
            return;
        }

        if (!IsRemoving)
        {
            IsRemoving = true;
            return;
        }

        _library.Remove(item.Tape.Id);
        _all.Remove(item);
        Refresh();
        Selected = Tapes.FirstOrDefault();
    }

    partial void OnQueryChanged(string value)
    {
        ClearReleases();
        if (_scanned is null && value != _picked)
        {
            NewBarcode = null; // It belonged to the edition picked for another film.
        }

        Matches.Clear();
        if (value.Trim().Length > 1 && _catalogue is not null)
        {
            foreach (Film film in _catalogue.Search(value, MostMatches))
            {
                Matches.Add(new FilmMatch(film, _all.Count(t => t.Owned && t.Tape.FilmId == film.Id)));
            }
        }

        OnPropertyChanged(nameof(HasMatches));
        OnPropertyChanged(nameof(CanAddTyped));
        OnPropertyChanged(nameof(AddTypedText));
        Refresh();
    }

    partial void OnFilterChanged(TapeFilter value) => Refresh();

    partial void OnSelectedChanged(TapeItem? value) => IsRemoving = false;

    private static Bitmap Picture(byte[] image) => new(new MemoryStream(image));

    private TapeItem Load(Tape tape)
    {
        var item = new TapeItem(tape) { Picture = _library.Cover(tape.Id) is { } image ? Picture(image) : null };
        item.Edited += changed =>
        {
            _library.SaveDetails(changed.Tape);
            Refresh();
            Selected = changed;
        };
        return item;
    }

    private void Added(long id)
    {
        IReadOnlyList<Tape> sorted = _library.All();
        int index = sorted.Select(t => t.Id).ToList().IndexOf(id);
        _all.Insert(index, Load(sorted[index]));
        _scanned = null;
        NewBarcode = null;
        Query = string.Empty;
        Filter = TapeFilter.All;
        Refresh();
        Selected = _all[index];
    }

    private void Reload(TapeItem item)
    {
        item.Tape = _library.All().First(t => t.Id == item.Tape.Id);
        Refresh();
        Selected = item; // Stays open even if the filter now hides it.
    }

    private void Refresh()
    {
        string typed = FilmCatalogue.SplitYear(Query).Title;
        TapeItem? selected = Selected;
        Tapes.Clear();
        foreach (TapeItem item in _all.Where(t => Shows(t) && t.Title.Contains(typed, StringComparison.CurrentCultureIgnoreCase)))
        {
            Tapes.Add(item);
        }

        if (selected is not null && _all.Contains(selected))
        {
            Selected = selected;
        }

        foreach (string name in new[] { nameof(Progress), nameof(IsEmpty), nameof(EmptyText) })
        {
            OnPropertyChanged(name);
        }
    }

    private bool Shows(TapeItem item) => Filter switch
    {
        TapeFilter.ToRecord => item.Owned && !item.IsRecorded,
        TapeFilter.ToVerify => item.NeedsVerifying,
        TapeFilter.Verified => item.IsVerified,
        TapeFilter.WishList => !item.Owned,
        _ => true,
    };
}
