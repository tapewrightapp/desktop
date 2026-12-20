namespace Tapewright.Core;

/// <summary>Makes sure that only one program at a time uses the card.</summary>
public static class CaptureCard
{
    private const string Recording = @"Local\Tapewright.CaptureCard", Watching = @"Local\Tapewright.CaptureCard.Watching";

    /// <summary>
    /// Gets a value indicating whether a tape is being recorded. Working the computer hard during a
    /// recording can cost it frames. Watching does not count, as it can spare one.
    /// </summary>
    public static bool IsInUse => Exists(Recording);

    /// <summary>Takes the card for a recording, or returns null if another has it. Dispose to let go.</summary>
    public static IDisposable? Take() => Create(Recording);

    /// <summary>Takes the card only to watch, or returns null if something else has it. Dispose to let go.</summary>
    public static IDisposable? TakeToWatch() => IsInUse ? null : Create(Watching);

    private static bool Exists(string name)
    {
        if (!Mutex.TryOpenExisting(name, out Mutex? card))
        {
            return false;
        }

        card.Dispose();
        return true;
    }

    private static Mutex? Create(string name)
    {
        var card = new Mutex(false, name, out bool isNew);
        if (isNew)
        {
            return card; // It is in use for as long as it exists.
        }

        card.Dispose();
        return null;
    }
}
