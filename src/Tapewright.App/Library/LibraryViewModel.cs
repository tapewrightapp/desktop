using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.Text.Json;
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
    private readonly BarcodeLookup _lookup;

    public LibraryViewModel(string libraryPath, string cataloguePath, BarcodeLookup lookup)
    {
        _lookup = lookup;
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
    [NotifyPropertyChangedFor(nameof(Notice), nameof(HasNewBarcode))]
    public partial string? NewBarcode { get; set; }

    /// <summary>Gets or sets a value indicating whether Remove has been pressed once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsRemoving { get; set; }

    public ObservableCollection<TapeItem> Tapes { get; } = [];

    public ObservableCollection<FilmMatch> Matches { get; } = [];

    public bool HasSelected => Selected is not null;

    public bool HasMatches => Matches.Count > 0;

    public bool CanAddTyped => Query.Trim().Length > 0;

    public string AddTypedText => $"Add “{Query.Trim()}” as typed";

    /// <summary>Gets or sets what went wrong with an online lookup, if anything.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Notice))]
    public partial string? LookupProblem { get; set; }

    public bool HasNewBarcode => NewBarcode is not null;

    public string? Notice => NewBarcode is null
        ? null
        : LookupProblem ?? $"New barcode {NewBarcode}. Find its film, and Tapewright will know this tape next time.";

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
        NewBarcode = known is null ? typed : null;
        if (known is not null)
        {
            Filter = TapeFilter.All;
            Selected = known;
        }
    }

    /// <summary>Searches with the title an online service has for the new barcode.</summary>
    [RelayCommand]
    private async Task LookUpAsync()
    {
        if (NewBarcode is not { } barcode)
        {
            return;
        }

        LookupProblem = null;
        try
        {
            string? title = await _lookup.FindTitleAsync(barcode);
            if (NewBarcode != barcode)
            {
                return; // Another tape was scanned in the meantime.
            }

            if (title is null)
            {
                LookupProblem = $"UPCitemdb does not know {barcode}. Type the film's title instead.";
            }
            else
            {
                Query = title;
            }
        }
        catch (HttpRequestException problem) when (problem.StatusCode == HttpStatusCode.TooManyRequests)
        {
            LookupProblem = "UPCitemdb allows 6 lookups a minute and 100 a day. Try again later, or type the title.";
        }
        catch (Exception problem) when (problem is HttpRequestException or TaskCanceledException or JsonException)
        {
            LookupProblem = "UPCitemdb could not be reached. Type the film's title instead.";
        }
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
