using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Tapewright.Core;

namespace Tapewright.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow { DataContext = new RecordingViewModel(LiveName(desktop.Args)) };
        }

        base.OnFrameworkInitializationCompleted();
    }

    // "--live name" lets a second copy follow a different recorder, for testing.
    private static string LiveName(string[]? args) =>
        args is ["--live", { Length: > 0 } name] ? name : LiveFeed.DefaultName;
}
