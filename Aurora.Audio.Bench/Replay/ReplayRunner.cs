using System.Diagnostics;
using NAudio.Wave;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Bench.Replay;

/// <summary>One processed hop, with everything the harness knows about when it was produced.</summary>
public sealed class ReplayFrame
{
    public required AudioSnapshot Snapshot { get; init; }

    /// <summary>Virtual arrival time of the callback that carried this hop (seconds since the run's T0). Equals <c>CapturedAt − T0</c>.</summary>
    public double ArrivalSeconds { get; init; }

    /// <summary>Source-clock time (seconds) at which the hop's last sample existed — i.e. when an instantaneous, zero-latency capture could have emitted it.</summary>
    public double SourceEndSeconds { get; init; }

    /// <summary>Real (stopwatch) microseconds from the start of the push that produced this hop until the snapshot was published.</summary>
    public double ProcessingMicros { get; init; }

    /// <summary>When the snapshot became readable by a consumer (seconds since T0). Legacy replay: the callback arrival; Stage 1 replay: the publication instant.</summary>
    public double? PublishedSeconds { get; init; }
    public double AvailableSeconds => PublishedSeconds ?? ArrivalSeconds;
}

public sealed class ReplayResult
{
    public required string ScenarioId { get; init; }
    public required string PlanName { get; init; }
    public required int SampleRate { get; init; }
    public required double SourceSeconds { get; init; }
    public required List<ReplayFrame> Frames { get; init; }
    public int PacketCount { get; init; }
    public double WallSeconds { get; init; }
    public long AllocatedBytes { get; init; }
    /// <summary>Real microseconds per hop for pushes that produced exactly one hop (the clean per-hop cost samples).</summary>
    public List<double> PerHopMicros { get; init; } = new();

    public static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public double RealtimeFactor => WallSeconds > 0 ? SourceSeconds / WallSeconds : double.PositiveInfinity;
}

/// <summary>
/// Drives the production <see cref="AudioPipeline"/> — the same class <c>AudioService</c> uses — with a signal cut
/// into simulated capture packets. The format conversion (<c>AudioService.ConvertToMono</c>), the sample buffering,
/// the hop timestamping and the whole DSP chain are production code; only the clock and the packet source are
/// simulated. Time is virtual: arrival times are computed, never slept.
/// </summary>
public static class ReplayRunner
{
    public static ReplayResult Run(string id, float[] mono, int sampleRate, PacketPlan plan, CaptureFormat? format = null)
    {
        format ??= CaptureFormat.Default(sampleRate);
        if (format.SampleRate != sampleRate) throw new ArgumentException("Format sample rate must match the signal.");

        var wave   = format.Float32 ? WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, format.Channels)
                                    : new WaveFormat(sampleRate, 16, format.Channels);
        var frames = new List<ReplayFrame>(mono.Length / AudioPipeline.HopSize + 4);
        var perHop = new List<double>();
        var rng    = new Prng(plan.Seed);

        double arrivalS = 0;
        // delivered-index → source-index map (segments), to keep ground-truth alignment across interruptions
        var segDelivered = new List<long> { 0 };
        var segSource    = new List<long> { 0 };
        long delivered = 0;
        long MapToSource(long deliveredPos)
        {
            int i = segDelivered.BinarySearch(deliveredPos);
            if (i < 0) i = ~i - 1;
            return segSource[i] + (deliveredPos - segDelivered[i]);
        }

        long pushStart = 0;
        var sw = Stopwatch.StartNew();
        var pipeline = new AudioPipeline(sampleRate, snap =>
        {
            double procUs = (Stopwatch.GetTimestamp() - pushStart) * 1e6 / Stopwatch.Frequency;
            long deliveredEnd = (snap.FrameId + 1) * AudioPipeline.HopSize;
            frames.Add(new ReplayFrame
            {
                Snapshot = snap,
                ArrivalSeconds = arrivalS,
                SourceEndSeconds = MapToSource(deliveredEnd) / (double)sampleRate,
                ProcessingMicros = procUs,
            });
        });

        var gaps = (plan.Interruptions ?? Array.Empty<Interruption>())
            .Select(g => (Start: (long)Math.Round(g.StartSeconds * sampleRate), End: (long)Math.Round((g.StartSeconds + g.DurationSeconds) * sampleRate)))
            .OrderBy(g => g.Start).ToList();

        long allocated = 0, packets = 0;
        double lastArrival = 0;
        long pos = 0;
        while (pos < mono.Length)
        {
            long end = Math.Min(pos + plan.FramesPerPacket, mono.Length);

            // An interruption swallows whole packets whose data falls inside it. Packets straddling an edge are cut.
            var gap = gaps.FirstOrDefault(g => g.End > pos && g.Start < end);
            if (gap != default)
            {
                if (pos < gap.Start) end = gap.Start;                   // deliver the part before the gap
                else { pos = Math.Min(gap.End, mono.Length); continue; } // inside the gap: lost
            }

            int n = (int)(end - pos);
            var block = new float[n];
            Array.Copy(mono, pos, block, 0, n);

            // New contiguous run after a gap: record the map segment.
            if (segSource[^1] + (delivered - segDelivered[^1]) != pos)
            { segDelivered.Add(delivered); segSource.Add(pos); }

            byte[] bytes = Encode(block, format);
            double jitter = plan.JitterSigmaMs > 0 ? Math.Abs(rng.NextGaussian()) * plan.JitterSigmaMs / 1000.0 : 0;
            arrivalS = Math.Max(lastArrival, end / (double)sampleRate + plan.LatencyMs / 1000.0 + jitter);
            lastArrival = arrivalS;

            int before = frames.Count;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            pushStart = Stopwatch.GetTimestamp();
            var samples = Aurora.Audio.AudioService.ConvertToMono(bytes, bytes.Length, wave);
            pipeline.PushSamples(samples, ReplayResult.T0 + TimeSpan.FromSeconds(arrivalS));
            long pushTicks = Stopwatch.GetTimestamp() - pushStart;
            allocated += GC.GetAllocatedBytesForCurrentThread() - allocBefore;

            if (frames.Count - before == 1) perHop.Add(pushTicks * 1e6 / Stopwatch.Frequency);
            delivered += n;
            packets++;
            pos = end;
        }
        sw.Stop();

        return new ReplayResult
        {
            ScenarioId = id, PlanName = plan.Name, SampleRate = sampleRate,
            SourceSeconds = mono.Length / (double)sampleRate,
            Frames = frames, PacketCount = (int)packets, WallSeconds = sw.Elapsed.TotalSeconds,
            AllocatedBytes = allocated, PerHopMicros = perHop,
        };
    }

    public static ReplayResult Run(Scenario s, PacketPlan plan, CaptureFormat? format = null) =>
        Run(s.Id, s.Samples, s.SampleRate, plan, format);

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
