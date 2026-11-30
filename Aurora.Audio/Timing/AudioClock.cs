namespace Aurora.Audio;

/// <summary>How an <see cref="AudioClock"/> was fed.</summary>
public enum ClockSource
{
    /// <summary>No observations yet.</summary>
    None,
    /// <summary>Per-packet device timestamps (hardware QPC): the intended mode.</summary>
    PacketTimestamps,
    /// <summary>
    /// Fallback for a source with no timestamps: the lower envelope of callback arrival times. Accurate only to the
    /// callback jitter and it carries the capture latency; documented limitation, never used when stamps exist.
    /// </summary>
    ArrivalLowerEnvelope,
}

/// <summary>
/// Maps audio sample positions (a counter of samples since the epoch began, including any synthetic fill) to the
/// monotonic <see cref="AudioTime"/> domain, and tracks the device clock's drift relative to that domain.
/// </summary>
/// <remarks>
/// <para>
/// <b>Model.</b> <c>time(n) = a + b·n</c>, with <c>b</c> the seconds-per-sample. <c>b</c> is the nominal
/// <c>1 / sampleRate</c> until enough history exists, then a least-squares fit over a sliding window of packet
/// observations (device clocks differ from QPC by tens of ppm and wander slowly, so a window of several seconds is
/// stable and a straight line follows it). The fit is clamped to ±<see cref="MaxDriftPpm"/> of nominal; a slope
/// outside that is evidence of a glitch, not drift, and is rejected (the nominal slope is used instead).
/// </para>
/// <para>
/// <b>Why not accumulate.</b> Time is never advanced by adding <c>1/fs</c> per sample or per packet; every
/// prediction comes from the fitted line, so rounding and jitter cannot accumulate. Observations from jittery
/// packet <i>arrival</i> times are never used when device timestamps exist.
/// </para>
/// <para>Owned by one thread (the analysis thread). Not thread-safe.</para>
/// </remarks>
internal sealed class AudioClock
{
    public const double MaxDriftPpm = 500;
    private const int MinFitObservations = 32;
    private const double MinFitSpanSeconds = 0.25;

    private readonly int _sampleRate;
    private readonly double _nominal;     // seconds per sample
    private readonly int _capacity;
    private readonly long[] _pos;
    private readonly double[] _sec;       // observation time in seconds on the AudioTime axis
    private int _count, _head;


    private double _b;
    private long _x0;
    private double _y0;

    public AudioClock(int sampleRate, int window = 512)
    {
        _sampleRate = sampleRate;
        _nominal = 1.0 / sampleRate;
        _capacity = window;
        _pos = new long[window];
        _sec = new double[window];
        Reset();
    }

    public ClockSource Source { get; private set; }
    public int Observations => _count;
    public bool IsEstablished => _count > 0;

    /// <summary>Fitted deviation of the device clock from the QPC domain in parts per million (positive = device runs slow, i.e. more seconds per sample).</summary>
    public double DriftPpm => (_b / _nominal - 1.0) * 1e6;

    /// <summary>RMS of the fit residuals over the window, in microseconds.</summary>
    public double ResidualRmsMicros { get; private set; }

    /// <summary>True if the last fitted slope was rejected as implausible.</summary>
    public bool SlopeRejected { get; private set; }

    public void Reset()
    {
        _count = 0; _head = 0; _b = _nominal; _x0 = 0; _y0 = 0;
        Source = ClockSource.None; ResidualRmsMicros = 0; SlopeRejected = false;
    }

    /// <summary>Records that sample <paramref name="position"/> was stamped <paramref name="stamp"/> by the device.</summary>
    public void ObserveStamp(long position, AudioTime stamp)
    {
        if (Source == ClockSource.ArrivalLowerEnvelope) Reset();
        Source = ClockSource.PacketTimestamps;
        Push(position, stamp.Seconds);
        Fit();
    }

    /// <summary>
    /// Fallback for sources without timestamps: records that sample <paramref name="endPosition"/> had arrived by
    /// <paramref name="arrival"/>. Arrival is always late by capture latency plus jitter, so the model is pinned to the
    /// lower envelope of the observations.
    /// </summary>
    public void ObserveArrival(long endPosition, AudioTime arrival)
    {
        if (Source == ClockSource.PacketTimestamps) return;     // stamps win; arrivals never mix in
        Source = ClockSource.ArrivalLowerEnvelope;
        Push(endPosition, arrival.Seconds);
        // nominal slope, offset = minimum of (arrival − n·b): the least-delayed packet defines the line
        double min = double.MaxValue;
        for (int i = 0; i < _count; i++) min = Math.Min(min, _sec[i] - _pos[i] * _nominal);
        _b = _nominal; _x0 = 0; _y0 = min;
        ResidualRmsMicros = 0;
    }

    /// <summary>The time at which sample <paramref name="position"/> is (was, or will be) on the device timeline.</summary>
    public AudioTime TimeOf(long position) => AudioTime.FromSeconds(_y0 + _b * (position - _x0));

    private void Push(long position, double seconds)
    {
        int idx = (_head + _count) % _capacity;
        if (_count == _capacity) { idx = _head; _head = (_head + 1) % _capacity; } else _count++;
        _pos[idx] = position;
        _sec[idx] = seconds;
    }

    private void Fit()
    {
        // Local origin = oldest observation in the window: keeps the sums small however long the epoch has run.
        int first = _head;
        long x0 = _pos[first];
        double y0 = _sec[first];
        double sx = 0, sy = 0;
        for (int i = 0; i < _count; i++)
        {
            int k = (_head + i) % _capacity;
            sx += _pos[k] - x0; sy += _sec[k] - y0;
        }
        double mx = sx / _count, my = sy / _count;

        double b = _nominal;
        double span = (_pos[(_head + _count - 1) % _capacity] - x0) * _nominal;
        SlopeRejected = false;
        if (_count >= MinFitObservations && span >= MinFitSpanSeconds)
        {
            double sxy = 0, sxx = 0;
            for (int i = 0; i < _count; i++)
            {
                int k = (_head + i) % _capacity;
                double dx = (_pos[k] - x0) - mx, dy = (_sec[k] - y0) - my;
                sxy += dx * dy; sxx += dx * dx;
            }
            if (sxx > 0)
            {
                double fitted = sxy / sxx;
                if (Math.Abs(fitted / _nominal - 1.0) * 1e6 <= MaxDriftPpm) b = fitted;
                else SlopeRejected = true;
            }
        }

        _b = b; _x0 = x0;
        _y0 = y0 + my - b * mx;                 // line passes through the window's centroid

        double ss = 0;
        for (int i = 0; i < _count; i++)
        {
            int k = (_head + i) % _capacity;
            double r = _sec[k] - (_y0 + b * (_pos[k] - x0));
            ss += r * r;
        }
        ResidualRmsMicros = Math.Sqrt(ss / _count) * 1e6;
    }
}
