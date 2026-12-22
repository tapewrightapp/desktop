using System.Text.Json;

namespace Tapewright.App.Conversions;

/// <summary>What the user has said about one recording.</summary>
/// <param name="TapeId">The tape it is of, if the user chose one.</param>
/// <param name="NoFilm">True if the user said it is of no tape in the library.</param>
/// <param name="Whole">Whether it holds the whole tape, if the user said so.</param>
public sealed record RecordingNote(long? TapeId = null, bool NoFilm = false, bool? Whole = null);

/// <summary>Keeps what the user has said about recordings, by their path. The window and the command line share it.</summary>
internal sealed class RecordingNotes(string path)
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public RecordingNote Of(string recording) => Read().GetValueOrDefault(recording) ?? new RecordingNote();

    public void Keep(string recording, RecordingNote note) => Change(notes => notes[recording] = note);

    /// <summary>Moves a note to the new name of a recording.</summary>
    public void Move(string from, string to) => Change(notes =>
    {
        if (notes.Remove(from, out RecordingNote? note))
        {
            notes[to] = note;
        }
    });

    private Dictionary<string, RecordingNote> Read()
    {
        try
        {
            return File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, RecordingNote>>(File.ReadAllText(path)) is { } notes
                ? new Dictionary<string, RecordingNote>(notes, StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private void Change(Action<Dictionary<string, RecordingNote>> change)
    {
        Dictionary<string, RecordingNote> notes = Read();
        change(notes);
        string part = path + ".part";
        File.WriteAllText(part, JsonSerializer.Serialize(notes, Format));
        File.Move(part, path, overwrite: true);
    }
}
