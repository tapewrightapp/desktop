using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Tapewright.App;

public sealed partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private async void OnChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window
            && await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Where should tapes be saved?" }) is [{ } folder]
            && folder.TryGetLocalPath() is { } path)
        {
            ((SettingsViewModel)DataContext!).Folder = path;
        }
    }
}
