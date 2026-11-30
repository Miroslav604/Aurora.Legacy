using NAudio.Wave;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

/// <summary>
/// Drives <see cref="AudioIngest"/> directly with hand-built packets on virtual time, the way the device would: a packet is
/// stamped with its first sample's QPC time plus a fixed presentation lead, and arrives when its last sample exists.
/// </summary>
internal sealed class IngestHarness
{
    public const double Lead = 0.020;
    public readonly int Fs;
    public readonly ManualClock Clock = new();
    public readonly double BaseS;
    public readonly AudioEventJournal Journal = new(4096);
    public readonly BeatTimeline Timeline = new();
    public readonly List<AudioSnapshot> Snaps = new();
    public readonly AudioIngest Ingest;
    public readonly WaveFormat Wave;
    private long _nextSample;

    public IngestHarness(int fs = 48000, AudioIngestOptions? options = null, int channels = 1)
    {
        Fs = fs;
        BaseS = Clock.Now.Seconds;
        Wave = WaveFormat.CreateIeeeFloatWaveFormat(fs, channels);
        Ingest = new AudioIngest(fs, Clock, Journal, Timeline, Snaps.Add, options);
    }

    public double StreamStamp(long sample, double ppm = 0) => BaseS + Lead + sample / (double)Fs * (1 + ppm * 1e-6);

    /// <summary>Delivers samples [start, start+n) of <paramref name="source"/> (or silence) as one packet.</summary>
    public AudioPacket Packet(float[]? source, long start, int n, PacketFlags flags = PacketFlags.None, double arrivalJitter = 0, double ppm = 0, double stampOffset = 0)
    {
        var bytes = new byte[n * 4 * Wave.Channels];
        for (int i = 0; i < n; i++)
        {
            float v = source == null ? 0f : source[start + i];
            for (int c = 0; c < Wave.Channels; c++) BitConverter.TryWriteBytes(bytes.AsSpan((i * Wave.Channels + c) * 4, 4), v);
        }
        double endQpc = BaseS + (start + n) / (double)Fs * (1 + ppm * 1e-6);
        return new AudioPacket
        {
            Data = bytes, Bytes = bytes.Length, Frames = n, Format = Wave, Flags = flags, HasStamp = true,
            Stamp = AudioTime.FromSeconds(StreamStamp(start, ppm) + stampOffset),
            Arrival = AudioTime.FromSeconds(endQpc + arrivalJitter),
        };
    }

    /// <summary>Feeds a whole signal in packets of <paramref name="packetFrames"/>, advancing the virtual clock and pumping every 5 ms.</summary>
    public void Feed(float[]? source, long from, long to, int packetFrames = 480, double jitterMs = 0, double ppm = 0, Prng? rng = null)
    {
        rng ??= new Prng(5);
        for (long s = from; s < to; s += packetFrames)
        {
            int n = (int)Math.Min(packetFrames, to - s);
            double jit = jitterMs > 0 ? Math.Abs(rng.NextGaussian()) * jitterMs / 1000 : 0;
            var p = Packet(source, s, n, arrivalJitter: jit, ppm: ppm);
            PumpTo(p.Arrival.Seconds - BaseS);
            Clock.Set(p.Arrival);
            Ingest.Accept(p);
        }
        _nextSample = Math.Max(_nextSample, to);
    }

    private double _pumpedTo;

    /// <summary>Advances virtual time to <paramref name="seconds"/> (since base), calling Pump every 5 ms.</summary>
    public void PumpTo(double seconds)
    {
        for (double t = Math.Max(_pumpedTo, 0) + 0.005; t <= seconds; t += 0.005)
        {
            Clock.SetSeconds(BaseS + t);
            Ingest.Pump(Clock.Now);
            _pumpedTo = t;
        }
    }

    public void Idle(double seconds) => PumpTo(Math.Max(_pumpedTo, Clock.Now.Seconds - BaseS) + seconds);
}
