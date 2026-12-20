using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Tapewright.App;

/// <summary>Asks once, before anything is sent, whether statistics may be sent.</summary>
public sealed partial class StatisticsQuestion : UserControl
{
    public StatisticsQuestion() => InitializeComponent();

    /// <summary>Shows the question if it has not been answered.</summary>
    internal void Ask(Statistics? statistics)
    {
        IsVisible = statistics?.MustAsk == true;
        Send.IsChecked = Statistics.StartsOn(Statistics.Country());
        Continue.Click += (_, _) =>
        {
            IsVisible = false;
            statistics?.Choose(Send.IsChecked == true);
        };
        Privacy.Click += async (_, _) =>
        {
            if (AppInfo.Document("PRIVACY.txt") is { } file && TopLevel.GetTopLevel(this) is { } window)
            {
                await window.Launcher.LaunchFileInfoAsync(file);
            }
        };
    }
}
