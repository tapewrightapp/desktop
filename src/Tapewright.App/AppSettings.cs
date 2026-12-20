using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tapewright.App;

/// <summary>What the user has chosen, kept between visits.</summary>
public sealed record AppSettings
{
    /// <summary>Gets where the app keeps its own files.</summary>
    public static string Home { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tapewright");

    /// <summary>Gets where recordings and finished files go.</summary>
    public string Folder { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Tapewright");

    /// <summary>Gets a value indicating whether to make a copy of the whole tape, previews included.</summary>
    public bool WholeTape { get; init; } = true;

    /// <summary>Gets a value indicating whether to make a copy of only the movie.</summary>
    public bool MovieOnly { get; init; }

    /// <summary>Gets a value indicating whether an NVIDIA card may be used.</summary>
    public bool UseNvidia { get; init; } = true;

    /// <summary>Gets a value indicating whether to show technical details of conversions.</summary>
    public bool ShowDetails { get; init; }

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

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJson : JsonSerializerContext;
