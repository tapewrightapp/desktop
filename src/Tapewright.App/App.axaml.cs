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
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"Tapewright/{AppInfo.Version} (+https://tapewright.app)");
            BringAlong(AppSettings.Cache, AppSettings.Home);

            // Only sources whose terms allow a paid app. See ADR 6. Our own list is asked first, and works offline.
            var list = VhsList.Load(Path.Combine(AppContext.BaseDirectory, "vhs-releases.csv"));
            IReleaseSource[] sources = list.Count > 0 ? [list, new FrenchLibrary(http)] : [new FrenchLibrary(http)];
            var library = new LibraryViewModel(
                Option(desktop.Args, "--library") ?? Path.Combine(AppSettings.Home, "library.db"),
                Path.Combine(AppContext.BaseDirectory, "movies.db"),
                sources);
            string home = Option(desktop.Args, "--home") ?? AppSettings.Home;
            var settings = new SettingsViewModel(Path.Combine(home, "settings.json"));
            library.Settings = settings;
            settings.TapeCount = () => library.Count;
            var statistics = new Statistics(settings, home, StatisticsAddress.OfThisBuild, http);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => statistics.Keep((Exception)e.ExceptionObject);
            statistics.Start();
            var conversions = new ConversionsViewModel(home, settings, library);
            var download = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            var setup = new SetupViewModel(Live.RecorderLauncher.Ffmpeg, download, FfmpegPackage.Recommended) { Downloaded = statistics.SetupFinished };
            desktop.MainWindow = new MainWindow(library, conversions, setup, new EncodingViewModel(settings, Live.RecorderLauncher.Ffmpeg))
            {
                DataContext = new RecordingViewModel(Option(desktop.Args, "--live") ?? LiveFeed.DefaultName, library, conversions),
            };
            desktop.Exit += (_, _) =>
            {
                library.Dispose();
                statistics.Dispose();
                statistics.Sending.Wait(TimeSpan.FromSeconds(1));
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Copies the library and settings of the portable app, the first time the installed one starts.</summary>
    internal static void BringAlong(string from, string to)
    {
        string library = Path.Combine(from, "library.db"), settings = Path.Combine(from, "settings.json");
        if (from == to || File.Exists(Path.Combine(to, "library.db")))
        {
            return;
        }

        Directory.CreateDirectory(to);
        if (File.Exists(settings))
        {
            File.Copy(settings, Path.Combine(to, "settings.json"), overwrite: true);
        }

        // The library is last and gets its name when complete, so an interrupted copy starts again next time.
        if (File.Exists(library))
        {
            string unfinished = Path.Combine(to, "library.db.new");
            File.Delete(unfinished);
            TapeLibrary.Copy(library, unfinished);
            File.Move(unfinished, Path.Combine(to, "library.db"));
        }
    }

    // "--live name" follows a different recorder and "--library path" uses a different library, and
    // "--home folder" keeps settings and conversions elsewhere, for testing.
    private static string? Option(string[]? args, string name)
    {
        int at = Array.IndexOf(args ?? [], name);
        return at >= 0 && at + 1 < args!.Length ? args[at + 1] : null;
    }
}
