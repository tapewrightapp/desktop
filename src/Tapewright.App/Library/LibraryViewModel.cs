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
}

/// <summary>The user's tapes, and the films they can add.</summary>
public sealed partial class LibraryViewModel : ObservableObject, IDisposable
{
    private const int MostMatches = 6;

    private readonly TapeLibrary _library;
    private readonly FilmCatalogue? _catalogue;
    private readonly List<TapeItem> _all;

    public LibraryViewModel(string libraryPath, string cataloguePath)
    {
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

    /// <summary>Gets or sets a value indicating whether Remove has been pressed once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveText))]
    public partial bool IsRemoving { get; set; }

    public ObservableCollection<TapeItem> Tapes { get; } = [];

    public ObservableCollection<Film> Matches { get; } = [];

    public bool HasSelected => Selected is not null;

    public bool HasMatches => Matches.Count > 0;

    public bool CanAddTyped => Query.Trim().Length > 0;

    public string AddTypedText => $"Add “{Query.Trim()}” as typed";

    public string RemoveText => IsRemoving ? "Press again to remove" : "Remove from library";

    public int Verified => _all.Count(t => t.IsVerified);

    public int Recorded => _all.Count(t => t.IsRecorded);

    public int Total => _all.Count;

    public string Progress => Total == 0
        ? "Search for a film to add your first tape."
        : string.Create(CultureInfo.CurrentCulture, $"{Verified} of {Total} verified, {Recorded - Verified} to verify, {Total - Recorded} to record");

    public string EmptyText => Total == 0 ? "Your tapes will appear here" : "No tapes match";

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

    [RelayCommand]
    private void AddFilm(Film film) => Added(_library.Add(film));

    [RelayCommand]
    private void AddTyped()
    {
        if (CanAddTyped)
        {
            (string title, int? year) = FilmCatalogue.SplitYear(Query);
            Added(_library.Add(title, year));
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
                Matches.Add(film);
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

    private TapeItem Load(Tape tape) =>
        new(tape) { Picture = _library.Cover(tape.Id) is { } image ? Picture(image) : null };

    private void Added(long id)
    {
        Query = string.Empty;
        Filter = TapeFilter.All;
        if (_all.All(t => t.Tape.Id != id))
        {
            IReadOnlyList<Tape> sorted = _library.All();
            int index = sorted.Select(t => t.Id).ToList().IndexOf(id);
            _all.Insert(index, Load(sorted[index]));
            Refresh();
        }

        Selected = _all.First(t => t.Tape.Id == id);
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

        foreach (string name in new[] { nameof(Progress), nameof(Verified), nameof(Recorded), nameof(Total), nameof(IsEmpty), nameof(EmptyText) })
        {
            OnPropertyChanged(name);
        }
    }

    private bool Shows(TapeItem item) => Filter switch
    {
        TapeFilter.ToRecord => !item.IsRecorded,
        TapeFilter.ToVerify => item.IsRecorded && !item.IsVerified,
        TapeFilter.Verified => item.IsVerified,
        _ => true,
    };
}
