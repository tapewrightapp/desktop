using System.Diagnostics;
using System.Runtime.InteropServices;
using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Plays from a <see cref="SoundRing"/>, and knows which moment of the tape is being heard.</summary>
internal sealed partial class Speakers : IDisposable
{
    private const int Blocks = 8, BlockFrames = 480; // 10 ms each.
    private const double MostChange = 0.001, Given = Blocks * BlockFrames / (double)WatchArguments.SampleRate;
    private const uint DefaultDevice = uint.MaxValue, Done = 1, Queued = 16, InSamples = 2;

    private static readonly uint HeaderBytes = (uint)Marshal.SizeOf<Header>();

    private readonly SoundRing _ring;
    private readonly Func<double> _picturesArrived;
    private readonly Lock _lock = new();
    private readonly Queue<(long End, double Media, bool IsSound)> _sent = new();
    private readonly Thread _thread;
    private readonly nint _device, _memory;
    private readonly long _started = Stopwatch.GetTimestamp();
    private volatile bool _closing;
    private long _queued;
    private double _hold, _latest, _clock = double.NaN;
    private long _latestAt, _clockAt;
    private int _next;
    private bool _playing;

    /// <param name="ring">What to play.</param>
    /// <param name="picturesArrived">Tells how far the pictures have come, so that the sound can wait for them.</param>
    public Speakers(SoundRing ring, Func<double> picturesArrived)
    {
        (_ring, _picturesArrived) = (ring, picturesArrived);
        var format = new Format
        {
            Tag = 1,
            Channels = 2,
            SampleRate = WatchArguments.SampleRate,
            BytesPerSecond = WatchArguments.SampleRate * 4,
            BlockAlign = 4,
            Bits = 16,
        };
        if (Open(out _device, DefaultDevice, in format, 0, 0, 0) != 0)
        {
            _device = 0; // Without speakers, an ordinary clock keeps the pictures going.
        }

        _memory = Marshal.AllocHGlobal(Blocks * ((int)HeaderBytes + (BlockFrames * 4)));
        for (int i = 0; i < Blocks; i++)
        {
            Marshal.StructureToPtr(new Header { Data = DataAt(i), Length = BlockFrames * 4 }, HeaderAt(i), false);
            if (_device != 0)
            {
                _ = Prepare(_device, HeaderAt(i), HeaderBytes);
            }
        }

        _ = BeginPeriod(1);
        _thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Watch sound" };
        _thread.Start();
    }

    /// <summary>Gets a value indicating whether there is something to listen with.</summary>
    public bool HasDevice => _device != 0;

    /// <summary>Gets or sets how loud it is, from 0 to 1.</summary>
    public float Volume { get; set; } = 1;

    /// <summary>Gets how much faster than the tape it plays to stay in step, where 0 is not at all.</summary>
    public double Correction { get; private set; }

    /// <summary>Gets how often the sound ran out.</summary>
    public int Gaps { get; private set; }

    /// <summary>Gets how far behind the arriving sound the speakers are kept, in seconds.</summary>
    public double Hold => _hold;

    /// <summary>Returns how long after its arrival the sound is heard, in seconds.</summary>
    public double Behind() => _ring.Arrived - Heard();

    /// <summary>Returns the moment of the tape that is heard right now, in seconds, or NaN before the start.</summary>
    /// <remarks>Windows updates its count in steps, which would make movement uneven, so this evens them out.</remarks>
    public double Heard()
    {
        lock (_lock)
        {
            if (!_playing)
            {
                return _clock;
            }

            long now = Stopwatch.GetTimestamp();
            double measured = _latest + Math.Min(0.05, Stopwatch.GetElapsedTime(_latestAt, now).TotalSeconds);
            double expected = _clock + Stopwatch.GetElapsedTime(_clockAt, now).TotalSeconds;
            _clock = double.IsNaN(expected) || Math.Abs(measured - expected) > 0.08 ? measured : expected + ((measured - expected) * 0.02);
            _clockAt = now;
            return _clock;
        }
    }

    public void Dispose()
    {
        _closing = true;
        _thread.Join();
        if (_device != 0)
        {
            _ = Reset(_device);
            for (int i = 0; i < Blocks; i++)
            {
                _ = Unprepare(_device, HeaderAt(i), HeaderBytes);
            }

            _ = Close(_device);
        }

        Marshal.FreeHGlobal(_memory);
        _ = EndPeriod(1);
    }

    /// <summary>Returns how fast to play so that the right amount of sound stays in hand.</summary>
    /// <param name="held">Seconds of sound waiting.</param>
    /// <param name="wanted">Seconds that should wait.</param>
    internal static double Speed(double held, double wanted) => 1 + Math.Clamp((held - wanted) * 0.02, -MostChange, MostChange);

    private void Run()
    {
        short[] block = new short[BlockFrames * 2];
        while (!_closing)
        {
            long played = Played();
            while (CanQueue(played))
            {
                Queue(Fill(block), block);
            }

            Follow(played);
            Thread.Sleep(3);
        }
    }

    private bool Fill(short[] block)
    {
        double arrived = _ring.Arrived, pictures = _picturesArrived();
        if (arrived > 1 && pictures > 0.5) // The first moments come in a burst and say nothing about later.
        {
            // Pictures come later than their sound, so the sound waits for the latest of them. What the speakers
            // have already been given takes a while to be heard, which covers part of that.
            double wanted = Math.Clamp(arrived - pictures - Given + 0.03, 0.08, 0.8);
            _hold = wanted > _hold ? wanted : _hold - ((_hold - wanted) * 0.0005);
        }

        if (!_playing)
        {
            if (arrived <= 2 || pictures <= 1.5)
            {
                Array.Clear(block);
                return false;
            }

            _ring.MoveTo(arrived - _hold);
            _playing = true;
        }

        double held = arrived - _ring.Position;
        if (held > _hold + 0.4)
        {
            _ring.MoveTo(arrived - _hold); // The computer slept, or was stuck for a moment.
        }

        double speed = Speed(held, _hold);
        Correction = speed - 1;
        if (_ring.Read(block, speed, Volume))
        {
            return true;
        }

        Array.Clear(block);
        Gaps++;
        _playing = false;
        return false;
    }

    private long Played()
    {
        if (_device == 0)
        {
            return (long)(Stopwatch.GetElapsedTime(_started).TotalSeconds * WatchArguments.SampleRate);
        }

        var time = new Time { Kind = InSamples };
        return Position(_device, ref time, (uint)Marshal.SizeOf<Time>()) == 0 && time.Kind == InSamples ? time.Value : 0;
    }

    private bool CanQueue(long played)
    {
        if (_device == 0)
        {
            return _queued - played < Blocks * BlockFrames;
        }

        uint flags = Marshal.PtrToStructure<Header>(HeaderAt(_next)).Flags;
        return (flags & Queued) == 0 || (flags & Done) != 0;
    }

    private void Queue(bool isSound, short[] block)
    {
        if (_device != 0)
        {
            Marshal.Copy(block, 0, DataAt(_next), block.Length);
            _ = Write(_device, HeaderAt(_next), HeaderBytes);
            _next = (_next + 1) % Blocks;
        }

        _queued += BlockFrames;
        _sent.Enqueue((_queued, _ring.Position, isSound));
    }

    private void Follow(long played)
    {
        while (_sent.TryPeek(out (long End, double Media, bool IsSound) sent) && sent.End < played && _sent.Count > 1)
        {
            _sent.Dequeue();
        }

        if (_sent.TryPeek(out (long End, double Media, bool IsSound) heard) && heard.IsSound)
        {
            lock (_lock)
            {
                _latest = heard.Media - (Math.Max(0, heard.End - played) / (double)WatchArguments.SampleRate);
                _latestAt = Stopwatch.GetTimestamp();
            }
        }
    }

    private nint HeaderAt(int i) => _memory + (i * (int)HeaderBytes);

    private nint DataAt(int i) => _memory + (Blocks * (int)HeaderBytes) + (i * BlockFrames * 4);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutOpen")]
    private static partial uint Open(out nint device, uint id, in Format format, nint callback, nint instance, uint flags);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutPrepareHeader")]
    private static partial uint Prepare(nint device, nint header, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutUnprepareHeader")]
    private static partial uint Unprepare(nint device, nint header, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutWrite")]
    private static partial uint Write(nint device, nint header, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutGetPosition")]
    private static partial uint Position(nint device, ref Time time, uint size);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutReset")]
    private static partial uint Reset(nint device);

    [LibraryImport("winmm.dll", EntryPoint = "waveOutClose")]
    private static partial uint Close(nint device);

    [LibraryImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static partial uint BeginPeriod(uint ms);

    [LibraryImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static partial uint EndPeriod(uint ms);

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

    [StructLayout(LayoutKind.Sequential)]
    private struct Time
    {
        public uint Kind, Value, Rest;
    }
}
