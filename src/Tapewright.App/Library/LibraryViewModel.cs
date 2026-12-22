using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.App.Conversions;
using Tapewright.Core.Conversion;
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
    private const int MostMatches = 6, MostTapes = 120;

    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.6);

    private readonly TapeLibrary _library;
    private readonly FilmCatalogue? _catalogue;
    private readonly List<TapeItem> _all;
    private readonly ReleaseSearch _online;
    private readonly bool _ready;
    private Release? _identified;
    private int _shown = MostTapes;

    /// <summary>Gets or sets the user's choices. Without them, everything is on.</summary>
    internal SettingsViewModel? Settings { get; set; }

    /// <summary>Happens when a tape should be the one to record. The second value says whether to go there now.</summary>
    internal event Action<Tape, bool>? RecordWanted;

    /// <summary>Gets how many tapes there are.</summary>
    internal int Count => _all.Count;

    private bool IsOnline => Settings?.Current.LookUpOnline != false;

    public LibraryViewModel(string libraryPath, string cataloguePath, params IReadOnlyList<IReleaseSource> sources)
    {
        _library = new TapeLibrary(libraryPath);
        _catalogue = File.Exists(cataloguePath) ? new FilmCatalogue(cataloguePath) : null;
        _online = new ReleaseSearch(sources, _catalogue, _library);
        _all = [.. _library.All().Select(Load)];
        Refresh();
        Selected = Tapes.FirstOrDefault();
        _ready = true;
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

    /// <summary>Gets the VHS editions the selected tape could be.</summary>
    public ObservableCollection<Release> Editions { get; } = [];

    /// <summary>Gets the editions that little is known about, which are listed only if the user asks.</summary>
    public ObservableCollection<Release> LessCertain { get; } = [];

    [ObservableProperty]
    public partial string? EditionStatus { get; set; }

    /// <summary>Gets or sets which sources did not answer, and why.</summary>
    [ObservableProperty]
    public partial string? EditionProblems { get; set; }

    /// <summary>Gets or sets the button that shows <see cref="LessCertain"/>, if there are any.</summary>
    [ObservableProperty]
    public partial string? LessCertainText { get; set; }

    [ObservableProperty]
    public partial bool CanLookAbroad { get; set; }

    /// <summary>Gets or sets the button that lists more tapes, if there are more.</summary>
    [ObservableProperty]
    public partial string? MoreText { get; set; }

    public bool HasSelected => Selected is not null;

    public bool HasMatches => Matches.Count > 0;

    public bool CanAddTyped => Query.Trim().Length > 0;

    public string AddTypedText => $"Add “{Query.Trim()}” as typed";

    /// <summary>Gets or sets what went wrong with an online lookup, if anything.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Notice))]
    public partial string? LookupProblem { get; set; }

    /// <summary>Gets how useful each online source has been.</summary>
    public string SourceText => _library.Sources() is { Count: > 0 } facts
        ? string.Join('\n', facts.Select(f => string.Create(
            CultureInfo.CurrentCulture,
            $"{f.Source}: asked {f.Asked} times, {f.Found} editions, {f.OnlyHere} found nowhere else, usually {f.TypicalMs / 1000.0:0.0} s{(f.Failed > 0 ? $", no answer {f.Failed} times" : string.Empty)}")))
        : "No online source has been asked yet.";

    public bool HasNewBarcode => NewBarcode is not null;

    public string? Notice => NewBarcode is null
        ? null
        : LookupProblem ?? $"New barcode {NewBarcode}. Choose its film, and Tapewright will know this tape next time.";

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

    /// <summary>Uses a picture from the clipboard or a drop as the cover.</summary>
    internal void SetCover(Bitmap picture)
    {
        using var bytes = new MemoryStream();
        picture.Save(bytes, new PngBitmapEncoderOptions());
        bytes.Position = 0;
        SetCover(bytes);
    }

    /// <summary>Goes back to the cover drawn from the title.</summary>
    [RelayCommand]
    private void RemoveCover()
    {
        if (Selected is { } item)
        {
            _library.RemoveCover(item.Tape.Id);
            item.Picture = null;
        }
    }

    internal void Export(TextWriter output) => TapeList.WriteCsv(_library.All(), output);

    /// <summary>Gets the tapes the user owns, for choosing which one to record.</summary>
    internal IReadOnlyList<Tape> Recordable => [.. Owned.Select(t => t.Tape)];

    /// <summary>Gets every tape, also those on the wish list, in title order.</summary>
    internal IReadOnlyList<TapeItem> Everything => _all;

    /// <summary>Adds a tape by title, with the facts of the best known film of that name if there is one.</summary>
    internal Tape Add(string text)
    {
        (string title, int? year) = FilmCatalogue.SplitYear(text);
        Film? film = _catalogue?.Search(text, MostMatches).FirstOrDefault(f =>
            f.Title.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) || (f.Title.Equals(title, StringComparison.OrdinalIgnoreCase) && (year is null || f.Year == year)));
        Added(film is null ? _library.Add(title, year) : _library.Add(film));
        return Selected!.Tape;
    }

    /// <summary>Marks a tape as recorded once its files are finished.</summary>
    internal void MarkRecorded(long id, TapeReport report)
    {
        if (_all.FirstOrDefault(t => t.Tape.Id == id) is { } item)
        {
            _library.SetRecorded(id, true);
            _library.AddEvidence(id, report.ToJson());
            item.Tape = _library.All().First(t => t.Id == id);
            item.Report = new ReportItem(report);
            Refresh();
        }
    }

    /// <summary>Takes the mark off a tape whose only recording turned out to be a part of it.</summary>
    internal void MarkNotRecorded(long id)
    {
        if (_all.FirstOrDefault(t => t.Tape.Id == id) is { } item)
        {
            _library.SetRecorded(id, false);
            item.Tape = _library.All().First(t => t.Id == id);
            item.Report = null;
            Refresh();
        }
    }

    /// <summary>Reads a tape again that another Tapewright has marked.</summary>
    internal void ReadAgain(long id)
    {
        if (_all.FirstOrDefault(t => t.Tape.Id == id) is { } item && _library.All().FirstOrDefault(t => t.Id == id) is { } now)
        {
            item.Tape = now;
            item.Report = _library.Evidence(id) is { } json && TapeReport.Parse(json) is { } report ? new ReportItem(report) : null;
            Refresh();
        }
    }

    /// <summary>Marks a tape as backed up once the copy of its master has been checked.</summary>
    internal void MarkBackedUp(long id)
    {
        if (_all.FirstOrDefault(t => t.Tape.Id == id) is { } item)
        {
            _library.SetBackedUp(id);
            item.Tape = _library.All().First(t => t.Id == id);
        }
    }

    /// <summary>Finds the tape that a recording's file name belongs to.</summary>
    internal Tape? FindFor(string fileName) =>
        _all.Select(t => t.Tape).FirstOrDefault(t => fileName.StartsWith(t.PlexName, StringComparison.OrdinalIgnoreCase))
        ?? _all.Select(t => t.Tape).OrderByDescending(t => t.Title.Length)
            .FirstOrDefault(t => fileName.StartsWith(t.Title, StringComparison.OrdinalIgnoreCase));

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
        _identified = null;
        NewBarcode = known is null ? typed : null;
        if (known is not null)
        {
            Filter = TapeFilter.All;
            Selected = known;
        }
        else
        {
            _ = IdentifyAsync(typed);
        }
    }

    /// <summary>Uses the edition the user recognised as theirs.</summary>
    [RelayCommand]
    private void ChooseEdition(Release release)
    {
        ClearEditions();
        Selected?.Use(release);
    }

    [RelayCommand]
    private void ShowLessCertain()
    {
        foreach (Release release in LessCertain)
        {
            Editions.Add(release);
        }

        LessCertainText = null;
    }

    /// <summary>Looks for tapes sold outside the US too.</summary>
    [RelayCommand]
    private Task LookAbroadAsync() =>
        Selected is { } item ? ShowEditionsAsync(item, TimeSpan.Zero, abroad: true) : Task.CompletedTask;

    /// <summary>Asks which film a new barcode belongs to, and searches for it.</summary>
    internal async Task IdentifyAsync(string barcode)
    {
        ReleaseResults results = await _online.FindBarcodeAsync(barcode, IsOnline);
        if (NewBarcode != barcode || Query.Length > 0)
        {
            return; // The user has moved on.
        }

        if (results.Releases.Count > 0)
        {
            _identified = results.Releases[0];
            Query = _identified.Title;
        }
        else
        {
            LookupProblem = string.Join(" ", [.. results.Problems, $"Type the film's title, and Tapewright will know {barcode} next time."]);
        }
    }

    /// <summary>Lists the VHS editions of a tape that has no barcode yet.</summary>
    internal async Task ShowEditionsAsync(TapeItem item, TimeSpan wait, bool abroad = false)
    {
        ClearEditions();
        abroad |= Settings?.Current.SearchAbroad == true;
        if (item.Barcode.Length > 0)
        {
            return;
        }

        if (!_online.CanSearch(abroad, IsOnline))
        {
            CanLookAbroad = IsOnline && !abroad && _online.CanSearch(abroad: true);
            return;
        }

        // Browsing through the tapes should not use up the sources' daily limits.
        await Task.Delay(wait);
        if (Selected != item)
        {
            return;
        }

        EditionStatus = "Finding the VHS editions…";
        ReleaseResults results = await _online.FindTitleAsync(item.Title, abroad, item.Tape.Year, item.Tape.FilmId, IsOnline);
        OnPropertyChanged(nameof(SourceText));
        if (Selected != item || item.Barcode.Length > 0)
        {
            return;
        }

        foreach (Release release in results.Releases)
        {
            (release.IsLikely ? Editions : LessCertain).Add(release);
        }

        CanLookAbroad = !abroad;
        LessCertainText = LessCertain.Count switch
        {
            0 => null,
            1 => "Show 1 less certain match",
            int many => $"Show {many} less certain matches",
        };
        EditionStatus = Editions.Count > 0
            ? "Which one is yours? Match the barcode on the box."
            : results.Problems.Count == 0 ? "No VHS edition found. You can type or scan the barcode on the box."
            : "No VHS edition found yet, because some of the sources are busy. You can type or scan the barcode on the box, or leave it for later.";
        EditionProblems = results.Problems.Count == 0 ? null : string.Join('\n', results.Problems);
    }

    private void ClearEditions()
    {
        Editions.Clear();
        LessCertain.Clear();
        LessCertainText = null;
        CanLookAbroad = false;
        EditionStatus = EditionProblems = null;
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
    private void Record()
    {
        if (Selected is { } item)
        {
            item.Owned = true; // It is in the VCR.
            RecordWanted?.Invoke(item.Tape, true);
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

    [RelayCommand]
    private void ShowMore()
    {
        _shown += MostTapes;
        Refresh();
    }

    partial void OnQueryChanged(string value)
    {
        _shown = MostTapes;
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

    partial void OnFilterChanged(TapeFilter value)
    {
        _shown = MostTapes;
        Refresh();
    }

    /// <summary>Looks up the editions of the tape chosen when the app started, now that the Library is shown.</summary>
    internal void Opened()
    {
        if (Selected is { } item && EditionStatus is null && Editions.Count == 0)
        {
            _ = ShowEditionsAsync(item, Pause);
        }
    }

    partial void OnSelectedChanged(TapeItem? value)
    {
        IsRemoving = false;
        if (value is null)
        {
            ClearEditions();
        }
        else if (_ready)
        {
            _ = ShowEditionsAsync(value, Pause);
        }
    }

    private static Bitmap Picture(byte[] image) => new(new MemoryStream(image));

    private TapeItem Load(Tape tape)
    {
        var item = new TapeItem(tape)
        {
            Picture = Avalonia.Application.Current is not null && _library.Cover(tape.Id) is { } image ? Picture(image) : null,
            Report = _library.Evidence(tape.Id) is { } json && TapeReport.Parse(json) is { } report ? new ReportItem(report) : null,
        };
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
        Release? scanned = NewBarcode is null ? null : _identified;
        _identified = null;
        NewBarcode = null;
        Query = string.Empty;
        Filter = TapeFilter.All;
        Refresh();
        Selected = _all[index];
        if (scanned is not null)
        {
            Selected.Use(scanned);
        }

        RecordWanted?.Invoke(Selected.Tape, false);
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
        TapeItem[] found = [.. _all.Where(t => Shows(t) && t.Title.Contains(typed, StringComparison.CurrentCultureIgnoreCase))];
        foreach (TapeItem item in found.Take(_shown))
        {
            Tapes.Add(item);
        }

        // Drawing thousands of covers at once takes many seconds.
        MoreText = found.Length > _shown ? string.Create(CultureInfo.CurrentCulture, $"Show more ({found.Length - _shown:N0} left)") : null;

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
