namespace Tapewright.Core;

/// <summary>Something in the sound worth a look.</summary>
[Flags]
public enum SoundMarks : byte
{
    None = 0,

    /// <summary>Samples at the very top of the scale, so the wave was probably cut off.</summary>
    Clip = 1,

    /// <summary>One sudden jump, as from a damaged spot on the tape.</summary>
    Click = 2,

    /// <summary>A moment of silence in the middle of sound.</summary>
    Gap = 4,
}

/// <summary>The extremes of one hundredth of a second, from -1 to 1.</summary>
public readonly record struct SoundColumn(float LeftLow, float LeftHigh, float RightLow, float RightHigh, SoundMarks Marks);

/// <summary>What the sound measures now. Levels are in decibels, where 0 is the loudest a file can hold.</summary>
public sealed record SoundReading
{
    /// <summary>The level shown for silence.</summary>
    public const double Floor = -120;

    /// <summary>Gets the highest sample since the last reading, for left and right.</summary>
    public required (double Left, double Right) Peak { get; init; }

    /// <summary>Gets the average level of the last 300 ms.</summary>
    public required (double Left, double Right) Average { get; init; }

    /// <summary>Gets the highest true peak since the start. Between two samples, a wave can rise above both.</summary>
    public required (double Left, double Right) TruePeak { get; init; }

    /// <summary>Gets loudness over 400 ms, in LUFS.</summary>
    public required double Momentary { get; init; }

    /// <summary>Gets loudness over 3 seconds, in LUFS.</summary>
    public required double ShortTerm { get; init; }

    /// <summary>Gets loudness since the start without the quiet parts, in LUFS.</summary>
    public required double Integrated { get; init; }

    /// <summary>Gets how far apart quiet and loud passages are, in LU.</summary>
    public required double Range { get; init; }

    /// <summary>Gets how alike both sides are: 1 for mono, 0 for unrelated and -1 for opposite.</summary>
    public required double Correlation { get; init; }

    /// <summary>Gets how far the middle of the wave is from zero, in percent of full scale, for the worse side.</summary>
    public required double Offset { get; init; }

    public required long Clipped { get; init; }

    public required int Clicks { get; init; }

    public required int Gaps { get; init; }

    /// <summary>Gets which of the tape's sound tracks seems to play.</summary>
    public required SoundTrack Track { get; init; }

    /// <summary>Gets how much sound was measured.</summary>
    public required TimeSpan Length { get; init; }
}

/// <summary>Measures sound as broadcast meters do.</summary>
/// <remarks>
/// Loudness follows ITU-R BS.1770 and EBU R 128. Only 48 kHz stereo is supported, which is all that tapes need.
/// One thread may add sound while others read.
/// </remarks>
public sealed class SoundAnalyser
{
    public const int SampleRate = 48000;

    /// <summary>How many samples one <see cref="SoundColumn"/> covers.</summary>
    public const int ColumnSamples = SampleRate / 100;

    /// <summary>How many columns are remembered: two minutes.</summary>
    public const int Columns = 12000;

    /// <summary>How many samples the spectrum looks at.</summary>
    public const int SpectrumSamples = 8192;

    private const int StepSamples = SampleRate / 10, Taps = 12, Bins = 800, AverageSteps = 30;
    private const double QuietestLoudness = -70;

    private static readonly double[,] Between = MakeBetween();
    private static readonly double[] Window = [.. Enumerable.Range(0, SpectrumSamples).Select(i => 0.5 - (0.5 * Math.Cos(2 * Math.PI * i / SpectrumSamples)))];

    private readonly Lock _lock = new();
    private readonly Channel[] _channels = [new(), new()];
    private readonly SoundColumn[] _columns = new SoundColumn[Columns];
    private readonly float[] _recent = new float[SpectrumSamples * 2];
    private readonly double[] _steps = new double[30];
    private readonly double[] _products = new double[AverageSteps];
    private readonly Histogram _blocks = new(), _passages = new();
    private SoundMarks _marks;
    private long _samples, _stepCount, _columnCount, _clipped;
    private double _product;
    private int _clicks, _gaps, _quiet;
    private long _lastClick = long.MinValue / 2;
    private double _sounding;
    private Bands _bands = new();

    /// <summary>Forgets everything.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _channels[0] = new Channel();
            _channels[1] = new Channel();
            Array.Clear(_columns);
            Array.Clear(_recent);
            Array.Clear(_steps);
            Array.Clear(_products);
            _blocks.Clear();
            _passages.Clear();
            _marks = SoundMarks.None;
            (_samples, _stepCount, _columnCount, _clipped, _product) = (0, 0, 0, 0, 0);
            (_clicks, _gaps, _quiet, _lastClick, _sounding) = (0, 0, 0, long.MinValue / 2, 0);
            _bands = new Bands();
        }
    }

    /// <summary>Adds sound: left, right, left, right.</summary>
    public void Add(ReadOnlySpan<short> stereo)
    {
        lock (_lock)
        {
            for (int i = 0; i + 1 < stereo.Length; i += 2)
            {
                Add(stereo[i], stereo[i + 1]);
            }
        }
    }

    /// <summary>Returns the measurements, and starts a new <see cref="SoundReading.Peak"/>.</summary>
    public SoundReading Read()
    {
        lock (_lock)
        {
            Channel left = _channels[0], right = _channels[1];
            int steps = (int)Math.Min(AverageSteps, _samples / ColumnSamples);
            double power = Math.Sqrt(left.AveragePower(steps) * right.AveragePower(steps));
            var reading = new SoundReading
            {
                Peak = (Decibels(left.Peak), Decibels(right.Peak)),
                Average = (Power(left.AveragePower(steps)), Power(right.AveragePower(steps))),
                TruePeak = (Decibels(left.TruePeak), Decibels(right.TruePeak)),
                Momentary = Loudness(4),
                ShortTerm = Loudness(30),
                Integrated = _blocks.Gated(10),
                Range = _passages.Spread(),
                Correlation = power < 1e-9 || steps == 0 ? 0 : Math.Clamp(_products.Sum() / (steps * ColumnSamples) / power, -1, 1),
                Offset = _samples == 0 ? 0 : 100 * (Math.Abs(left.Sum) > Math.Abs(right.Sum) ? left.Sum : right.Sum) / _samples,
                Clipped = _clipped,
                Clicks = _clicks,
                Gaps = _gaps,
                Track = _bands.Detector.Track,
                Length = TimeSpan.FromSeconds(_samples / (double)SampleRate),
            };
            (left.Peak, right.Peak) = (0, 0);
            return reading;
        }
    }

    /// <summary>Copies the newest columns, oldest first. Columns from before the start are silent.</summary>
    /// <returns>How many columns there have been, so that a moving picture can stay steady.</returns>
    public long CopyColumns(Span<SoundColumn> to)
    {
        lock (_lock)
        {
            for (int i = 0; i < to.Length; i++)
            {
                long column = _columnCount - to.Length + i;
                to[i] = column < 0 || to.Length - i > Columns ? default : _columns[column % Columns];
            }

            return _columnCount;
        }
    }

    /// <summary>Returns the level of each frequency now, for left and right. Entry i is for i * 48000 / 8192 Hz.</summary>
    public (float[] Left, float[] Right) Spectrum()
    {
        double[] real = new double[SpectrumSamples], imaginary = new double[SpectrumSamples];
        lock (_lock)
        {
            for (int i = 0; i < SpectrumSamples; i++)
            {
                int place = (int)((_samples + i) % SpectrumSamples) * 2;
                (real[i], imaginary[i]) = (_recent[place] * Window[i], _recent[place + 1] * Window[i]);
            }
        }

        // Both sides at once: one as the real part, one as the imaginary part.
        Transform(real, imaginary);
        float[] left = new float[SpectrumSamples / 2], right = new float[SpectrumSamples / 2];
        for (int i = 1; i < left.Length; i++)
        {
            int mirror = SpectrumSamples - i;
            double a = (real[i] + real[mirror]) / 2, b = (imaginary[i] - imaginary[mirror]) / 2;
            double c = (imaginary[i] + imaginary[mirror]) / 2, d = (real[mirror] - real[i]) / 2;
            left[i] = (float)Decibels(Math.Sqrt((a * a) + (b * b)) * 4 / SpectrumSamples);
            right[i] = (float)Decibels(Math.Sqrt((c * c) + (d * d)) * 4 / SpectrumSamples);
        }

        (left[0], right[0]) = (left[1], right[1]);
        return (left, right);
    }

    private static double Decibels(double amplitude) => amplitude <= 1e-6 ? SoundReading.Floor : 20 * Math.Log10(amplitude);

    private static double Power(double power) => power <= 1e-12 ? SoundReading.Floor : 10 * Math.Log10(power);

    private static double LoudnessOf(double power) => power <= 1e-12 ? SoundReading.Floor : -0.691 + (10 * Math.Log10(power));

    private void Add(short leftSample, short rightSample)
    {
        double left = leftSample / 32768.0, right = rightSample / 32768.0;
        int place = (int)(_samples % SpectrumSamples) * 2;
        (_recent[place], _recent[place + 1]) = ((float)left, (float)right);
        bool jumps = _channels[0].Add(left) | _channels[1].Add(right);
        _product += left * right;
        _bands.Add(left, right);

        int cut = (IsFull(leftSample) ? 1 : 0) + (IsFull(rightSample) ? 1 : 0);
        if (cut > 0)
        {
            _clipped += cut;
            _marks |= SoundMarks.Clip;
        }

        // One damaged spot makes several jumps.
        if (jumps && _samples > SampleRate / 2)
        {
            if (_samples - _lastClick > SampleRate / 50)
            {
                _clicks++;
                _marks |= SoundMarks.Click;
            }

            _lastClick = _samples;
        }

        _samples++;
        if (_samples % ColumnSamples == 0)
        {
            EndColumn();
        }

        if (_samples % StepSamples == 0)
        {
            EndStep();
        }

        if (_samples % SampleRate == 0)
        {
            _bands.EndSecond();
        }
    }

    private static bool IsFull(short sample) => sample is >= 32766 or <= -32767;

    private void EndColumn()
    {
        Channel left = _channels[0], right = _channels[1];
        double power = Math.Max(left.ColumnPower, right.ColumnPower) / ColumnSamples;

        // Even an empty tape hisses. Real silence for a moment means that something was lost.
        if (power < 1e-8)
        {
            _quiet++;
        }
        else
        {
            if (_quiet is > 0 and < 100 && _sounding > 1e-5)
            {
                _gaps++;
                _marks |= SoundMarks.Gap;
            }

            _quiet = 0;
            _sounding += (power - _sounding) * 0.02;
        }

        _columns[_columnCount % Columns] = new SoundColumn((float)left.Low, (float)left.High, (float)right.Low, (float)right.High, _marks);
        _products[_columnCount % AverageSteps] = _product;
        left.EndColumn(_columnCount);
        right.EndColumn(_columnCount);
        _columnCount++;
        (_marks, _product) = (SoundMarks.None, 0);
    }

    private void EndStep()
    {
        _steps[_stepCount % _steps.Length] = (_channels[0].TakeWeighted() + _channels[1].TakeWeighted()) / StepSamples;
        _stepCount++;
        if (_stepCount >= 4)
        {
            _blocks.Add(Mean(4));
        }

        if (_stepCount >= 30)
        {
            _passages.Add(Mean(30));
        }
    }

    private double Mean(int steps)
    {
        double sum = 0;
        for (int i = 1; i <= steps; i++)
        {
            sum += _steps[(_stepCount - i) % _steps.Length];
        }

        return sum / steps;
    }

    private double Loudness(int steps) => _stepCount < steps ? SoundReading.Floor : LoudnessOf(Mean(steps));

    private static double[,] MakeBetween()
    {
        double[,] filter = new double[3, Taps];
        for (int phase = 0; phase < 3; phase++)
        {
            double sum = 0;
            for (int i = 0; i < Taps; i++)
            {
                double x = i - ((Taps / 2) - 1) - ((phase + 1) / 4.0);
                double wide = 0.5 + (0.5 * Math.Cos(Math.PI * x / (Taps / 2)));
                sum += filter[phase, i] = Math.Sin(Math.PI * x) / (Math.PI * x) * wide;
            }

            for (int i = 0; i < Taps; i++)
            {
                filter[phase, i] /= sum;
            }
        }

        return filter;
    }

    private static void Transform(double[] real, double[] imaginary)
    {
        int count = real.Length;
        for (int i = 1, j = 0; i < count; i++)
        {
            int bit = count >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imaginary[i], imaginary[j]) = (imaginary[j], imaginary[i]);
            }
        }

        for (int size = 2; size <= count; size <<= 1)
        {
            double angle = -2 * Math.PI / size;
            for (int k = 0; k < size / 2; k++)
            {
                (double sin, double cos) = Math.SinCos(angle * k);
                for (int a = k; a < count; a += size)
                {
                    int b = a + (size / 2);
                    double x = (real[b] * cos) - (imaginary[b] * sin), y = (real[b] * sin) + (imaginary[b] * cos);
                    (real[b], imaginary[b]) = (real[a] - x, imaginary[a] - y);
                    (real[a], imaginary[a]) = (real[a] + x, imaginary[a] + y);
                }
            }
        }
    }

    /// <summary>Measures what tells one sound track from another.</summary>
    private sealed class Bands
    {
        private readonly Filter[] _high = [new(12000, true), new(12000, true), new(15000, false), new(15000, false)];
        private readonly Filter[] _top = [new(17000, true), new(17000, true)];
        private double _middle, _side, _highs, _tops;

        public SoundTrackDetector Detector { get; } = new();

        public void Add(double left, double right)
        {
            double middle = (left + right) / 2, side = (left - right) / 2, high = middle, top = middle;
            foreach (Filter filter in _high)
            {
                high = filter.Next(high);
            }

            foreach (Filter filter in _top)
            {
                top = filter.Next(top);
            }

            _middle += middle * middle;
            _side += side * side;
            _highs += high * high;
            _tops += top * top;
        }

        public void EndSecond()
        {
            Detector.Add(new(Power(_middle / SampleRate), Power(_side / SampleRate), Power(_highs / SampleRate), Power(_tops / SampleRate)));
            (_middle, _side, _highs, _tops) = (0, 0, 0, 0);
        }
    }

    /// <summary>Keeps what is above or below a frequency.</summary>
    private sealed class Filter
    {
        private readonly double _b0, _b1, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        public Filter(double frequency, bool isHigh)
        {
            (double sin, double cos) = Math.SinCos(2 * Math.PI * frequency / SampleRate);
            double alpha = sin / Math.Sqrt(2), all = 1 + alpha;
            _b1 = (isHigh ? -(1 + cos) : 1 - cos) / all;
            _b0 = Math.Abs(_b1) / 2;
            (_a1, _a2) = (-2 * cos / all, (1 - alpha) / all);
        }

        public double Next(double x)
        {
            double y = (_b0 * (x + _x2)) + (_b1 * _x1) - (_a1 * _y1) - (_a2 * _y2);
            (_x2, _x1, _y2, _y1) = (_x1, x, _y1, y);
            return y;
        }
    }

    private sealed class Channel
    {
        // A click is sharp, and stands alone. A drum or a consonant is sharp too, but more sound follows it.
        private const double SmallestJump = 0.04, Usual = 10, Around = 5;
        private const int Near = 6, Far = 48;

        private readonly double[] _powers = new double[AverageSteps];
        private readonly double[] _last = new double[Taps];
        private readonly double[] _bends = new double[128];
        private double _x1, _x2, _y1, _y2, _z1, _z2, _weighted, _usual = 1e-6;
        private int _at, _bendAt;

        public double Peak { get; set; }

        public double TruePeak { get; private set; }

        public double Sum { get; private set; }

        public double Low { get; private set; }

        public double High { get; private set; }

        public double ColumnPower { get; private set; }

        /// <summary>Adds a sample. Returns whether there was a click a thousandth of a second ago.</summary>
        public bool Add(double x)
        {
            double size = Math.Abs(x);
            Peak = Math.Max(Peak, size);
            (Low, High) = (Math.Min(Low, x), Math.Max(High, x));
            Sum += x;
            ColumnPower += x * x;

            _last[_at] = x;
            _at = (_at + 1) % Taps;
            TruePeak = Math.Max(TruePeak, size);
            if (size > TruePeak * 0.5)
            {
                for (int phase = 0; phase < 3; phase++)
                {
                    double between = 0;
                    for (int i = 0; i < Taps; i++)
                    {
                        between += _last[(_at + i) % Taps] * Between[phase, i];
                    }

                    TruePeak = Math.Max(TruePeak, Math.Abs(between));
                }
            }

            double bend = x - (2 * _x1) + _x2;
            double power = bend * bend;
            _bends[_bendAt] = Math.Abs(bend);
            bool jumps = IsClick(_bends[(_bendAt - Far) & 127]);
            _bendAt = (_bendAt + 1) & 127;
            _usual += (Math.Min(power, _usual * 50) - _usual) * 0.0005;
            _usual = Math.Max(_usual, 1e-9);

            // The two filters of BS.1770: a head in the way, then ears that hardly notice deep sound.
            double y = (1.53512485958697 * x) - (2.69169618940638 * _x1) + (1.19839281085285 * _x2) + (1.69065929318241 * _y1) - (0.73248077421585 * _y2);
            double z = y - (2 * _y1) + _y2 + (1.99004745483398 * _z1) - (0.99007225036621 * _z2);
            (_x2, _x1, _y2, _y1, _z2, _z1) = (_x1, x, _y1, y, _z1, z);
            _weighted += z * z;
            return jumps;
        }

        private bool IsClick(double bend)
        {
            if (bend < SmallestJump || bend * bend < _usual * Usual * Usual)
            {
                return false;
            }

            double around = 0;
            for (int i = Near; i <= Far; i++)
            {
                around = Math.Max(around, Math.Max(_bends[(_bendAt - Far + i) & 127], _bends[(_bendAt - Far - i) & 127]));
            }

            return bend > around * Around;
        }

        public void EndColumn(long column)
        {
            _powers[column % AverageSteps] = ColumnPower;
            (Low, High, ColumnPower) = (0, 0, 0);
        }

        public double AveragePower(int columns) => columns == 0 ? 0 : _powers.Sum() / (columns * ColumnSamples);

        public double TakeWeighted()
        {
            double sum = _weighted;
            _weighted = 0;
            return sum;
        }
    }

    /// <summary>Counts how often each loudness occurred, so that hours take no more room than seconds.</summary>
    private sealed class Histogram
    {
        private readonly long[] _counts = new long[Bins];
        private readonly double[] _powers = new double[Bins];

        public void Clear()
        {
            Array.Clear(_counts);
            Array.Clear(_powers);
        }

        public void Add(double power)
        {
            double loudness = LoudnessOf(power);
            if (loudness > QuietestLoudness)
            {
                int bin = Math.Min(Bins - 1, (int)((loudness - QuietestLoudness) * 10));
                _counts[bin]++;
                _powers[bin] += power;
            }
        }

        /// <summary>Returns the loudness of everything that is not much quieter than the average.</summary>
        public double Gated(double below)
        {
            double average = From(0);
            return average <= SoundReading.Floor ? average : From(BinOf(average - below));
        }

        /// <summary>Returns the distance between the quietest tenth and the loudest twentieth.</summary>
        public double Spread()
        {
            double average = From(0);
            if (average <= SoundReading.Floor)
            {
                return 0;
            }

            int from = BinOf(average - 20);
            long all = _counts.AsSpan(from).ToArray().Sum();
            return (At(from, all * 0.95) - At(from, all * 0.1)) / 10.0;
        }

        private static int BinOf(double loudness) => Math.Clamp((int)((loudness - QuietestLoudness) * 10), 0, Bins - 1);

        private int At(int from, double wanted)
        {
            long seen = 0;
            for (int i = from; i < Bins; i++)
            {
                seen += _counts[i];
                if (seen >= wanted)
                {
                    return i;
                }
            }

            return Bins - 1;
        }

        private double From(int bin)
        {
            long count = 0;
            double power = 0;
            for (int i = bin; i < Bins; i++)
            {
                count += _counts[i];
                power += _powers[i];
            }

            return count == 0 ? SoundReading.Floor : LoudnessOf(power / count);
        }
    }
}
