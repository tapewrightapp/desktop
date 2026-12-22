using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapewright.App.Conversions;
using Tapewright.Library;

namespace Tapewright.App.Library;

/// <summary>A tape as the Library screen shows it.</summary>
public sealed partial class TapeItem(Tape tape) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRecorded), nameof(IsVerified), nameof(RecordedOn), nameof(VerifiedOn), nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(Owned), nameof(Released), nameof(Barcode), nameof(Edition), nameof(Shelf), nameof(State), nameof(NeedsVerifying), nameof(BackedUpText))]
    public partial Tape Tape { get; set; } = tape;

    /// <summary>Gets or sets the user's own picture of the box, if there is one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture))]
    public partial Bitmap? Picture { get; set; }

    public bool HasPicture => Picture is not null;

    /// <summary>Gets or sets what the checks of its files found, if it was recorded with Tapewright.</summary>
    [ObservableProperty]
    public partial ReportItem? Report { get; set; }

    public string Title => Tape.Title;

    public int? Year => Tape.Year;

    public string Details => string.Join("  ·  ", new[]
    {
        Tape.Year?.ToString(CultureInfo.InvariantCulture),
        Tape.Minutes is { } m ? $"{m} min" : null,
    }.OfType<string>());

    public bool IsRecorded => Tape.Recorded is not null;

    public bool IsVerified => Tape.Verified is not null;

    public string RecordedOn => On(Tape.Recorded);

    public string VerifiedOn => On(Tape.Verified);

    public string? BackedUpText => Tape.BackedUp is { } at ? $"Backed up {On(at)}" : IsRecorded ? "Not backed up" : null;

    public string Summary => $"{Title}, {State}";

    /// <summary>Gets the tape's progress in a word or two.</summary>
    public string State =>
        IsVerified ? "Verified" : IsRecorded ? "Recorded, not verified" : Owned ? "To record" : "On your wish list";

    public bool NeedsVerifying => IsRecorded && !IsVerified;

    public bool Owned
    {
        get => Tape.Owned;
        set => Edit(Tape with { Owned = value });
    }

    public string Released
    {
        get => Tape.Released?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        set => Edit(Tape with { Released = int.TryParse(value, out int year) && year is > 1950 and < 2100 ? year : null });
    }

    public string Barcode
    {
        get => Tape.Barcode ?? string.Empty;
        set => Edit(Tape with { Barcode = Written(value) });
    }

    public string Edition
    {
        get => Tape.Edition ?? string.Empty;
        set => Edit(Tape with { Edition = Written(value) });
    }

    public string Shelf
    {
        get => Tape.Shelf ?? string.Empty;
        set => Edit(Tape with { Shelf = Written(value) });
    }

    /// <summary>Raised after the user changes something that should be saved.</summary>
    internal event Action<TapeItem>? Edited;

    /// <summary>Makes this tape the given edition, keeping a year the user already wrote.</summary>
    internal void Use(Release release) => Edit(Tape with
    {
        Barcode = release.Barcode.Length > 0 ? release.Barcode : Tape.Barcode,
        Edition = release.Edition,
        Released = Tape.Released ?? (release.Year == Tape.Year ? null : release.Year),
    });

    private static string? Written(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void Edit(Tape changed)
    {
        if (changed != Tape)
        {
            Tape = changed;
            Edited?.Invoke(this);
        }
    }

    private static string On(DateTimeOffset? time) =>
        time?.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;
}
