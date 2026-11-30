using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Signals;
using NAudio.Wave;

namespace Aurora.Audio.Bench.Replay;

/// <summary>A hand-driven monotonic clock for virtual-time replay and tests.</summary>
public sealed class ManualClock : IMonotonicClock
{
    private long _ticks;
    public ManualClock(double startSeconds = 1000) => _ticks = AudioTime.FromSeconds(startSeconds).Ticks;
    public AudioTime Now => new(Volatile.Read(ref _ticks));
    public void Set(AudioTime t) => Volatile.Write(ref _ticks, t.Ticks);
    public void SetSeconds(double s) => Set(AudioTime.FromSeconds(s));
    public void Advance(double seconds) => Set(Now.AddSeconds(seconds));
}

/// <summary>A consumer polled at its own ticks during a Stage 1 replay, reading the production read-side APIs.</summary>
public interface IReplayConsumer
{
    IReadOnlyList<double> TickTimes(double durationSeconds);
    void OnTick(double virtualSeconds, AudioTime now, IAudioTimeline timeline, IAudioEventStream events, AudioSnapshot? latest);
}

public sealed class Stage1Result
{
    public required ReplayResult Replay { get; init; }
    public required IAudioTimeline Timeline { get; init; }
    public required IAudioEventStream Events { get; init; }
    public required AudioClockReport Clock { get; init; }
    public required IngestReport Ingest { get; init; }
    public required double ClockBaseSeconds { get; init; }
    public required double LeadSeconds { get; init; }
}

public sealed record AudioClockReport(double DriftPpm, double ResidualRmsMicros, ClockSource Source);
public sealed record IngestReport(long Packets, long SyntheticSamples, long OverlapTrimmed, int Epochs, double StampLeadSeconds);

/// <summary>
/// Replays a signal through the Stage 1 production path — <c>AudioIngest</c> with device packet timestamps, gap bridging,
/// the clock, journal and beat grid — on virtual time. Packets get stamps the way the device stamps them (presentation
/// time = QPC time of the first sample + a fixed lead, on a clock that may drift from the monotonic one), and arrive
/// according to the <see cref="PacketPlan"/>. The harness knows the lead and the drift; the code under test does not.
/// </summary>
public static class Stage1Replay
{
    public const double PumpSeconds = 0.005;

    internal static Stage1Result Run(string id, float[] mono, int fs, PacketPlan plan, CaptureFormat? format = null,
        IReadOnlyList<IReplayConsumer>? consumers = null, AudioIngestOptions? ingestOptions = null, Action<AudioIngest>? configure = null)
    {
        format ??= CaptureFormat.Default(fs);
        var wave = format.Float32 ? WaveFormat.CreateIeeeFloatWaveFormat(fs, format.Channels) : new WaveFormat(fs, 16, format.Channels);
        var clock = new ManualClock();
        double baseS = clock.Now.Seconds;
        double lead = plan.StampLeadMs / 1000.0;
        double slope = 1.0 + plan.DriftPpm * 1e-6;                    // QPC seconds per device second

        var journal = new AudioEventJournal(4096);
        var timeline = new BeatTimeline();
        var frames = new List<ReplayFrame>();
        var rng = new Prng(plan.Seed);

        int firstEpoch = 1;
        AudioIngest? ingest = null;
        ingest = new AudioIngest(fs, clock, journal, timeline, snap =>
        {
            double producedS = snap.ProducedAt.Seconds - baseS;
            // What Audio reported, expressed in the truth (source) domain by removing the harness's own lead and drift.
            double reported = (snap.AudioTime.Seconds - baseS - lead) / slope;
            // When the hop's last sample truly existed: exact while the stream is in its first epoch (positions equal source samples).
            double trueEnd = snap.Epoch == firstEpoch ? (snap.FrameId + 1) * (double)AudioPipeline.HopSize / fs : reported;
            frames.Add(new ReplayFrame
            {
                Snapshot = snap,
                ArrivalSeconds = reported,
                SourceEndSeconds = trueEnd,
                PublishedSeconds = producedS,
                ProcessingMicros = 0,
            });
        }, ingestOptions);
        configure?.Invoke(ingest);

        // packets
        var gaps = (plan.Interruptions ?? Array.Empty<Interruption>())
            .Select(g => (Start: (long)Math.Round(g.StartSeconds * fs), End: (long)Math.Round((g.StartSeconds + g.DurationSeconds) * fs))).OrderBy(g => g.Start).ToList();
        var packets = new List<(double Arrival, AudioPacket P)>();
        long pos = 0;
        double lastArrival = 0;
        while (pos < mono.Length)
        {
            long end = Math.Min(pos + plan.FramesPerPacket, mono.Length);
            var gap = gaps.FirstOrDefault(g => g.End > pos && g.Start < end);
            if (gap != default)
            {
                if (pos < gap.Start) end = gap.Start;
                else { pos = Math.Min(gap.End, mono.Length); continue; }
            }
            int n = (int)(end - pos);
            var block = new float[n];
            Array.Copy(mono, pos, block, 0, n);
            byte[] bytes = Encode(block, format);

            double qpcStart = pos / (double)fs * slope;                              // QPC seconds when the first sample exists
            double qpcEnd = end / (double)fs * slope;
            double jitter = plan.JitterSigmaMs > 0 ? Math.Abs(rng.NextGaussian()) * plan.JitterSigmaMs / 1000.0 : 0;
            double arrival = Math.Max(lastArrival, qpcEnd + plan.LatencyMs / 1000.0 + jitter);
            lastArrival = arrival;
            packets.Add((arrival, new AudioPacket
            {
                Data = bytes, Bytes = bytes.Length, Frames = n, Format = wave, HasStamp = true,
                Stamp = AudioTime.FromSeconds(baseS + qpcStart + lead + (plan.StampJitterMicros > 0 ? rng.NextGaussian() * plan.StampJitterMicros * 1e-6 : 0)),
                Arrival = AudioTime.FromSeconds(baseS + arrival),
                DevicePosition = pos,
            }));
            pos = end;
        }

        // merged virtual-time loop: packets, pump ticks, consumer ticks
        double duration = mono.Length / (double)fs;
        var ticks = new List<(double T, IReplayConsumer C)>();
        foreach (var c in consumers ?? Array.Empty<IReplayConsumer>())
            foreach (var t in c.TickTimes(duration + 1)) ticks.Add((t, c));
        ticks.Sort((a, b) => a.T.CompareTo(b.T));
        int ti = 0;

        void ConsumerTicksUpTo(double t)
        {
            while (ti < ticks.Count && ticks[ti].T <= t)
            {
                clock.SetSeconds(baseS + ticks[ti].T);
                ticks[ti].C.OnTick(ticks[ti].T, clock.Now, timeline, journal, null);
                ti++;
            }
        }

        double nextPump = PumpSeconds;
        foreach (var (arrival, p) in packets)
        {
            while (nextPump <= arrival)
            {
                ConsumerTicksUpTo(nextPump);
                clock.SetSeconds(baseS + nextPump);
                ingest.Pump(clock.Now);
                nextPump += PumpSeconds;
            }
            ConsumerTicksUpTo(arrival);
            clock.SetSeconds(baseS + arrival);
            ingest.Accept(p);
        }
        double endT = duration * slope + 1.0;
        while (nextPump <= endT)
        {
            ConsumerTicksUpTo(nextPump);
            clock.SetSeconds(baseS + nextPump);
            ingest.Pump(clock.Now);
            nextPump += PumpSeconds;
        }
        ConsumerTicksUpTo(endT);

        // Re-express reported time in the truth domain: the harness removes its own lead and drift; Audio never did.
        var rep = new ReplayResult
        {
            ScenarioId = id, PlanName = plan.Name + "/stage1", SampleRate = fs, SourceSeconds = duration, Frames = frames,
            PacketCount = packets.Count, WallSeconds = 0, AllocatedBytes = 0,
        };
        return new Stage1Result
        {
            Replay = rep, Timeline = timeline, Events = journal, ClockBaseSeconds = baseS, LeadSeconds = lead,
            Clock = new AudioClockReport(ingest.Clock.DriftPpm, ingest.Clock.ResidualRmsMicros, ingest.Clock.Source),
            Ingest = new IngestReport(ingest.Stats.PacketsAccepted, ingest.Stats.SyntheticSamples, ingest.Stats.OverlapSamplesTrimmed, ingest.Stats.Epochs, ingest.Stats.StampLeadSeconds),
        };
    }

    public static Stage1Result Run(Scenario s, PacketPlan plan, CaptureFormat? format = null, IReadOnlyList<IReplayConsumer>? consumers = null) =>
        Run(s.Id, s.Samples, s.SampleRate, plan, format, consumers);

    private static byte[] Encode(float[] mono, CaptureFormat f)
    {
        int bps = f.Float32 ? 4 : 2;
        var bytes = new byte[mono.Length * f.Channels * bps];
        int o = 0;
        for (int i = 0; i < mono.Length; i++)
            for (int c = 0; c < f.Channels; c++)
            {
                if (f.Float32) { BitConverter.TryWriteBytes(bytes.AsSpan(o, 4), mono[i]); o += 4; }
                else { BitConverter.TryWriteBytes(bytes.AsSpan(o, 2), (short)Math.Clamp((int)Math.Round(mono[i] * 32767f), -32768, 32767)); o += 2; }
            }
        return bytes;
    }
}
