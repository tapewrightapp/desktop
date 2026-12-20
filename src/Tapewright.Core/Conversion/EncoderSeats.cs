namespace Tapewright.Core.Conversion;

/// <summary>
/// Shares the encoders of an NVIDIA card between every conversion on this computer. Cards for home use
/// refuse more than eight at once, no matter which program asks.
/// </summary>
internal static class EncoderSeats
{
    public const int Most = 8;

    private static readonly Semaphore Seats = new(Most, Most, @"Local\Tapewright.NvidiaEncoders");

    /// <summary>Waits for a free encoder. Dispose the result to give it back.</summary>
    public static async Task<IDisposable> TakeAsync(CancellationToken cancel)
    {
        while (!Seats.WaitOne(0))
        {
            await Task.Delay(100, cancel);
        }

        return new Seat();
    }

    private sealed class Seat : IDisposable
    {
        public void Dispose() => Seats.Release();
    }
}
