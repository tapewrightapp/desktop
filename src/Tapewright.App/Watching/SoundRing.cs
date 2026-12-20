using Tapewright.Core;

namespace Tapewright.App.Watching;

/// <summary>Holds a little sound, and plays it very slightly faster or slower to stay in step.</summary>
/// <remarks>
/// The card and the speakers have clocks of their own, which drift apart. Dropping or repeating sound to
/// correct that can be heard. Changing the speed by less than a thousandth cannot.
/// </remarks>
internal sealed class SoundRing
{
    private const int Frames = WatchArguments.SampleRate * 2, Half = 16, Phases = 2048;

    private static readonly float[] Filter = MakeFilter();

    private readonly short[] _samples = new short[Frames * 2];
    private readonly Lock _lock = new();
    private long _written;
    private double _read;

    /// <summary>Gets how much sound has arrived, in seconds.</summary>
    public double Arrived
    {
        get
        {
            lock (_lock)
            {
                return _written / (double)WatchArguments.SampleRate;
            }
        }
    }

    /// <summary>Gets how much has been read, in seconds of the tape.</summary>
    public double Position
    {
        get
        {
            lock (_lock)
            {
                return _read / WatchArguments.SampleRate;
            }
        }
    }

    public void Write(ReadOnlySpan<short> stereo)
    {
        lock (_lock)
        {
            for (int i = 0; i + 1 < stereo.Length; i += 2)
            {
                int place = (int)(_written % Frames) * 2;
                (_samples[place], _samples[place + 1]) = (stereo[i], stereo[i + 1]);
                _written++;
            }

            if (_written - _read > Frames - (Half * 4))
            {
                _read = _written - (Frames / 2); // Nobody has listened for more than a second.
            }
        }
    }

    /// <summary>Skips to a place, for starting or after a long stop.</summary>
    /// <param name="seconds">Seconds of the tape.</param>
    public void MoveTo(double seconds)
    {
        lock (_lock)
        {
            _read = Math.Clamp(seconds * WatchArguments.SampleRate, Math.Max(0, _written - Frames + (Half * 4)), _written);
        }
    }

    /// <summary>Reads sound, or returns false and reads nothing if there is too little.</summary>
    /// <param name="stereo">Where it goes.</param>
    /// <param name="speed">1 for the tape's own speed.</param>
    /// <param name="volume">From 0 to 1.</param>
    public bool Read(Span<short> stereo, double speed, float volume)
    {
        lock (_lock)
        {
            int count = stereo.Length / 2;
            if (_read + (count * speed) + Half + 1 > _written)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                double at = _read + (i * speed);
                long whole = (long)at;
                int phase = (int)((at - whole) * Phases);
                float left = 0, right = 0;
                for (int tap = 0; tap < Half * 2; tap++)
                {
                    long from = whole - Half + 1 + tap;
                    if (from < 0)
                    {
                        continue;
                    }

                    int place = (int)(from % Frames) * 2;
                    float weight = Filter[(phase * Half * 2) + tap];
                    left += _samples[place] * weight;
                    right += _samples[place + 1] * weight;
                }

                stereo[i * 2] = (short)Math.Clamp(MathF.Round(left * volume), short.MinValue, short.MaxValue);
                stereo[(i * 2) + 1] = (short)Math.Clamp(MathF.Round(right * volume), short.MinValue, short.MaxValue);
            }

            _read += count * speed;
            return true;
        }
    }

    // A windowed sinc: the exact way to read between samples, cut off where it hardly matters.
    private static float[] MakeFilter()
    {
        var filter = new float[Phases * Half * 2];
        for (int phase = 0; phase < Phases; phase++)
        {
            double sum = 0;
            var row = new double[Half * 2];
            for (int tap = 0; tap < row.Length; tap++)
            {
                double x = tap - Half + 1 - (phase / (double)Phases);
                double window = 0.42 + (0.5 * Math.Cos(Math.PI * x / Half)) + (0.08 * Math.Cos(2 * Math.PI * x / Half));
                row[tap] = (x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x)) * window;
                sum += row[tap];
            }

            for (int tap = 0; tap < row.Length; tap++)
            {
                filter[(phase * row.Length) + tap] = (float)(row[tap] / sum);
            }
        }

        return filter;
    }
}
