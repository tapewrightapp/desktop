using System.Runtime.InteropServices;

namespace Tapewright.Recorder;

/// <summary>Keeps Windows awake until disposed. Call and dispose on the same thread.</summary>
internal sealed partial class SleepBlocker : IDisposable
{
    private const uint Continuous = 0x80000000;
    private const uint SystemRequired = 0x00000001;

    public SleepBlocker() => _ = SetThreadExecutionState(Continuous | SystemRequired);

    public void Dispose() => _ = SetThreadExecutionState(Continuous);

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
