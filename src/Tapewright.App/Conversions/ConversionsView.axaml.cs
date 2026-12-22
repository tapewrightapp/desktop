using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Tapewright.App.Conversions;

public sealed partial class ConversionsView : UserControl
{
    public ConversionsView() => InitializeComponent();

    private ConversionsViewModel Model => (ConversionsViewModel)DataContext!;

    private async void OnShowFolder(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: RecordingEntry entry } && TopLevel.GetTopLevel(this) is { } window
            && new[] { entry.ToWatch, entry.Lossless, entry.Path }.FirstOrDefault(File.Exists) is { } file)
        {
            await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Path.GetDirectoryName(file)!));
        }
    }

    private async void OnWatch(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: RecordingEntry { ToWatch: { } file } } && TopLevel.GetTopLevel(this) is { } window)
        {
            if (Model.Settings.Player is { } player && File.Exists(player))
            {
                Run(new ProcessStartInfo(player) { ArgumentList = { file } });
            }
            else
            {
                await window.Launcher.LaunchFileInfoAsync(new FileInfo(file));
            }
        }
    }

    // Windows asks which program to use.
    private void OnOpenWith(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: RecordingEntry { Lossless: { } file } })
        {
            Run(new ProcessStartInfo(file) { UseShellExecute = true, Verb = "openas" });
        }
    }

    private async void OnChoosePlayer(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window
            && await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a video player",
                FileTypeFilter = [new FilePickerFileType("Programs") { Patterns = ["*.exe"] }],
            }) is [{ } file]
            && file.TryGetLocalPath() is { } path)
        {
            Model.Settings.Player = path;
        }
    }

    private async void OnConvert(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window
            && await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a recording",
                FileTypeFilter = [new FilePickerFileType("Recordings") { Patterns = ["*.mkv"] }],
            }) is [{ } file]
            && file.TryGetLocalPath() is { } path)
        {
            Model.Convert(path);
        }
    }

    private void Run(ProcessStartInfo start)
    {
        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Win32Exception problem)
        {
            Model.Problem = $"The player could not be opened. {problem.Message}";
        }
    }
}
