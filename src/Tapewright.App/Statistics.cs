using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tapewright.Core;
using Tapewright.Core.Conversion;

namespace Tapewright.App;

/// <summary>Where statistics go. Only official builds have this.</summary>
/// <param name="App">TelemetryDeck's number for the app.</param>
/// <param name="Namespace">TelemetryDeck's name for the account.</param>
public sealed record StatisticsAddress(string App, string Namespace)
{
    /// <summary>Gets the address this build was made with, or null.</summary>
    public static StatisticsAddress? OfThisBuild { get; } =
        Read("StatisticsApp") is { Length: > 0 } app && Read("StatisticsNamespace") is { Length: > 0 } space ? new(app, space) : null;

    private static string? Read(string key) =>
        typeof(StatisticsAddress).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
}

/// <summary>Sends anonymous usage statistics to TelemetryDeck, if the user agrees.</summary>
/// <remarks>
/// Only what is written in this file can be sent: fixed words, yes or no, and rough ranges. Never a title, a name, a path or the
/// text of an error, which can hold any of those. PRIVACY.md lists everything, and must change with this file. See ADR 14.
/// </remarks>
public sealed partial class Statistics : IDisposable
{
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SettingsViewModel _settings;
    private readonly StatisticsAddress? _address;
    private readonly HttpClient _http;
    private readonly string _folder;
    private readonly string _session = Guid.NewGuid().ToString("N");
    private readonly ConcurrentQueue<string> _sent = [];
    private FileStream? _running;

    /// <param name="settings">Says whether the user agrees.</param>
    /// <param name="folder">Where the app keeps its data. What was sent can be read there.</param>
    /// <param name="address">Where to send to, or null for nowhere.</param>
    /// <param name="http">What sends.</param>
    public Statistics(SettingsViewModel settings, string folder, StatisticsAddress? address, HttpClient http)
    {
        (_settings, _folder, _address, _http) = (settings, folder, address, http);
        settings.Statistics = this;
    }

    /// <summary>Gets a value indicating whether this build can send anything.</summary>
    public bool IsAvailable => _address is not null;

    /// <summary>Gets a value indicating whether the user still has to choose. Nothing is sent before that.</summary>
    public bool MustAsk => IsAvailable && _settings.Current.SendStatistics is null;

    /// <summary>Gets what was sent since the app started, for anyone who wants to check.</summary>
    public string SentFile => Path.Combine(_folder, "statistics.txt");

    /// <summary>Gets the sending that is still going on.</summary>
    internal Task Sending { get; private set; } = Task.CompletedTask;

    private string CrashFile => Path.Combine(_folder, "crash.txt");

    private bool IsOn => IsAvailable && _settings.Current is { SendStatistics: true, JustRecord: false, InstallId: not null };

    /// <summary>Returns whether the switch starts on. EU law wants a choice made by the user first, so there it starts off.</summary>
    /// <param name="country">A two-letter country code.</param>
    public static bool StartsOn(string? country) => country is { Length: 2 }
        && !"AT BE BG HR CY CZ DK EE FI FR DE GR HU IS IE IT LV LI LT LU MT NL NO PL PT RO SK SI ES SE".Split(' ').Contains(country.ToUpperInvariant());

    /// <summary>Returns the country chosen in Windows, or null. It is never sent.</summary>
    public static string? Country()
    {
        char[] name = new char[16];
        int length = GetUserDefaultGeoName(name, name.Length);
        return length > 1 ? new string(name, 0, length - 1) : null;
    }

    /// <summary>Remembers what the user chose. Turning it off also forgets the random number.</summary>
    public void Choose(bool send)
    {
        bool isNew = send && _settings.Current.InstallId is null;
        _settings.SendStatistics = send;
        if (isNew && IsOn)
        {
            Send("TelemetryDeck.Acquisition.newInstallDetected");
            SendStart();
        }
    }

    /// <summary>Says that the app started, and whether it ended badly the last time.</summary>
    public void Start()
    {
        string[]? crash = null;
        bool endedBadly = false;
        try
        {
            Directory.CreateDirectory(_folder);
            File.Delete(SentFile);
            if (File.Exists(CrashFile))
            {
                crash = [.. File.ReadLines(CrashFile).Take(2)];
                File.Move(CrashFile, Path.Combine(_folder, "last crash.txt"), overwrite: true);
            }

            // Emptied when the app closes normally. Another open Tapewright holds on to it.
            _running = new FileStream(Path.Combine(_folder, "running"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            endedBadly = _running.Length > 0;
            _running.WriteByte(1);
            _running.Flush();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }

        if (crash is [string kind, string trace])
        {
            Send("TelemetryDeck.Error.occurred", ("TelemetryDeck.Error.id", kind), ("TelemetryDeck.Error.category", "thrown-exception"), ("Tapewright.Crash.trace", trace));
        }
        else if (endedBadly)
        {
            Send("App.endedUnexpectedly");
        }

        SendStart();
    }

    /// <summary>Keeps a crash on this computer. Its kind and place, without the message, are sent the next time.</summary>
    public void Keep(Exception crash)
    {
        try
        {
            (string kind, string trace) = Describe(crash);
            File.WriteAllText(CrashFile, $"{kind}\n{trace}\n\nTapewright {AppInfo.Version}, {DateTime.Now:u}\nOnly the two lines above are ever sent. What follows stays here.\n\n{crash}\n");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Returns what may be sent about a crash: kinds of errors and names of methods.</summary>
    internal static (string Kind, string Trace) Describe(Exception crash)
    {
        Exception cause = crash.GetBaseException();
        IEnumerable<MethodBase> methods = new StackTrace(cause).GetFrames().Select(f => f.GetMethod()).OfType<MethodBase>();
        string[] places = [.. methods.Select(m => $"{m.DeclaringType?.FullName}.{m.Name}").Take(16)];
        string ours = places.FirstOrDefault(p => p.StartsWith("Tapewright.", StringComparison.Ordinal)) ?? places.FirstOrDefault() ?? "unknown";
        return ($"{cause.GetType().Name} in {ours}", string.Join(" < ", places));
    }

    /// <summary>Says how a recording ended. Simulated tapes do not count.</summary>
    internal void RecordingFinished(RecorderStatus status, string? card)
    {
        string ending = status.Finished switch
        {
            "end of tape" => "endOfTape",
            "stopped by you" => "stoppedByUser",
            "time limit reached" => "timeLimit",
            "disk almost full" => "diskFull",
            "the capture card stopped sending pictures" => "cardStopped",
            _ => "unexpected",
        };
        Send("Recording.finished",
            ("Tapewright.Recording.ending", ending),
            ("Tapewright.Recording.length", Length(status.Position)),
            ("Tapewright.Recording.missingFrames", Range(status.MissingFrames, 0, 10, 100)),
            ("Tapewright.Recording.soundGaps", Range(status.SoundGaps, 0, 10, 100)),
            ("Tapewright.Recording.codec", _settings.Current.Encoding.Recording.ToString()),
            ("Tapewright.Recording.card", CardName(card)));
    }

    /// <param name="reason">One of a few fixed words.</param>
    /// <param name="card">The name of the capture card.</param>
    internal void RecordingFailed(string reason, string? card) =>
        Send("Recording.failed", ("Tapewright.Recording.reason", reason), ("Tapewright.Recording.card", CardName(card)));

    /// <summary>Says how making, checking or backing up files ended.</summary>
    /// <param name="status">How it ended.</param>
    /// <param name="arguments">What the converter was asked to do.</param>
    internal void ConversionFinished(ConversionStatus status, string[] arguments)
    {
        string kind = arguments.Contains("--backup") ? "backup" : arguments.Contains("--check") ? "check" : "convert";
        List<(string, object)> facts =
        [
            ("Tapewright.Conversion.kind", kind),
            ("Tapewright.Conversion.result", status.Finished ? "finished" : status.Problem is null ? "stoppedUnexpectedly" : "failed"),
            ("Tapewright.Conversion.length", Length(status.Length)),
        ];
        if (kind == "convert")
        {
            // Read as their own types first, so that nothing else in the file can slip through.
            EncodingOptions encoding = EncodingOptions.FromJson(Value("--encoding") ?? "{}");
            _ = Enum.TryParse(Value("--extras"), out Extras extras);
            _ = Enum.TryParse(Value("--copies"), out ViewingCopies copies);
            facts.AddRange(
            [
                ("Tapewright.Conversion.copies", copies.ToString()),
                ("Tapewright.Conversion.extras", extras.ToString()),
                ("Tapewright.Conversion.copyCodec", encoding.Video.ToString()),
                ("Tapewright.Conversion.masterCodec", encoding.MasterVideo.ToString()),
                ("Tapewright.Conversion.mayUseNvidia", Value("--nvidia") == bool.TrueString),
            ]);
        }

        Send("Conversion.finished", [.. facts]);

        string? Value(string name) => Array.IndexOf(arguments, name) is >= 0 and int at && at + 1 < arguments.Length ? arguments[at + 1] : null;
    }

    internal void SetupFinished(bool worked) => Send("Setup.ffmpegDownloaded", ("Tapewright.Setup.worked", worked));

    public void Dispose()
    {
        _running?.SetLength(0);
        _running?.Dispose();
        _running = null;
    }

    /// <summary>Turns a number into a range, such as "11-100".</summary>
    internal static string Range(int number, params ReadOnlySpan<int> tops)
    {
        int least = 0;
        foreach (int top in tops)
        {
            if (number <= top)
            {
                return least == top ? $"{top}" : $"{least}-{top}";
            }

            least = top + 1;
        }

        return $"{least}+";
    }

    private static string Length(TimeSpan length) => Range((int)length.TotalMinutes, 4, 29, 59, 89, 119, 179) + " min";

    // A device's name can hold a person's, as in "Anna's iPhone". Only names of capture cards we know are sent.
    private static string CardName(string? name) =>
        name?.StartsWith("GV-USB2", StringComparison.Ordinal) == true ? "GV-USB2" : "other";

    private void SendStart() => Send("TelemetryDeck.Session.started", ("Tapewright.Library.size", Range(_settings.TapeCount(), 0, 10, 50, 200)));

    private void Send(string type, params (string Key, object Value)[] facts)
    {
        if (!IsOn || _address is null)
        {
            return;
        }

        Version windows = Environment.OSVersion.Version;
        DateTime now = DateTime.UtcNow;
        var all = new JsonObject
        {
            ["appID"] = _address.App,
            ["clientUser"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("Tapewright " + _settings.Current.InstallId))),
            ["sessionID"] = _session,
            ["receivedAt"] = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["type"] = type,
            ["isTestMode"] = AppInfo.Version.EndsWith("-dev", StringComparison.Ordinal) ? "true" : "false",
            ["TelemetryDeck.AppInfo.version"] = AppInfo.Version,
            ["TelemetryDeck.Device.platform"] = "Windows",
            ["TelemetryDeck.Device.operatingSystem"] = "Windows",
            ["TelemetryDeck.Device.systemVersion"] = $"{windows.Major}.{windows.Minor}.{windows.Build}",
            ["TelemetryDeck.Device.architecture"] = RuntimeInformation.OSArchitecture.ToString(),
            ["Tapewright.Install.kind"] = AppInfo.IsInstalled ? "store" : "portable",
        };
        foreach ((string key, object value) in facts)
        {
            all[key] = value is bool yes ? yes : (string)value;
        }

        string body = new JsonArray(all).ToJsonString();
        _sent.Enqueue(all.ToJsonString(Readable));
        Sending = Task.WhenAll(Sending, Task.Run(() => PostAsync(body)));
    }

    // Statistics are never worth a message, a wait or a second try.
    private async Task PostAsync(string body)
    {
        try
        {
            lock (_sent)
            {
                File.WriteAllText(SentFile, "Everything Tapewright sent, or tried to send, to TelemetryDeck since it was last started:\n\n" + string.Join("\n\n", _sent) + "\n");
            }

            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using HttpResponseMessage answer = await _http.PostAsync(new Uri($"https://nom.telemetrydeck.com/v3/{_address!.Namespace}/"), content);
        }
        catch (Exception problem) when (problem is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetUserDefaultGeoName([Out] char[] name, int size);
}
