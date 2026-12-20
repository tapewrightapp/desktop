using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Tapewright.App.Conversions;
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
                Option(desktop.Args, "--library") ?? Path.Combine(AppSettings.Home, "library.db"),
                Path.Combine(AppContext.BaseDirectory, "movies.db"),
                new UpcItemDb(http),
                new MusicBrainz(http),
                new FrenchLibrary(http));
            string home = Option(desktop.Args, "--home") ?? AppSettings.Home;
            var settings = new SettingsViewModel(Path.Combine(home, "settings.json"));
            library.Settings = settings;
            var conversions = new ConversionsViewModel(home, settings, library);
            var download = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            var setup = new SetupViewModel(Live.RecorderLauncher.Ffmpeg, download, FfmpegPackage.Tested);
            desktop.MainWindow = new MainWindow(library, conversions, setup, new EncodingViewModel(settings, Live.RecorderLauncher.Ffmpeg, download))
            {
                DataContext = new RecordingViewModel(Option(desktop.Args, "--live") ?? LiveFeed.DefaultName, library, conversions),
            };
            desktop.Exit += (_, _) => library.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    // "--live name" follows a different recorder and "--library path" uses a different library, and
    // "--home folder" keeps settings and conversions elsewhere, for testing.
    private static string? Option(string[]? args, string name)
    {
        int at = Array.IndexOf(args ?? [], name);
        return at >= 0 && at + 1 < args!.Length ? args[at + 1] : null;
    }
}
