using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapewright.Core;

namespace Tapewright.App;

/// <summary>Offers to get FFmpeg when the computer does not have it.</summary>
public sealed partial class SetupViewModel(FfmpegSetup setup, HttpClient http, FfmpegPackage package) : ObservableObject
{
    [ObservableProperty]
    public partial bool IsNeeded { get; set; } = setup.Find() is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty]
    public partial double Percent { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; } =
        $"Tapewright needs FFmpeg, a free program that handles the video. It can download it from GitHub for you ({package.Megabytes} MB).";

    public bool CanStart => !IsDownloading;

    /// <summary>Gets what is told whether a download worked.</summary>
    internal Action<bool>? Downloaded { get; init; }

    public void Choose(string program)
    {
        setup.Choose(program);
        IsNeeded = setup.Find() is null;
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        IsDownloading = true;
        Text = "Downloading FFmpeg…";
        try
        {
            await setup.InstallAsync(http, package, new Progress<double>(done => Percent = done * 100));
            IsNeeded = setup.Find() is null;
            Downloaded?.Invoke(true);
        }
        catch (Exception problem) when (problem is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            Text = $"FFmpeg could not be set up. {problem.Message}";
            Downloaded?.Invoke(false);
        }
        finally
        {
            IsDownloading = false;
        }
    }
}
