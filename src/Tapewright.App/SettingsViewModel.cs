using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Tapewright.App;

/// <summary>Every choice the user can make. Each is saved at once.</summary>
public sealed partial class SettingsViewModel(string path) : ObservableObject
{
    /// <summary>Gets all choices.</summary>
    public AppSettings Current { get; private set; } = AppSettings.Load(path);

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>Changes choices for as long as this program runs, without saving them.</summary>
    internal void UseOnce(Func<AppSettings, AppSettings> change) => Current = change(Current);

    public string Folder
    {
        get => Current.Folder;
        set => Change(Current with { Folder = value });
    }

    /// <summary>Gets or sets a value indicating whether the advanced encoder settings are in view.</summary>
    public bool ShowAdvanced
    {
        get => Current.ShowAdvanced;
        set => Change(Current with { ShowAdvanced = value });
    }

    /// <summary>Gets or sets the codecs and how they are tuned.</summary>
    public Core.Conversion.EncodingOptions Encoding
    {
        get => Current.Encoding;
        set => Change(Current with { Encoding = value });
    }

    /// <summary>Gets or sets what the strip below the picture shows.</summary>
    public Instrument Instrument
    {
        get => Current.Instrument;
        set => Change(Current with { Instrument = value });
    }

    /// <summary>Gets or sets how the user likes to watch.</summary>
    public Watching.WatchSettings Watch
    {
        get => Current.Watch;
        set => Change(Current with { Watch = value });
    }

    /// <summary>Gets or sets where checked copies of the masters go, or null for nowhere.</summary>
    public string? BackupFolder
    {
        get => Current.BackupFolder;
        set => Change(Current with { BackupFolder = value });
    }

    public bool HasBackupFolder => Current.BackupFolder is not null;

    public string BackupText => Current.BackupFolder ?? "Not set. Choose another disk or a network folder to keep a second copy of each new master.";

    /// <summary>Gets or sets a value indicating whether a master and copies are made from each recording.</summary>
    public bool MakeFiles
    {
        get => Current.MakeFiles;
        set => Change(Current with { MakeFiles = value });
    }

    /// <summary>Gets what happens after a recording, in words.</summary>
    public string FilesText => !MakeFiles ? "Keeps only the recording."
        : Current.MakesFiles ? "Ready soon after the tape ends."
        : "Nothing to make is turned on in Settings.";

    public bool HasCopies => MakeFiles && (Current.WholeTape || Current.MovieOnly);

    public bool CanFill => HasCopies && Current.Upscale;

    public bool StopAtEnd
    {
        get => Current.StopAtEnd;
        set => Change(Current with { StopAtEnd = value });
    }

    /// <summary>Gets or sets a value indicating whether to say when the VCR could give better sound or video.</summary>
    public bool VcrAdvice
    {
        get => Current.VcrAdvice;
        set => Change(Current with { VcrAdvice = value, KnowsNoiseReduction = false });
    }

    /// <summary>Gets a value indicating whether to mention the VCR's own noise reduction.</summary>
    public bool ShowNoiseReductionAdvice => Current is { VcrAdvice: true, KnowsNoiseReduction: false };

    [RelayCommand]
    private void HideNoiseReductionAdvice() => Change(Current with { KnowsNoiseReduction = true });

    public bool LookUpOnline
    {
        get => Current.LookUpOnline;
        set => Change(Current with { LookUpOnline = value });
    }

    /// <summary>Gets or sets a value indicating whether anonymous statistics are sent.</summary>
    public bool SendStatistics
    {
        get => Current.SendStatistics == true;
        set => Change(Current with { SendStatistics = value, InstallId = value ? Current.InstallId ?? Guid.NewGuid().ToString("N") : null });
    }

    /// <summary>Gets a value indicating whether this build has statistics at all.</summary>
    public bool HasStatistics => Statistics?.IsAvailable == true;

    /// <summary>Gets or sets what sends the statistics.</summary>
    internal Statistics? Statistics { get; set; }

    /// <summary>Gets or sets what counts the tapes in the library.</summary>
    internal Func<int> TapeCount { get; set; } = () => 0;

    public bool SearchAbroad
    {
        get => Current.SearchAbroad;
        set => Change(Current with { SearchAbroad = value });
    }

    public bool Master
    {
        get => Current.Master;
        set => Change(Current with { Master = value });
    }

    public bool TrimEnds
    {
        get => Current.TrimEnds;
        set => Change(Current with { TrimEnds = value });
    }

    public bool CheckTiming
    {
        get => Current.CheckTiming;
        set => Change(Current with { CheckTiming = value });
    }

    public bool CleanUp
    {
        get => Current.CleanUp;
        set => Change(Current with { CleanUp = value });
    }

    public bool Crop
    {
        get => Current.Crop;
        set => Change(Current with { Crop = value });
    }

    public bool Film
    {
        get => Current.Film;
        set => Change(Current with { Film = value });
    }

    public bool Upscale
    {
        get => Current.Upscale;
        set => Change(Current with { Upscale = value });
    }

    public bool FillWidescreen
    {
        get => Current.FillWidescreen;
        set => Change(Current with { FillWidescreen = value });
    }

    public bool WholeTape
    {
        get => Current.WholeTape;
        set => Change(Current with { WholeTape = value });
    }

    public bool MovieOnly
    {
        get => Current.MovieOnly;
        set => Change(Current with { MovieOnly = value });
    }

    public bool UseNvidia
    {
        get => Current.UseNvidia;
        set => Change(Current with { UseNvidia = value });
    }

    /// <summary>Gets or sets a value indicating whether the FFmpeg in use can work with an NVIDIA card at all.</summary>
    [ObservableProperty]
    public partial bool CanUseNvidia { get; set; } = true;

    public bool ShowDetails
    {
        get => Current.ShowDetails;
        set => Change(Current with { ShowDetails = value });
    }

    /// <summary>Gets or sets the program that plays recordings and copies, or null for the one Windows uses.</summary>
    public string? Player
    {
        get => Current.Player;
        set => Change(Current with { Player = value });
    }

    public string PlayerText => Current.Player is { } player ? Path.GetFileNameWithoutExtension(player) : "The video player Windows uses";

    [RelayCommand]
    private void ForgetPlayer() => Player = null;

    /// <summary>Puts every choice back to how it started, except the folders and the answer about statistics.</summary>
    [RelayCommand]
    private void Reset() => Change(new AppSettings { Folder = Current.Folder, BackupFolder = Current.BackupFolder, Watch = Current.Watch, Player = Current.Player, SendStatistics = Current.SendStatistics, InstallId = Current.InstallId });

    [RelayCommand]
    private void StopBackups() => BackupFolder = null;

    private void Change(AppSettings settings)
    {
        if (settings == Current)
        {
            return;
        }

        Current = settings;
        Problem = null;
        try
        {
            settings.Save(path);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Problem = $"Your choice could not be saved. {problem.Message}";
        }

        OnPropertyChanged(string.Empty);
    }
}
