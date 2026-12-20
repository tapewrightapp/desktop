using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tapewright.Core.Conversion;

/// <summary>A place on the tape worth looking at.</summary>
/// <param name="At">Where it is on the master.</param>
/// <param name="Text">What was noticed.</param>
public sealed record Moment(TimeSpan At, string Text);

/// <summary>The part of the tape's picture that its copies show.</summary>
public sealed record CropArea(int Left, int Top, int Width, int Height);

/// <summary>What was checked about a tape's files, kept beside the master as evidence.</summary>
/// <param name="Version">The version of Tapewright that checked it.</param>
/// <param name="Made">When.</param>
/// <param name="Frames">How many frames the master has, all identical to the recording.</param>
/// <param name="LostFrames">How many frames the capture card never delivered.</param>
/// <param name="Moments">The places worth checking, in order.</param>
/// <param name="Copies">How well each viewing copy keeps time, by file name.</param>
/// <param name="Fingerprint">Stands for every frame and the sound of the master, to see later if anything has changed.</param>
public sealed record TapeReport(
    string Version,
    DateTimeOffset Made,
    long Frames,
    int LostFrames,
    IReadOnlyList<Moment> Moments,
    IReadOnlyDictionary<string, string> Copies,
    string Fingerprint)
{
    /// <summary>Gets what is on the tape, if copies were made.</summary>
    public TapeContents? Contents { get; init; }

    /// <summary>Gets where on the tape each viewing copy starts, by file name.</summary>
    public IReadOnlyDictionary<string, TimeSpan>? Starts { get; init; }

    /// <summary>Gets what the copies show of the picture, or null for the usual part.</summary>
    public CropArea? Crop { get; init; }

    /// <summary>Gets which of the tape's sound tracks was recorded, or null if that was not checked.</summary>
    public SoundTrack? Sound { get; init; }

    private const double LongestBlank = 6, LongestSilence = 20, LongestFreeze = 1;

    // A quiet tape still hisses louder than this.
    private const int Silent = 12;

    private static readonly TapeReportJson Json = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>Gets the version of Tapewright that is running.</summary>
    public static string ThisVersion { get; } =
        typeof(TapeReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "unknown";

    /// <summary>Returns where a master's report is kept.</summary>
    public static string PathFor(string master) => Path.ChangeExtension(master, ".report.json");

    /// <summary>Reads a report, or returns null if it is missing or damaged.</summary>
    public static TapeReport? Read(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static TapeReport? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, Json.TapeReport);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json.TapeReport);

    /// <summary>Returns one fingerprint for lists of fingerprints, whose comments may differ between versions of ffmpeg.</summary>
    internal static string FingerprintOf(params ReadOnlySpan<string> lists)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string list in lists)
        {
            foreach (string line in File.ReadLines(list).Where(l => !l.StartsWith('#')))
            {
                hash.AppendData(Encoding.UTF8.GetBytes(line.Replace(" ", string.Empty, StringComparison.Ordinal) + "\n"));
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Counts the frames the card never delivered, from the gaps they left.</summary>
    internal static int CountLost(IReadOnlyList<double> times)
    {
        int[] places = FrameGrid.Places(times);
        return places.Length == 0 ? 0 : places[^1] - places[0] + 1 - places.Length;
    }

    /// <summary>Finds lost frames, and long stretches with no picture, a frozen picture or no sound.</summary>
    /// <param name="tape">The tiny pictures.</param>
    /// <param name="sound">The sound at <see cref="SyncCheck.SoundRate"/>, if there is any.</param>
    /// <param name="contents">Where the tape's blank ends are. Nothing is reported there.</param>
    internal static IReadOnlyList<Moment> Find(Fingerprints tape, ReadOnlySpan<short> sound, TapeContents contents)
    {
        double start = contents.Start.TotalSeconds, end = contents.End.TotalSeconds;
        var found = new List<(double At, string Text)>();
        int[] places = FrameGrid.Places(tape.Times);
        var blank = new Stretch(LongestBlank, (at, length) => found.Add((at, $"No video for {length:0} seconds")));
        var frozen = new Stretch(LongestFreeze, (at, length) => found.Add((at, $"The video stands still for {length:0.#} seconds")));
        (double At, int Frames) lost = (double.NegativeInfinity, 0);
        for (int i = 1; i < tape.Count; i++)
        {
            double time = tape.Times[i];
            if (time < start || time > end)
            {
                continue;
            }

            if (places[i] - places[i - 1] - 1 is > 0 and int frames)
            {
                // Several within ten seconds are one place to look at.
                if (time - lost.At < 10)
                {
                    lost.Frames += frames;
                    found.RemoveAt(found.FindLastIndex(m => m.At == lost.At));
                }
                else
                {
                    lost = (time, frames);
                }

                found.Add((lost.At, lost.Frames == 1 ? "1 frame lost" : $"{lost.Frames} frames lost"));
            }

            // Pictures from a tape are never exactly alike, because of its noise. Repeated ones are.
            bool isBlank = tape.Detail(i) < 0.005;
            blank.Add(time, isBlank);
            frozen.Add(time, !isBlank && tape[i].SequenceEqual(tape[i - 1]));
        }

        blank.Add(end, false);
        frozen.Add(end, false);

        var silence = new Stretch(LongestSilence, (at, length) => found.Add((at, $"No sound for {length:0} seconds")));
        for (int second = (int)Math.Ceiling(start); second < end && (second + 1) * SyncCheck.SoundRate <= sound.Length; second++)
        {
            ReadOnlySpan<short> heard = sound.Slice(second * SyncCheck.SoundRate, SyncCheck.SoundRate);
            silence.Add(second, heard.IndexOfAnyExceptInRange((short)-Silent, (short)Silent) < 0);
        }

        silence.Add(end, false);
        return [.. found.OrderBy(m => m.At).Select(m => new Moment(TimeSpan.FromSeconds(m.At), m.Text))];
    }

    private sealed class Stretch(double shortest, Action<double, double> report)
    {
        private double _from = double.NaN;

        public void Add(double time, bool isInside)
        {
            if (isInside)
            {
                _from = double.IsNaN(_from) ? time : _from;
                return;
            }

            if (time - _from >= shortest)
            {
                report(_from, time - _from);
            }

            _from = double.NaN;
        }
    }
}

/// <summary>Turns <see cref="TapeReport"/> into JSON without reflection.</summary>
[JsonSerializable(typeof(TapeReport))]
public sealed partial class TapeReportJson : JsonSerializerContext;
