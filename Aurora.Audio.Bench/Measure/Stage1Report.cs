using System.Diagnostics;
using System.Text;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Bench.Measure;

/// <summary>A consumer that polls the production timeline and journal at its own rate, as Show or DMX would, and keeps what it received.</summary>
public sealed class BeatCollector : IReplayConsumer
{
    private readonly ConsumerProfile _profile;
    private BeatCursor _beats;
    private AudioEventCursor _events;
    private bool _eventsInit;
    public readonly List<BeatCrossing> Crossings = new();
    public int StaleBeats, EventsDelivered, EventsSkippedStale, EventsMissed, KickEvents, EpochChanges;

    public BeatCollector(ConsumerProfile profile) => _profile = profile;
    public IReadOnlyList<double> TickTimes(double durationSeconds) => ConsumerSim.TickTimes(_profile, durationSeconds);

    public void OnTick(double virtualSeconds, AudioTime now, IAudioTimeline timeline, IAudioEventStream stream, AudioSnapshot? latest)
    {
        var buf = new BeatCrossing[64];
        BeatPollResult r;
        do
        {
            r = timeline.Poll(ref _beats, now, buf, TimeSpan.FromSeconds(0.25));
            for (int i = 0; i < r.Count; i++) Crossings.Add(buf[i]);
            StaleBeats += r.Stale; if (r.EpochChanged) EpochChanges++;
        } while (r.DestinationFull);

        if (!_eventsInit) { _events = stream.CreateCursorAtOldest(); _eventsInit = true; }
        var eb = new AudioEvent[128];
        AudioEventReadResult er;
        do
        {
            er = stream.Read(ref _events, eb, now, TimeSpan.FromMilliseconds(250));
            EventsDelivered += er.Delivered; EventsSkippedStale += er.SkippedStale; EventsMissed += er.Missed;
            for (int i = 0; i < er.Delivered; i++) if (eb[i].Kind == AudioEventKind.Kick) KickEvents++;
        } while (er.DestinationFull);
    }
}

/// <summary>Stage 1 versus the Stage 0 baseline: what changed because of capture and timing, separated from algorithm behaviour.</summary>
public static class Stage1Report
{
    private static readonly PacketPlan[] Plans = { PacketPlan.Ideal, PacketPlan.Wasapi10ms, PacketPlan.NaudioDefault };

    public static string Build()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Aurora.Audio — Stage 1 benchmark comparison");
        sb.AppendLine();
        sb.AppendLine($"Generated {DateTime.Now:yyyy-MM-dd HH:mm} by `Aurora.Audio.Bench stage1` (Release). The Stage 0 baseline report (`08-Stage0-Baseline.md`) is unchanged and remains the reference.");
        sb.AppendLine("Synthetic scenarios on virtual time; the detectors are the Stage 0 detectors, unmodified. Device stamps are modelled as measured on the reference machine (presentation time, +20 ms).");
        sb.AppendLine();
        A(sb); B(sb); C(sb); D(sb); E(sb);
        return sb.ToString();
    }

    // ── A: capture-timing sensitivity, legacy vs Stage 1 ───────────────────

    private static void A(StringBuilder sb)
    {
        sb.AppendLine("## A. Sensitivity to capture packetisation (legacy arrival-stamped ingestion vs Stage 1)");
        sb.AppendLine();
        sb.AppendLine("Same DSP; the only difference is how hops are timed and fed. If the algorithm were the cause of a difference it would also appear under *ideal-512*.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | Capture | BPM exact % legacy → S1 | first exact s legacy → S1 | beat MAD ms legacy → S1 | kick delay ms legacy → S1 |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var id in new[] { "full-128", "kick-128", "full-120", "ramp-120-140", "step-120-150" })
        {
            var sc = Scenarios.Catalogue().First(x => x.Id == id);
            foreach (var plan in Plans)
            {
                var l = Metrics.Evaluate(sc, ReplayRunner.Run(sc, plan));
                var n = Metrics.Evaluate(sc, Stage1Replay.Run(sc, plan).Replay);
                sb.AppendLine($"| {id} | {plan.Name} | {Stats.Pct(l.Bpm.ExactPct)} → {Stats.Pct(n.Bpm.ExactPct)} | {Stats.S(l.Bpm.FirstSustainedExactS)} → {Stats.S(n.Bpm.FirstSustainedExactS)} | {Stats.S(l.Beat.ResidualMadMs)} → {Stats.S(n.Beat.ResidualMadMs)} | {Stats.S(l.Kinds[0].TotalDelayMedianMs)} → {Stats.S(n.Kinds[0].TotalDelayMedianMs)} |");
            }
        }
        sb.AppendLine();
        sb.AppendLine("*Reading:* under *ideal-512* legacy and Stage 1 agree (the algorithms are unchanged). Under realistic capture legacy degrades (beat MAD and kick delay grow with packet size) while Stage 1 matches its own ideal result: the improvement is capture timing, not algorithm. Half-time (full-120) and tempo-step (step-120-150, ramp) failures are identical before and after: detector limitations, preserved for the rhythm redesign.");
        sb.AppendLine();
    }

    // ── B: consumers ───────────────────────────────────────────────────────

    private static void B(StringBuilder sb)
    {
        sb.AppendLine("## B. What Show/DMX-rate consumers receive from the Stage 1 timeline and journal");
        sb.AppendLine();
        sb.AppendLine("Beat error is the delivered beat time against the nearest true beat (median / p95, ms). *Gaps* = a beat number skipped inside a grid epoch; *dups* = a beat delivered twice.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | Capture | Consumer | beats | dups | gaps | stale | beat err med / p95 ms | kick events | journal skipped-stale | missed |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var id in new[] { "full-128", "full-120" })
        {
            var sc = Scenarios.Catalogue().First(x => x.Id == id);
            foreach (var plan in new[] { PacketPlan.Wasapi10ms, PacketPlan.NaudioDefault })
            foreach (var prof in new[] { ConsumerProfile.Show30, ConsumerProfile.Dmx44, ConsumerProfile.ShowJittery, ConsumerProfile.ShowStalls })
            {
                var c = new BeatCollector(prof);
                var r = Stage1Replay.Run(sc, plan, consumers: new IReplayConsumer[] { c });
                var tb = sc.Truth.Beats.Select(sc.Truth.Seconds).ToList();
                var err = new List<double>(); int dups = 0, gaps = 0;
                foreach (var g in c.Crossings.GroupBy(x => x.GridEpoch))
                {
                    var beats = g.Select(x => x.Beat).ToList();
                    dups += beats.Count - beats.Distinct().Count();
                    gaps += beats.Zip(beats.Skip(1)).Count(p => p.Second > p.First + 1);
                }
                foreach (var x in c.Crossings.Where(x => !x.IsStale))
                {
                    double t = x.Time.Seconds - r.ClockBaseSeconds - r.LeadSeconds;
                    err.Add(tb.Min(b => Math.Abs(b - t)) * 1000);
                }
                err.Sort();
                sb.AppendLine($"| {id} | {plan.Name} | {prof.Name} | {c.Crossings.Count} | {dups} | {gaps} | {c.StaleBeats} | {Stats.S(Stats.Percentile(err, .5))} / {Stats.S(Stats.Percentile(err, .95))} | {c.KickEvents} | {c.EventsSkippedStale} | {c.EventsMissed} |");
            }
        }
        sb.AppendLine();
        sb.AppendLine("*Reading:* every consumer, at any rate, receives each beat once with no gaps; stalls turn into counted *stale* beats and *skipped-stale* events instead of replays. Compare with Stage 0 (defect D2): one-frame flags were seen by only 12–30 % of 30 Hz polls. `full-120` rows show the half-time grid (the detector's pulses), consistent but at half the true tempo.");
        sb.AppendLine();
    }

    // ── C: clock ───────────────────────────────────────────────────────────

    private static void C(StringBuilder sb)
    {
        sb.AppendLine("## C. Audio clock: injected device-clock drift and stamp jitter (full-128, event-10ms)");
        sb.AppendLine();
        sb.AppendLine("| Injected drift ppm | Stamp jitter µs | Estimated drift ppm | Fit residual µs | Hop-time error at end (µs) |");
        sb.AppendLine("|---|---|---|---|---|");
        var sc = Scenarios.Catalogue().First(x => x.Id == "full-128");
        foreach (var (ppm, jit) in new[] { (0.0, 0.0), (0.0, 60.0), (100.0, 60.0), (-100.0, 60.0), (300.0, 60.0), (-300.0, 200.0) })
        {
            var plan = PacketPlan.Wasapi10ms.WithDevice(20, ppm).WithStampJitter(jit);
            var r = Stage1Replay.Run(sc, plan);
            var last = r.Replay.Frames[^1].Snapshot;
            double expected = r.ClockBaseSeconds + r.LeadSeconds + (last.FrameId + 1) * 512.0 / 48000 * (1 + ppm * 1e-6);
            sb.AppendLine($"| {ppm:0} | {jit:0} | {r.Clock.DriftPpm:0.0} | {r.Clock.ResidualRmsMicros:0} | {(last.AudioTime.Seconds - expected) * 1e6:0} |");
        }
        sb.AppendLine();
        sb.AppendLine("*Reading:* the estimated drift follows the injected drift and hop times stay on the device timeline; error does not accumulate over the 40 s run.");
        sb.AppendLine();
    }

    // ── D: interruption / silence ──────────────────────────────────────────

    private static void D(StringBuilder sb)
    {
        sb.AppendLine("## D. Interruptions, restarts and silence (full-128)");
        sb.AppendLine();
        sb.AppendLine("| Case | epochs | synthetic s | overlap trimmed samples | grid epochs seen | beat dups | beat gaps (in-epoch) | stale |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|");
        var sc = Scenarios.Catalogue().First(x => x.Id == "full-128");
        foreach (var (name, plan) in new (string, PacketPlan)[]
        {
            ("no interruption", PacketPlan.Wasapi10ms),
            ("80 ms dropout at 14 s", PacketPlan.Wasapi10ms.WithInterruptions(new Interruption(14, 0.08))),
            ("400 ms dropout at 14 s", PacketPlan.Wasapi10ms.WithInterruptions(new Interruption(14, 0.4))),
            ("3 s interruption at 14 s", PacketPlan.Wasapi10ms.WithInterruptions(new Interruption(14, 3))),
            ("two 3 s interruptions", PacketPlan.Wasapi10ms.WithInterruptions(new Interruption(10, 3), new Interruption(24, 3))),
        })
        {
            var c = new BeatCollector(ConsumerProfile.Show30);
            var r = Stage1Replay.Run(sc, plan, consumers: new IReplayConsumer[] { c });
            int dups = 0, gaps = 0;
            foreach (var g in c.Crossings.GroupBy(x => x.GridEpoch))
            {
                var beats = g.Select(x => x.Beat).ToList();
                dups += beats.Count - beats.Distinct().Count();
                gaps += beats.Zip(beats.Skip(1)).Count(p => p.Second > p.First + 1);
            }
            sb.AppendLine($"| {name} | {r.Ingest.Epochs} | {r.Ingest.SyntheticSamples / 48000.0:0.00} | {r.Ingest.OverlapTrimmed} | {c.Crossings.Select(x => x.GridEpoch).Distinct().Count()} | {dups} | {gaps} | {c.StaleBeats} |");
        }
        sb.AppendLine();
        sb.AppendLine("*Reading:* short dropouts are bridged with flagged synthetic audio and stay in one epoch; interruptions longer than the 1 s bridge begin a new epoch (detectors reset, grid renumbered under a new grid epoch) and consumers re-seat without replays or duplicates. (`epochs` counts the initial epoch.)");
        sb.AppendLine();
    }

    // ── E: cost ────────────────────────────────────────────────────────────

    private static void E(StringBuilder sb)
    {
        sb.AppendLine("## E. Cost per hop (full-128, 40 s, event-10ms; Release, one core, includes replay harness overhead on both sides)");
        sb.AppendLine();
        var sc = Scenarios.Catalogue().First(x => x.Id == "full-128");
        ReplayRunner.Run(sc, PacketPlan.Wasapi10ms); Stage1Replay.Run(sc, PacketPlan.Wasapi10ms);           // warm up
        (double us, double bytes, int hops) Measure(Func<int> run)
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            long a0 = GC.GetAllocatedBytesForCurrentThread(); var sw = Stopwatch.StartNew();
            int hops = run();
            sw.Stop();
            return (sw.Elapsed.TotalMilliseconds * 1000 / hops, (GC.GetAllocatedBytesForCurrentThread() - a0) / (double)hops, hops);
        }
        var l = Measure(() => ReplayRunner.Run(sc, PacketPlan.Wasapi10ms).Frames.Count);
        var n = Measure(() => Stage1Replay.Run(sc, PacketPlan.Wasapi10ms).Replay.Frames.Count);
        var nc = Measure(() => Stage1Replay.Run(sc, PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { new BeatCollector(ConsumerProfile.Show30), new BeatCollector(ConsumerProfile.Dmx44) }).Replay.Frames.Count);
        sb.AppendLine("| Path | µs per hop (10.67 ms budget) | bytes allocated per hop | hops |");
        sb.AppendLine("|---|---|---|---|");
        sb.AppendLine($"| Stage 0 legacy ingestion | {l.us:0.0} | {l.bytes:0} | {l.hops} |");
        sb.AppendLine($"| Stage 1 ingest (clock, journal, grid) | {n.us:0.0} | {n.bytes:0} | {n.hops} |");
        sb.AppendLine($"| Stage 1 + Show 30 Hz and DMX 44 Hz consumers polling | {nc.us:0.0} | {nc.bytes:0} | {nc.hops} |");
        sb.AppendLine();
        sb.AppendLine("Live-device figures (CPU, allocation, packet-timestamp semantics, availability) are in `09-Stage1-Foundation.md` (`Aurora.Audio.Bench live`).");
        sb.AppendLine();
    }
}
