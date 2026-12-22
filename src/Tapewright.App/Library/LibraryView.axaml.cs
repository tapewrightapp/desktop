using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Tapewright.App.Library;

public sealed partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
        Details.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        Details.AddHandler(DragDrop.DropEvent, OnDrop);
        KeyDown += OnKey;
    }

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

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.TryGetFile() is not null || e.DataTransfer.Contains(DataFormat.Bitmap) ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFile() is { } file)
        {
            await UseAsync(file);
        }
        else
        {
            Use(e.DataTransfer.TryGetBitmap());
        }
    }

    // Ctrl+V pastes a picture, except where text is typed.
    private async void OnKey(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.V, KeyModifiers: KeyModifiers.Control, Handled: false } && e.Source is not TextBox)
        {
            e.Handled = true;
            await PasteAsync();
        }
    }

    private async void OnPastePicture(object? sender, RoutedEventArgs e) => await PasteAsync();

    private async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        if (await clipboard.TryGetFileAsync() is { } file)
        {
            await UseAsync(file);
        }
        else
        {
            Use(await clipboard.TryGetBitmapAsync(), "There is no picture to paste. Copy one first, for example with a right click on a picture in your browser.");
        }
    }

    private async Task UseAsync(IStorageItem item)
    {
        FileProblem.Text = null;
        if (item is not IStorageFile file || DataContext is not LibraryViewModel model)
        {
            FileProblem.Text = "That is not a picture.";
            return;
        }

        try
        {
            await using Stream picture = await file.OpenReadAsync();
            model.SetCover(picture);
        }
        catch (Exception problem) when (problem is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
        {
            FileProblem.Text = "That picture could not be opened.";
        }
    }

    private void Use(Bitmap? picture, string missing = "Save the picture first, then drop the file here.")
    {
        FileProblem.Text = null;
        if (picture is null)
        {
            FileProblem.Text = missing;
        }
        else if (DataContext is LibraryViewModel model)
        {
            using (picture)
            {
                model.SetCover(picture);
            }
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
