using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.Core;

namespace Tapewright.App;

/// <summary>Finds FFmpeg on this computer, and offers to get it if there is none that works.</summary>
public sealed partial class SetupViewModel(FfmpegSetup setup, HttpClient http, FfmpegPackage package) : ObservableObject
{
    /// <summary>Happens when there is an FFmpeg to use, or another one than before.</summary>
    public event Action? Ready;

    /// <summary>Happens when what the FFmpeg in use can do is known.</summary>
    public event Action? Described;

    [ObservableProperty]
    public partial bool IsNeeded { get; set; } = setup.Find() is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    public partial bool IsLooking { get; set; }

    [ObservableProperty]
    public partial double Percent { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; } = Offer("Tapewright needs FFmpeg, a free program that handles the video.", package);

    /// <summary>Gets or sets which FFmpeg is in use, in words.</summary>
    [ObservableProperty]
    public partial string InUse { get; set; } = "Looking for FFmpeg…";

    /// <summary>Gets a value indicating whether the recommended edition is in use.</summary>
    public bool IsRecommended => setup.IsRecommended;

    public string DownloadText { get; } = $"Download the recommended one ({package.Megabytes} MB)";

    public bool CanStart => !IsDownloading && !IsLooking;

    /// <summary>Gets what is told whether a download worked.</summary>
    internal Action<bool>? Downloaded { get; init; }

    /// <summary>Gets how the copies on this computer are found.</summary>
    internal Func<Task<IReadOnlyList<InstalledFfmpeg>>> Search { get; init; } = () => InstalledFfmpeg.FindAllAsync();

    /// <summary>Gets how one copy is checked.</summary>
    internal Func<string, Task<InstalledFfmpeg?>> Check { get; init; } = program => InstalledFfmpeg.CheckAsync(program);

    /// <summary>Looks for FFmpeg if none has been set up, and describes the one in use.</summary>
    public async Task StartAsync()
    {
        if (setup.Find() is null)
        {
            await LookAsync(setup.UseFound);
        }
        else
        {
            await DescribeAsync();
        }
    }

    /// <summary>Uses a copy the user points to, if it works.</summary>
    public async Task ChooseAsync(string program)
    {
        InstalledFfmpeg? copy = await Check(program);
        if (copy?.IsUsable == true)
        {
            setup.Choose(program);
            await FinishAsync();
            return;
        }

        string problem = Problem("That FFmpeg", copy);
        Text = Offer(problem, package);
        if (!IsNeeded)
        {
            InUse = $"{problem} Still using {setup.Find()}";
        }
    }

    /// <summary>Compares all copies, also those Tapewright downloaded, and uses the best one from now on.</summary>
    [RelayCommand]
    private Task FindBestAsync() => LookAsync(setup.Choose);

    private async Task LookAsync(Action<string> use)
    {
        IsLooking = true;
        Text = InUse = "Looking for FFmpeg on this computer…";
        try
        {
            List<InstalledFfmpeg> found = [.. await Search()];
            foreach (string own in setup.Own.Where(own => !found.Exists(f => f.Program.Equals(own, StringComparison.OrdinalIgnoreCase))))
            {
                if (await Check(own) is { } copy)
                {
                    found.Add(copy);
                }
            }

            if (InstalledFfmpeg.Best(found) is { } best)
            {
                use(best.Program);
                await FinishAsync();
            }
            else if (setup.Find() is not null)
            {
                await DescribeAsync();
            }
            else
            {
                Text = Offer(
                    found.Count == 0
                        ? "Tapewright needs FFmpeg, a free program that handles the video, and could not find it on this computer."
                        : Problem("The FFmpeg on this computer", found.MaxBy(f => f.Codecs)),
                    package);
                InUse = "None yet.";
            }
        }
        finally
        {
            IsLooking = false;
        }
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        IsDownloading = true;
        string before = InUse;
        Text = InUse = "Downloading FFmpeg…";
        try
        {
            await setup.InstallAsync(http, package, new Progress<double>(done => Percent = done * 100));
            Downloaded?.Invoke(true);
            await FinishAsync();
        }
        catch (Exception problem) when (problem is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            Text = $"FFmpeg could not be set up. {problem.Message}";
            InUse = $"{before} The recommended one could not be set up. {problem.Message}";
            Downloaded?.Invoke(false);
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private static string Offer(string reason, FfmpegPackage package) => $"{reason} It can be downloaded from GitHub for you ({package.Megabytes} MB).";

    private static string Problem(string which, InstalledFfmpeg? copy) => copy switch
    {
        null => $"{which} does not work.",
        { IsTooOld: true } => $"{which} is too old ({ShortName(copy)}). Tapewright needs 5.1 or later.",
        _ => $"{which} ({ShortName(copy)}) lacks parts that Tapewright needs: {string.Join(", ", copy.Missing)}.",
    };

    // Drops who built it, as in "9.1-essentials_build-www.gyan.dev".
    private static string ShortName(InstalledFfmpeg copy) => Build().Replace(copy.Name, string.Empty);

    [GeneratedRegex(@"[-_](essentials|full|www\.|shared|static|tessus|Jellyfin).*$", RegexOptions.IgnoreCase)]
    private static partial Regex Build();

    private async Task FinishAsync()
    {
        IsNeeded = setup.Find() is null;
        await DescribeAsync();
        Ready?.Invoke();
    }

    private async Task DescribeAsync()
    {
        if (setup.Find() is { } program)
        {
            InstalledFfmpeg? copy = setup.Current = await Check(program);
            string[] lacks = [.. copy?.Lacks ?? []];
            InUse = copy is null ? $"{program} does not work."
                : $"Version {ShortName(copy)}, in {program}. " + (!copy.IsUsable ? Problem("It", copy)
                    : lacks.Length == 0 ? "It has every codec Tapewright can use." : $"It works, but lacks {string.Join(", ", lacks)}.");
        }

        OnPropertyChanged(nameof(IsRecommended));
        Described?.Invoke();
    }
}
