using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tapewright.Core.Conversion;

/// <summary>How far one step is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StepState>))]
public enum StepState
{
    Waiting,
    Working,
    Done,
    Failed,
}

/// <summary>One step of making the files for a tape.</summary>
/// <param name="Name">What it does.</param>
/// <param name="State">Whether it is waiting, working or finished.</param>
/// <param name="Done">How much of the tape it has done.</param>
/// <param name="Speed">How many times faster than playing the tape.</param>
/// <param name="Elapsed">How long it has been working.</param>
/// <param name="Result">What it found, once finished.</param>
public sealed record StepStatus(string Name, StepState State, TimeSpan Done, double Speed, TimeSpan Elapsed, string? Result);

/// <summary>Everything the app shows about the files being made for a tape.</summary>
/// <param name="Title">What is on the tape.</param>
/// <param name="TapeId">The tape's number in the library, if it has one.</param>
/// <param name="Started">When the work began.</param>
/// <param name="Updated">When this was written. An old time means the program stopped without saying so.</param>
/// <param name="IsRecording">Whether the tape is still being recorded.</param>
/// <param name="Length">How much tape there is so far.</param>
/// <param name="Steps">The steps, in order.</param>
/// <param name="Log">Technical details, oldest first.</param>
/// <param name="Files">The finished files.</param>
/// <param name="Finished">Whether everything is done.</param>
/// <param name="Problem">What went wrong, if anything did.</param>
public sealed record ConversionStatus(
    string Title,
    long? TapeId,
    DateTimeOffset Started,
    DateTimeOffset Updated,
    bool IsRecording,
    TimeSpan Length,
    IReadOnlyList<StepStatus> Steps,
    IReadOnlyList<string> Log,
    IReadOnlyList<string> Files,
    bool Finished,
    string? Problem)
{
    /// <summary>Gets what the checks found, once they are done.</summary>
    public TapeReport? Report { get; init; }

    /// <summary>Reads a status file, or returns null if it is missing, unfinished or damaged.</summary>
    public static ConversionStatus? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(path), ConversionStatusJson.Default.ConversionStatus);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Replaces a status file in one go, so that nobody reads half of one.</summary>
    public void Write(string path)
    {
        string unfinished = path + ".new";
        File.WriteAllBytes(unfinished, JsonSerializer.SerializeToUtf8Bytes(this, ConversionStatusJson.Default.ConversionStatus));
        File.Move(unfinished, path, overwrite: true);
    }
}

/// <summary>Turns <see cref="ConversionStatus"/> into JSON without reflection.</summary>
[JsonSerializable(typeof(ConversionStatus))]
public sealed partial class ConversionStatusJson : JsonSerializerContext;
