using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Tapewright.App.Library;

public sealed partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    /// <summary>Puts the cursor where a title can be typed.</summary>
    internal void StartSearch() => Search.Focus();

    private void OnFilter(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel model && sender is RadioButton { IsChecked: true, Name: { } name })
        {
            model.Filter = Enum.Parse<TapeFilter>(name);
        }
    }

    private async void OnOpenSite(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string search } && DataContext is LibraryViewModel { Selected: { } tape } && TopLevel.GetTopLevel(this) is { } window)
        {
            await window.Launcher.LaunchUriAsync(new Uri(search + Uri.EscapeDataString(tape.Title)));
        }
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LibraryViewModel model || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        IStorageFile? file = await window.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions { Title = "Export your list", SuggestedFileName = "My tapes.csv", DefaultExtension = "csv" });
        if (file is null)
        {
            return;
        }

        try
        {
            // The marker at the start tells Excel that the text is UTF-8.
            await using var output = new StreamWriter(await file.OpenWriteAsync(), new UTF8Encoding(true));
            model.Export(output);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            FileProblem.Text = "The list could not be saved there. Is the file open in another program?";
        }
    }

    private async void OnChoosePicture(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LibraryViewModel model || TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        FileProblem.Text = null;
        IReadOnlyList<IStorageFile> files = await window.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = "Choose a picture of your tape", FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        if (files.Count == 0)
        {
            return;
        }

        try
        {
            await using Stream picture = await files[0].OpenReadAsync();
            model.SetCover(picture);
        }
        catch (Exception problem) when (problem is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            FileProblem.Text = "That picture could not be opened.";
        }
    }
}
