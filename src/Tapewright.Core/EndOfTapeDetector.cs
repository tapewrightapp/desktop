namespace Tapewright.Core;

/// <summary>Decides when a tape has finished, without being fooled by gaps between trailers.</summary>
public sealed class EndOfTapeDetector(TimeSpan flatTimeBeforeStopping)
{
    private TimeSpan? _flatSince;

    /// <summary>Gets a value indicating whether the latest picture was blank.</summary>
    public bool IsBlank => _flatSince is not null;

    /// <summary>Whether a real picture has appeared yet. Waiting for Play is never the end.</summary>
    public bool PictureSeen { get; private set; }

    /// <summary>When the last real picture was seen.</summary>
    public TimeSpan LastPicture { get; private set; }

    /// <summary>Reports one monitoring picture. Returns true once the tape has ended.</summary>
    public bool Update(TimeSpan time, bool isFlat)
    {
        if (!isFlat)
        {
            PictureSeen = true;
            LastPicture = time;
            _flatSince = null;
            return false;
        }

        _flatSince ??= time;
        return PictureSeen && time - _flatSince >= flatTimeBeforeStopping;
    }
}
