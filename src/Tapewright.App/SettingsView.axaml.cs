using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Tapewright.App;

public sealed partial class SettingsView : UserControl
{
    private const string Project = "https://github.com/tapewrightapp/desktop";

    public SettingsView()
    {
        InitializeComponent();
        AddDocument("Licence", "LICENSE.txt");
        AddDocument("Third-party notices", "THIRD-PARTY-NOTICES.txt");
        AddDocument("Privacy", "PRIVACY.txt");
        AddDocument("Name and logo", "TRADEMARKS.txt");
        AddButton("Source code", launcher => launcher.LaunchUriAsync(new Uri(Project)));
    }

    /// <summary>Happens when the user wants to point to another FFmpeg.</summary>
    public event Action? FfmpegWanted;

    private void OnChooseFfmpeg(object? sender, RoutedEventArgs e) => FfmpegWanted?.Invoke();

    private async void OnShowSent(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as SettingsViewModel)?.Statistics is { } statistics && TopLevel.GetTopLevel(this) is { } window)
        {
            if (!File.Exists(statistics.SentFile))
            {
                await File.WriteAllTextAsync(statistics.SentFile, "Nothing has been sent since Tapewright was last started.\n");
            }

            await window.Launcher.LaunchFileInfoAsync(new FileInfo(statistics.SentFile));
        }
    }

    // A build straight from the source has no such files.
    private void AddDocument(string title, string name)
    {
        if (AppInfo.Document(name) is { } file)
        {
            AddButton(title, launcher => launcher.LaunchFileInfoAsync(file));
        }
    }

    private void AddButton(string title, Func<ILauncher, Task> open)
    {
        var button = new Button { Content = title };
        button.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is { } window)
            {
                await open(window.Launcher);
            }
        };
        Documents.Children.Add(button);
    }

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
