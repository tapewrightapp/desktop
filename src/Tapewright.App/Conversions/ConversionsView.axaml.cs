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
        if (sender is Control { DataContext: JobItem { Status: { Files: [string file, ..] } } } && TopLevel.GetTopLevel(this) is { } window)
        {
            await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Path.GetDirectoryName(file)!));
        }
    }

    private async void OnChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window
            && await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Where should tapes be saved?" }) is [{ } folder]
            && folder.TryGetLocalPath() is { } path)
        {
            Model.Folder = path;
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
}
