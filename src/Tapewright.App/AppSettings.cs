using System.Text.Json;
using System.Text.Json.Serialization;
using Tapewright.Core.Conversion;

namespace Tapewright.App;

/// <summary>What the strip below the picture can show.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Instrument>))]
public enum Instrument
{
    Timeline,
    Audio,
    Video,
    Diagnostics,
}

/// <summary>What the user has chosen, kept between visits.</summary>
/// <remarks>The JSON reader gives "init" properties missing from the file no default, so these use "set".</remarks>
public sealed record AppSettings
{
    /// <summary>Gets where the app keeps what can be fetched again, such as FFmpeg. An installed app has a private copy of this
    /// folder, which Windows deletes with the app.</summary>
    public static string Cache { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tapewright");

    /// <summary>Gets where the app keeps the library and settings. Those of an installed app are beside the tapes, so that
    /// removing the app never removes them.</summary>
    public static string Home { get; } = AppInfo.IsInstalled
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Tapewright", "App data")
        : Cache;

    /// <summary>Gets where recordings and finished files go.</summary>
    public string Folder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Tapewright");

    /// <summary>Gets where checked copies of the masters go, or null for nowhere.</summary>
    public string? BackupFolder { get; set; }

    /// <summary>Gets a value indicating whether to make anything from a recording. What to make is chosen below, and kept while this is off.</summary>
    public bool MakeFiles { get; set; } = true;

    /// <summary>Gets a value indicating whether recording stops by itself when the tape ends.</summary>
    public bool StopAtEnd { get; set; } = true;

    /// <summary>Gets a value indicating whether to say when the VCR could give better sound or video.</summary>
    public bool VcrAdvice { get; set; } = true;

    /// <summary>Gets a value indicating whether the advice about the VCR's noise reduction has been read.</summary>
    public bool KnowsNoiseReduction { get; set; }

    /// <summary>Gets a value indicating whether to look up editions and barcodes online.</summary>
    public bool LookUpOnline { get; set; } = true;

    /// <summary>Gets a value indicating whether to send anonymous statistics, or null if the user has not been asked yet.</summary>
    public bool? SendStatistics { get; set; }

    /// <summary>Gets a random number that counts this installation once. It exists only while statistics are on.</summary>
    public string? InstallId { get; set; }

    /// <summary>Gets a value indicating whether to look for tapes sold outside the US without being asked.</summary>
    public bool SearchAbroad { get; set; }

    public bool Master { get; set; } = true;

    public bool TrimEnds { get; set; } = true;

    public bool CheckTiming { get; set; } = true;

    public bool CleanUp { get; set; } = true;

    public bool Crop { get; set; } = true;

    public bool Film { get; set; } = true;

    public bool Upscale { get; set; } = true;

    /// <summary>Gets a value indicating whether to cut the upscaled copy to fill a widescreen TV. It loses picture, so it starts off.</summary>
    public bool FillWidescreen { get; set; }

    /// <summary>Gets a value indicating whether to make a copy of the whole tape, previews included.</summary>
    public bool WholeTape { get; set; } = true;

    /// <summary>Gets a value indicating whether to make a copy of only the movie.</summary>
    public bool MovieOnly { get; set; }

    /// <summary>Gets a value indicating whether an NVIDIA card may be used.</summary>
    public bool UseNvidia { get; set; } = true;

    /// <summary>Gets a value indicating whether to show technical details of conversions.</summary>
    public bool ShowDetails { get; set; }

    /// <summary>Gets the program that plays recordings and copies, or null for the one Windows uses.</summary>
    public string? Player { get; set; }

    /// <summary>Gets a value indicating whether the advanced encoder settings are in view.</summary>
    public bool ShowAdvanced { get; set; }

    /// <summary>Gets the codecs and how they are tuned.</summary>
    public EncodingOptions Encoding { get; set; } = new();

    /// <summary>Gets what the strip below the picture shows.</summary>
    public Instrument Instrument { get; set; }

    /// <summary>Gets how the user likes to watch.</summary>
    public Watching.WatchSettings Watch { get; set; } = new();

    /// <summary>Gets a value indicating whether a recording is followed by a conversion.</summary>
    [JsonIgnore]
    public bool MakesFiles => MakeFiles && (Master || WholeTape || MovieOnly);

    /// <summary>Gets the extras that are on.</summary>
    [JsonIgnore]
    public Extras Extras =>
        (Master ? Extras.Master : 0) | (TrimEnds ? Extras.TrimEnds : 0) | (CheckTiming ? Extras.CheckTiming : 0) | (CleanUp ? Extras.CleanUp : 0)
        | (Crop ? Extras.Crop : 0) | (Film ? Extras.Film : 0) | (Upscale ? Extras.Upscale : 0) | (FillWidescreen ? Extras.FillWidescreen : 0);

    public static AppSettings Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(path), AppSettingsJson.Default.AppSettings) ?? new AppSettings();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(this, AppSettingsJson.Default.AppSettings));
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJson : JsonSerializerContext;
