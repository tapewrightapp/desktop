using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapewright.Library;

namespace Tapewright.App.Library;

/// <summary>A tape as the Library screen shows it.</summary>
public sealed partial class TapeItem(Tape tape) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRecorded), nameof(IsVerified), nameof(RecordedOn), nameof(VerifiedOn), nameof(Summary))]
    public partial Tape Tape { get; set; } = tape;

    /// <summary>Gets or sets the user's own picture of the box, if there is one.</summary>
    [ObservableProperty]
    public partial Bitmap? Picture { get; set; }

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

    public string Summary => $"{Title}, {(IsVerified ? "verified" : IsRecorded ? "recorded, not verified" : "not recorded")}";

    private static string On(DateTimeOffset? time) =>
        time?.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;
}
