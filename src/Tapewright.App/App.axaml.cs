using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Tapewright.App.Library;
using Tapewright.Core;
using Tapewright.Library;

namespace Tapewright.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Tapewright/0.1");
            var library = new LibraryViewModel(
                Option(desktop.Args, "--library") ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tapewright", "library.db"),
                Path.Combine(AppContext.BaseDirectory, "movies.db"),
                new ReleaseSearch([new UpcItemDb(http), new MusicBrainz(http), new FrenchLibrary(http)]));
            desktop.MainWindow = new MainWindow(library)
            {
                DataContext = new RecordingViewModel(Option(desktop.Args, "--live") ?? LiveFeed.DefaultName),
            };
            desktop.Exit += (_, _) => library.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    // "--live name" follows a different recorder and "--library path" uses a different library, for testing.
    private static string? Option(string[]? args, string name)
    {
        int at = Array.IndexOf(args ?? [], name);
        return at >= 0 && at + 1 < args!.Length ? args[at + 1] : null;
    }
}
