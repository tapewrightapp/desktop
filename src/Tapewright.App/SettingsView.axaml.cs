using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Tapewright.App;

public sealed partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private async void OnChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (await AskAsync("Where should tapes be saved?") is { } path)
        {
            ((SettingsViewModel)DataContext!).Folder = path;
        }
    }

    private async void OnChooseBackup(object? sender, RoutedEventArgs e)
    {
        if (await AskAsync("Where should copies of the masters go?") is { } path)
        {
            ((SettingsViewModel)DataContext!).BackupFolder = path;
        }
    }

    private async Task<string?> AskAsync(string title) =>
        TopLevel.GetTopLevel(this) is { } window
        && await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title }) is [{ } folder]
            ? folder.TryGetLocalPath()
            : null;
}
