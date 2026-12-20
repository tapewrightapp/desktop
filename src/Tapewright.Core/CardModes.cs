using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Tapewright.Core;

/// <summary>A socket on a card, such as S-Video.</summary>
public sealed record CardSocket(int Pin, string Name);

/// <summary>What a video device offers, read from FFmpeg.</summary>
public sealed partial record CardModes
{
    private const double TapeRate = 30000 / 1001.0;

    // Best first. The first two are what a card has before any conversion or compression.
    private static readonly string[] Preferred = ["yuyv422", "uyvy422", "nv12", "yuv420p", "bgr24", "bgra"];

    /// <summary>Gets the pixel format to ask for, or null if the device has no picture of a tape's size and speed.</summary>
    public string? PixelFormat { get; private init; }

    public IReadOnlyList<CardSocket> Sockets { get; private init; } = [];

    /// <summary>Gets the pin of the socket in use now.</summary>
    public int? CurrentPin { get; private init; }

    /// <summary>Asks FFmpeg about a device. This does not disturb it.</summary>
    public static async Task<CardModes> AskAsync(string ffmpeg, string id, CancellationToken cancel = default)
    {
        using Process asking = Process.Start(new ProcessStartInfo(ffmpeg, ["-hide_banner", "-f", "dshow", "-list_options", "true", "-i", $"video={id}"])
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException("FFmpeg did not start.");
        string text = await asking.StandardError.ReadToEndAsync(cancel);
        await asking.WaitForExitAsync(cancel);
        return Parse(text);
    }

    /// <summary>Reads FFmpeg's list of options.</summary>
    public static CardModes Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var formats = new HashSet<string>();
        foreach (Match m in Mode().Matches(text))
        {
            double N(int group) => double.Parse(m.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
            if (N(2) <= 720 && N(5) >= 720 && N(3) <= 480 && N(6) >= 480 && N(4) <= TapeRate + 0.05 && N(7) >= TapeRate - 0.05)
            {
                formats.Add(m.Groups[1].Value);
            }
        }

        Match current = Current().Match(text);
        return new CardModes
        {
            PixelFormat = Array.Find(Preferred, formats.Contains),
            Sockets = [.. Socket().Matches(text).Select(m => new CardSocket(int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture), m.Groups[2].Value))
                .Where(s => s.Name.Contains("Video", StringComparison.Ordinal)).DistinctBy(s => s.Pin)],
            CurrentPin = current.Success ? int.Parse(current.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : null,
        };
    }

    [GeneratedRegex(@"pixel_format=(\w+)\s+min s=(\d+)x(\d+) fps=([\d.]+) max s=(\d+)x(\d+) fps=([\d.]+)")]
    private static partial Regex Mode();

    [GeneratedRegex("Crossbar Input pin (\\d+) - \"([^\"]+)\"")]
    private static partial Regex Socket();

    [GeneratedRegex("\"Video Decoder\".*?current input pin: (\\d+)")]
    private static partial Regex Current();
}
