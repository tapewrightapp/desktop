namespace Tapewright.Core;

/// <summary>Makes sure that only one program at a time records from the card.</summary>
public static class CaptureCard
{
    private const string Name = @"Local\Tapewright.CaptureCard";

    /// <summary>
    /// Gets a value indicating whether a tape is being recorded. Working the computer hard during a
    /// recording can cost it frames.
    /// </summary>
    public static bool IsInUse
    {
        get
        {
            if (!Mutex.TryOpenExisting(Name, out Mutex? card))
            {
                return false;
            }

            card.Dispose();
            return true;
        }
    }

    /// <summary>Takes the card, or returns null if another recording is using it. Dispose to let go.</summary>
    public static IDisposable? Take()
    {
        var card = new Mutex(false, Name, out bool isNew);
        if (isNew)
        {
            return card; // It is in use for as long as it exists.
        }

        card.Dispose();
        return null;
    }
}
