using System.Runtime.InteropServices;
using Tapewright.Core;

namespace Tapewright.App.Live;

/// <summary>Plays a copy of the tape's sound through the default speakers.</summary>
/// <remarks>
/// Keeps about a tenth of a second in hand. When sound arrives faster than it plays, the extra is
/// dropped: only what you hear is affected, never the recording.
/// </remarks>
internal sealed partial class SoundPlayer : IDisposable
{
    private const int Blocks = 12; // 20 ms each.
    private const int StartWith = 5;
    private const uint DefaultDevice = uint.MaxValue, Done = 1, Queued = 16;
    private static readonly uint HeaderBytes = (uint)Marshal.SizeOf<Header>();

    private readonly Lock _lock = new();
    private nint _device;
    private nint _memory;
    private int _next;

    /// <summary>Gets a value indicating whether the speakers could be opened.</summary>
    public bool IsPlaying => _device != 0;

    /// <summary>Gets or sets how loud it is, from 0 to 1.</summary>
    public float Volume { get; set; } = 1;

    /// <summary>Opens the speakers. Returns false if there are none.</summary>
    public bool Start()
    {
        lock (_lock)
        {
            if (_device != 0)
            {
                return true;
            }

            var format = new Format
            {
                Tag = 1,
                Channels = 2,
                SampleRate = LiveFeed.SampleRate,
                BytesPerSecond = LiveFeed.SampleRate * 4,
                BlockAlign = 4,
                Bits = 16,
            };
            if (Open(out _device, DefaultDevice, in format, 0, 0, 0) != 0)
            {
                _device = 0;
                return false;
            }

            int each = (int)HeaderBytes + LiveFeed.SoundBytes;
            _memory = Marshal.AllocHGlobal(each * Blocks);
            for (int i = 0; i < Blocks; i++)
            {
                var header = new Header { Data = DataAt(i), Length = LiveFeed.SoundBytes };
                Marshal.StructureToPtr(header, HeaderAt(i), false);
                _ = Prepare(_device, HeaderAt(i), HeaderBytes);
            }

            _next = 0;
            return true;
        }
    }

    /// <summary>Queues 20 ms of sound, or drops it if enough is waiting already.</summary>
    public void Play(byte[] block)
    {
        lock (_lock)
        {
            if (_device == 0)
            {
                return;
            }

            if (WaitingBlocks() == 0)
            {
                // Just started, or ran dry. A little silence gives the next blocks time to arrive.
                for (int i = 0; i < StartWith; i++)
                {
                    Queue(null);
                }
            }

            Queue(block);
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (_device == 0)
            {
                return;
            }

            _ = Reset(_device);
            for (int i = 0; i < Blocks; i++)
            {
                _ = Unprepare(_device, HeaderAt(i), HeaderBytes);
            }

            _ = Close(_device);
            Marshal.FreeHGlobal(_memory);
            _device = 0;
        }
    }

    public void Dispose() => Stop();

    [LibraryImport("winmm.dll", EntryPoint = "waveOutOpen")]
    private static partial uint Open(out nint device, uint id, in Format format, nint callback, nint instance, uint flags);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutPrepareHeader")]
    private static partial uint Prepare(nint device, nint header, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutUnprepareHeader")]
    private static partial uint Unprepare(nint device, nint header, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutWrite")]
    private static partial uint Write(nint device, nint header, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutReset")]
    private static partial uint Reset(nint device);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutClose")]
    private static partial uint Close(nint device);

    private nint HeaderAt(int i) => _memory + (i * (int)HeaderBytes);

    private nint DataAt(int i) => _memory + (Blocks * (int)HeaderBytes) + (i * LiveFeed.SoundBytes);

    private bool IsWaiting(int i)
    {
        uint flags = Marshal.PtrToStructure<Header>(HeaderAt(i)).Flags;
        return (flags & Queued) != 0 && (flags & Done) == 0;
    }

    private int WaitingBlocks() => Enumerable.Range(0, Blocks).Count(IsWaiting);

    private void Queue(byte[]? block)
    {
        if (IsWaiting(_next))
        {
            return;
        }

        byte[] sound = block?.ToArray() ?? new byte[LiveFeed.SoundBytes];
        float volume = Volume;
        if (volume < 1)
        {
            foreach (ref short sample in MemoryMarshal.Cast<byte, short>(sound.AsSpan()))
            {
                sample = (short)(sample * volume);
            }
        }

        Marshal.Copy(sound, 0, DataAt(_next), LiveFeed.SoundBytes);
        _ = Write(_device, HeaderAt(_next), HeaderBytes);
        _next = (_next + 1) % Blocks;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format
    {
        public ushort Tag, Channels;
        public uint SampleRate, BytesPerSecond;
        public ushort BlockAlign, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }
}
