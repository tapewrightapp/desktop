using Avalonia.Controls;
using Avalonia.Input;

namespace Tapewright.App.Watching;

/// <summary>Shows the tape in a window of any size, whether or not it is being recorded.</summary>
public sealed partial class WatchWindow : Window
{
    private WindowState _before;

    internal WatchWindow(LiveSession session, WatchViewModel model)
    {
        DataContext = model;
        InitializeComponent();
        Live.Attach(session, model, isOwnWindow: true);
        Live.ShowMode(isFullScreen: false, isTheater: false);
        Live.FullScreenWanted += ToggleFullScreen;
        Live.PopOutWanted += Close;
        Live.Dragged += e =>
        {
            if (WindowState == WindowState.Normal)
            {
                BeginMoveDrag(e);
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
            {
                ToggleFullScreen();
                e.Handled = true;
            }
            else
            {
                e.Handled = Live.Press(e.Key);
            }
        };
        Closed += (_, _) => Live.Detach();
    }

    /// <summary>Shows a picture from a recording in progress.</summary>
    internal void ShowRecording(byte[] pixels) => Live.ShowRecording(pixels);

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _before;
        }
        else
        {
            (_before, WindowState) = (WindowState, WindowState.FullScreen);
        }

        Live.ShowMode(WindowState == WindowState.FullScreen, isTheater: false);
    }
}
