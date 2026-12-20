namespace Tapewright.Core;

/// <summary>Makes sure that only one program at a time uses the card.</summary>
public static class CaptureCard
{
    private const string Name = @"Local\Tapewright.CaptureCard";

    /// <summary>
    /// Gets a value indicating whether a tape is being recorded or watched. Working the computer hard can
    /// cost a recording frames, and upscaling leaves too little of the graphics card for smooth watching.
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

    /// <summary>Takes the card, or returns null if something else is using it. Dispose to let go.</summary>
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
