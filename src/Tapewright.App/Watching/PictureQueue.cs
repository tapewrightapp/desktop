namespace Tapewright.App.Watching;

/// <summary>Keeps pictures until the sound that belongs to them is heard.</summary>
/// <param name="perSecond">How many pictures a second there are.</param>
internal sealed class PictureQueue(double perSecond)
{
    private const int Most = 45;

    private readonly Lock _lock = new();
    private readonly Queue<(byte[] Pixels, double Time)> _waiting = new();
    private readonly Stack<byte[]> _spare = new();
    private long _count;
    private bool _started;

    /// <summary>Gets how far the pictures have come, in seconds of the tape.</summary>
    public double Arrived => Volatile.Read(ref _count) / perSecond;

    /// <summary>Gets how many pictures were never shown, not counting those before the start.</summary>
    public int Skipped { get; private set; }

    /// <summary>Returns memory that stays in place, so that the graphics card can read it directly.</summary>
    public static byte[] NewBuffer(int size) => GC.AllocateUninitializedArray<byte>(size, pinned: true);

    /// <summary>Returns a buffer to fill and then <see cref="Add"/>.</summary>
    public byte[] Rent(int size)
    {
        lock (_lock)
        {
            return _spare.TryPop(out byte[]? pixels) ? pixels : NewBuffer(size);
        }
    }

    public void Add(byte[] pixels)
    {
        lock (_lock)
        {
            _waiting.Enqueue((pixels, _count / perSecond));
            _count++;
            if (_waiting.Count > Most)
            {
                _spare.Push(_waiting.Dequeue().Pixels);
                Skipped += _started ? 1 : 0;
            }
        }
    }

    /// <summary>Returns the picture for a moment, or null if the last one returned still is the right one.</summary>
    /// <param name="time">Seconds of the tape.</param>
    /// <remarks>Give the picture back with <see cref="Return"/>.</remarks>
    public byte[]? Take(double time)
    {
        lock (_lock)
        {
            byte[]? found = null;
            while (_waiting.TryPeek(out (byte[] Pixels, double Time) next) && next.Time <= time)
            {
                if (found is not null)
                {
                    _spare.Push(found);
                    Skipped += _started ? 1 : 0;
                }

                found = _waiting.Dequeue().Pixels;
            }

            _started |= found is not null;
            return found;
        }
    }

    public void Return(byte[] pixels)
    {
        lock (_lock)
        {
            _spare.Push(pixels);
        }
    }
}
