using System.Text;
using Aurora.Audio.Bench.Experimental;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;
using static Aurora.Audio.Bench.Measure.Stats;

namespace Aurora.Audio.Bench.Measure;

/// <summary>Runs the baseline suite against the production pipeline and renders it as Markdown.</summary>
public static class BenchReport
{
    public static string Table(string[] headers, IEnumerable<string[]> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| " + string.Join(" | ", headers) + " |");
        sb.AppendLine("|" + string.Join("|", headers.Select(_ => "---")) + "|");
        foreach (var r in rows) sb.AppendLine("| " + string.Join(" | ", r) + " |");
        return sb.ToString();
    }

    private static string P(double v) => double.IsNaN(v) ? "–" : (v * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";

    public static string Generate(IReadOnlyList<Scenario> scenarios, bool quick = false)
    {
        var sb = new StringBuilder();
        var ideal = new List<(Scenario S, ReplayResult R, ScenarioMetrics M)>();
        foreach (var s in scenarios)
        {
            var r = ReplayRunner.Run(s, PacketPlan.Ideal);
            ideal.Add((s, r, Metrics.Evaluate(s, r)));
        }

        // ── scenarios
        sb.AppendLine("### Scenario catalogue\n");
        sb.AppendLine(Table(new[] { "Scenario", "Category", "Length (s)", "Kick", "Snare", "Hat", "Ref. beats", "Description" },
            ideal.Select(x => new[] { x.S.Id, x.S.Category, S(x.S.Seconds),
                x.S.Truth.Events.Count(e => e.Kind == DrumKind.Kick && e.Gain >= .15f).ToString(),
                x.S.Truth.Events.Count(e => e.Kind == DrumKind.Snare && e.Gain >= .15f).ToString(),
                x.S.Truth.Events.Count(e => e.Kind == DrumKind.Hat && e.Gain >= .15f).ToString(),
                x.S.Truth.Beats.Count.ToString(), x.S.Description })));

        // ── percussion
        sb.AppendLine("### Percussion detection (ideal capture: one hop per callback, arrival at hop end)\n");
        sb.AppendLine($"Match window: detection reported from {Metrics.Config.PreS * 1000:0} ms before to {Metrics.Config.PostS * 1000:0} ms after the true onset. " +
                      "Delay = detection time − true onset time.\n");
        sb.AppendLine(Table(new[] { "Scenario", "Kick P/R (TP/FP/FN)", "Snare P/R (TP/FP/FN)", "Hat P/R (TP/FP/FN)", "Kick delay med/p95 ms", "Transient P/R", "IsHit duty" },
            ideal.Where(x => !x.S.Truth.NoRhythm).Select(x =>
            {
                string K(KindScore k) => k.Truth == 0 && k.Detected == 0 ? "–" : $"{P(k.Precision)}/{P(k.Recall)} ({k.TruePositives}/{k.FalsePositives}/{k.FalseNegatives})";
                double duty = x.R.Frames.Count == 0 ? double.NaN : x.R.Frames.Count(f => f.Snapshot.Energy.Transient.IsHit) / (double)x.R.Frames.Count;
                return new[] { x.S.Id, K(x.M.Kinds[0]), K(x.M.Kinds[1]), K(x.M.Kinds[2]),
                    $"{S(x.M.Kinds[0].TotalDelayMedianMs)} / {S(x.M.Kinds[0].TotalDelayP95Ms)}", K(x.M.TransientVsAnyDrum), P(duty) };
            })));

        // ── bpm
        sb.AppendLine("### Tempo (published `Rhythm.Bpm`), ideal capture\n");
        sb.AppendLine($"Exact = within ±{Metrics.Config.BpmTolerance * 100:0}% of the reference tempo; Half/Double = within ±{Metrics.Config.BpmTolerance * 100:0}% of ×0.5 / ×2. " +
                      $"Shares are over frames after {Metrics.Config.WarmupS:0} s. \"First exact\" = start of the first run of ≥{Metrics.Config.SustainS:0} s of Exact; " +
                      "\"First Locked\" = first frame with `Tempo == Locked`.\n");
        sb.AppendLine(Table(new[] { "Scenario", "First exact (s)", "First Locked (s)", "Exact", "Half", "Double", "Other", "Inactive", "Locked-but-wrong", "Median |err|" },
            ideal.Where(x => !x.S.Truth.NoRhythm).Select(x => new[] { x.S.Id, S(x.M.Bpm.FirstSustainedExactS), S(x.M.Bpm.FirstTempoLockedS),
                P(x.M.Bpm.ExactPct), P(x.M.Bpm.HalfPct), P(x.M.Bpm.DoublePct), P(x.M.Bpm.OtherPct), P(x.M.Bpm.InactivePct), P(x.M.Bpm.LockedWrongPct), S(x.M.Bpm.MedianAbsErrorPct) + "%" })));

        sb.AppendLine("### Tempo changes: time to re-acquire the new tempo\n");
        sb.AppendLine(Table(new[] { "Scenario", "Change at (s)", "Re-acquired after (s)" },
            ideal.SelectMany(x => x.M.Bpm.Reacquisition.Select(re => new[] { x.S.Id, S(re.AtS), re.ReacquireS is { } v ? S(v) : "**never (within scenario)**" }))));

        // ── beat grid
        sb.AppendLine("### Beat timing (published `Beat.IsBeat`), measured from the first `Tempo == Locked`\n");
        sb.AppendLine("Error = detection time − nearest reference beat. *Bias* is the median error (algorithm + hop delay, or a phase offset); *residual* is the scatter about it. " +
                      "*Bias/period* near 0.5 would mean locked on the off-beat. *Aligned* = share of beats within ±⅛ beat of the bias. *Drift* = trend of the error.\n");
        sb.AppendLine(Table(new[] { "Scenario", "Beats", "Recall", "Bias ms", "Bias/period", "Residual MAD ms", "Residual p95 ms", "Aligned", "Drift ms/min", "Note" },
            ideal.Where(x => x.M.Beat.Evaluated || (!x.S.Truth.NoRhythm)).Select(x => new[] { x.S.Id, x.M.Beat.Detections.ToString(), S(x.M.Beat.RecallPct) + (x.M.Beat.Evaluated ? "%" : ""),
                S(x.M.Beat.BiasMs), S(x.M.Beat.BiasPeriodFraction, "0.00"), S(x.M.Beat.ResidualMadMs), S(x.M.Beat.ResidualP95Ms), S(x.M.Beat.AlignedPct) + (x.M.Beat.Evaluated ? "%" : ""), S(x.M.Beat.DriftMsPerMin), x.M.Beat.Note })));

        sb.AppendLine("### Published BPM versus the beat grid actually emitted\n");
        sb.AppendLine("*Mismatch* = share of emitted beats (with Reliability ≥ Approximate) whose implied tempo (median of the last 3 beat intervals) differs from the published BPM by more than 4%. " +
                      "*Phase wraps without a beat* = phase decreases while Reliability ≥ Approximate that Audio did not flag as `IsBeat` — each is a phantom beat for a consumer that detects beats from phase, as Show's `MusicalClock` does.\n");
        sb.AppendLine(Table(new[] { "Scenario", "Beats emitted", "Mismatch", "Phase wraps without beat" },
            ideal.Where(x => !x.S.Truth.NoRhythm).Select(x => new[] { x.S.Id, x.M.Bpm.Beats.ToString(), P(x.M.Bpm.ImpliedVsPublishedMismatchPct), x.M.Bpm.PhaseWrapsWithoutBeat.ToString() })));

        // ── breakdown / quiet
        sb.AppendLine("### Breakdowns\n");
        sb.AppendLine(Table(new[] { "Scenario", "Beats flagged inside the break", "Reliability None inside", "Reliability ≥ Approximate inside", "First beat after return: error vs. pre-break bias (ms)", "Beats until realigned", "Reliability ≥ Approximate again after (s)" },
            ideal.Where(x => x.M.Breakdown != null).Select(x => new[] { x.S.Id, x.M.Breakdown!.BeatsInsideBreak.ToString(), P(x.M.Breakdown.ReliabilityNonePct), P(x.M.Breakdown.ReliabilityApproxOrBetterPct),
                S(x.M.Breakdown.ReturnFirstBeatErrorMs), S(x.M.Breakdown.ReturnRealignedAfterBeats, "0"), S(x.M.Breakdown.ReliabilityRestoredAfterS) })));

        sb.AppendLine("### Silence, noise and non-rhythmic input (false positives)\n");
        sb.AppendLine(Table(new[] { "Scenario", "Beats", "Kicks", "Snares", "Hats", "Impacts", "IsHit duty", "Reliability ≥ Approx", "BPM reported active", "First `IsSilent` (s)" },
            ideal.Where(x => x.M.Quiet != null).Select(x => { var q = x.M.Quiet!; return new[] { x.S.Id, q.Beats.ToString(), q.Kicks.ToString(), q.Snares.ToString(), q.Hats.ToString(), q.Impacts.ToString(),
                S(q.TransientDutyPct) + "%", S(q.ReliabilityApproxOrBetterPct) + "%", S(q.BpmActivePct) + "%", S(q.FirstSilentS) }; })));

        // ── performance
        sb.AppendLine("### Throughput, per-hop cost and allocation (ideal capture; this machine)\n");
        sb.AppendLine(Table(new[] { "Scenario", "Audio s", "Frames", "Real-time factor", "CPU, one core", "Hop p50 µs", "Hop p99 µs", "Hop max µs", "Allocated per audio s" },
            ideal.Select(x => new[] { x.S.Id, S(x.S.Seconds), x.M.Perf.Frames.ToString(), S(x.M.Perf.RealtimeFactor, "0") + "×", S(x.M.Perf.CpuPctOneCore, "0.00") + "%",
                S(x.M.Perf.HopP50Us, "0"), S(x.M.Perf.HopP99Us, "0"), S(x.M.Perf.HopMaxUs, "0"), $"{x.M.Perf.AllocBytesPerAudioSecond / 1024:0} KiB" })));

        if (quick) return sb.ToString();

        // ── production capture pattern versus ideal
        sb.AppendLine("### Tempo and beat accuracy under the capture pattern production actually has\n");
        sb.AppendLine("The same scenarios replayed through the same pipeline with (a) ideal one-hop callbacks, (b) 10 ms event-driven callbacks, and (c) the callback pattern measured for `WasapiLoopbackCapture()` on this machine (about 60 ms, 2880 frames, σ 3 ms jitter). " +
                      "Only the packetisation and arrival times differ.\n");
        var plansRows = new List<string[]>();
        foreach (var x in ideal.Where(x => !x.S.Truth.NoRhythm && x.S.Category is "steady" or "density"))
        {
            var cells = new List<string> { x.S.Id };
            foreach (var plan in new[] { PacketPlan.Ideal, PacketPlan.Wasapi10ms, PacketPlan.NaudioDefault })
            {
                var m = plan == PacketPlan.Ideal ? x.M : Metrics.Evaluate(x.S, ReplayRunner.Run(x.S, plan));
                cells.Add($"{P(m.Bpm.ExactPct)} / {S(m.Bpm.FirstSustainedExactS)} s / {(m.Beat.Evaluated ? S(m.Beat.ResidualMadMs) + " ms" : "–")}");
            }
            plansRows.Add(cells.ToArray());
        }
        sb.AppendLine(Table(new[] { "Scenario", "Ideal: exact / first exact / beat MAD", "Event 10 ms: same", "NAudio default 60 ms: same" }, plansRows));

        // ── capture plans: timing decomposition
        sb.AppendLine("### Timing decomposition across capture patterns\n");
        sb.AppendLine("*Total* = reported time − true onset. *Algorithm* = (time the hop's last sample existed) − true onset: hop quantisation and detector delay. " +
                      "*Timestamp offset* = reported time − hop end: how late the callback that carried the hop arrived (batching + jitter). Total ≈ Algorithm + Timestamp offset.\n");
        var timingRows = new List<string[]>();
        foreach (var id in new[] { "kick-128", "full-128" })
        {
            var sc = scenarios.FirstOrDefault(x => x.Id == id) ?? Scenarios.Catalogue().First(x => x.Id == id);
            foreach (var plan in new[] { PacketPlan.Ideal, PacketPlan.Wasapi10ms, PacketPlan.Jittery, PacketPlan.NaudioDefault, PacketPlan.Polled100ms })
            {
                var r = ReplayRunner.Run(sc, plan);
                var m = Metrics.Evaluate(sc, r);
                var k = m.Kinds[0];
                timingRows.Add(new[] { id, plan.Name, P(k.Recall), $"{S(k.TotalDelayMedianMs)} / {S(k.TotalDelayP95Ms)}", S(k.AlgorithmDelayMedianMs), S(k.TimestampOffsetMedianMs),
                    S(m.Beat.BiasMs), S(m.Beat.ResidualMadMs), S(m.Beat.ResidualP95Ms), S(m.Bpm.FirstSustainedExactS), P(m.Bpm.ExactPct) });
            }
        }
        sb.AppendLine(Table(new[] { "Scenario", "Capture pattern", "Kick recall", "Kick total delay med/p95 ms", "Algorithm ms", "Timestamp offset ms", "Beat bias ms", "Beat residual MAD ms", "Beat residual p95 ms", "First exact (s)", "Exact" }, timingRows));

        var batch = ReplayRunner.Run(scenarios.First(x => x.Id == "full-128"), PacketPlan.NaudioDefault);
        int sameStamp = 0;
        for (int i = 1; i < batch.Frames.Count; i++) if (batch.Frames[i].Snapshot.CapturedAt == batch.Frames[i - 1].Snapshot.CapturedAt) sameStamp++;
        sb.AppendLine($"Timestamp quantisation under the measured NAudio-default pattern (60 ms callbacks) (full-128): {sameStamp} of {batch.Frames.Count - 1} consecutive hop pairs ({P(sameStamp / (double)(batch.Frames.Count - 1))}) share an identical `CapturedAt`; for those hops the `delta` given to the pipeline is 0.\n");

        // ── consumers
        sb.AppendLine("### What simulated consumers observe of one-frame flags\n");
        sb.AppendLine("*Seen* = share of the flagged snapshots the consumer ever read (a consumer reads the latest snapshot at each of its ticks). " +
                      "*Count Δ* = beats recovered by differencing `BeatCount` between ticks (the lossless alternative). *Phase wraps* = phase decreases seen ÷ beats produced (Show's `MusicalClock` approach).\n");
        var consumerRows = new List<string[]>();
        var consumerScenario = scenarios.First(x => x.Id == "full-128");
        foreach (var plan in new[] { PacketPlan.Ideal, PacketPlan.Wasapi10ms, PacketPlan.NaudioDefault })
        {
            var run = ReplayRunner.Run(consumerScenario, plan);
            foreach (var prof in new[] { ConsumerProfile.Show30, ConsumerProfile.Dmx44, ConsumerProfile.ShowJittery, ConsumerProfile.ShowStalls })
            {
                var c = ConsumerSim.Observe(prof, run);
                string F(string n) { var f = c.Flags.First(x => x.Flag == n); return f.Produced == 0 ? "–" : $"{P(f.SeenPct)} of {f.Produced}"; }
                consumerRows.Add(new[] { plan.Name, prof.Name, F("Beat.IsBeat"), F("Percussion.IsKick"), F("Transient.IsHit"), F("Beat.IsBarBoundary"), P(c.BeatCountDeltaSeenPct), P(c.PhaseWrapSeenPct), S(c.MedianObservationDelayMs), S(c.MaxSnapshotAgeMs) });
            }
        }
        sb.AppendLine(Table(new[] { "Capture pattern", "Consumer", "IsBeat seen", "IsKick seen", "IsHit seen", "IsBarBoundary seen", "Count Δ", "Phase wraps", "Observation delay med ms", "Max age ms" }, consumerRows));

        // ── interruption
        sb.AppendLine("### Capture interruption (stale snapshot)\n");
        var gapRun = ReplayRunner.Run(consumerScenario, PacketPlan.Ideal.WithInterruptions(new Interruption(20, 4)));
        var before = gapRun.Frames.Last(f => f.ArrivalSeconds < 20);
        var after = gapRun.Frames.First(f => f.ArrivalSeconds >= 24);
        int during = gapRun.Frames.Count(f => f.ArrivalSeconds >= 20.05 && f.ArrivalSeconds < 24);
        var preGap = gapRun.Frames.Where(f => f.ArrivalSeconds >= 10 && f.ArrivalSeconds < 20).ToList();
        double silentShare = preGap.Count(f => f.Snapshot.Quiet.IsSilent) / (double)preGap.Count;
        sb.AppendLine($"Full-128 with the device delivering nothing for 4 s at t = 20 s. Snapshots published during the gap: **{during}**. " +
                      $"The last snapshot before it (t = {before.ArrivalSeconds:0.00} s) reports `Quiet.IsSilent = {before.Snapshot.Quiet.IsSilent}` (note: `IsSilent` is a per-frame threshold with no hysteresis, and these drum-only fixtures contain true silence between hits, so {P(silentShare)} of the groove's own frames in the 10 s before the gap are flagged silent; read Tempo/Reliability/BPM instead), `Reliability = {before.Snapshot.Rhythm.Reliability}`, `Tempo = {before.Snapshot.Rhythm.Tempo}`, BPM {before.Snapshot.Rhythm.Bpm.Bpm:0.0}; " +
                      $"a consumer reading `Latest` at t = 23.9 s sees exactly that snapshot, 4 s old, with no indication of staleness (there is no age or availability field; `CapturedAt` is the only clue and Show does not check it). " +
                      $"First snapshot after the gap: t = {after.ArrivalSeconds:0.00} s, `Beat.Phase` = {after.Snapshot.Rhythm.Beat.Phase:0.00}, `BeatCount` {before.Snapshot.Rhythm.Beat.BeatCount} → {after.Snapshot.Rhythm.Beat.BeatCount}, `Tempo` = {after.Snapshot.Rhythm.Tempo}.\n");

        // ── FFT
        var fft = FftProbe.Measure(48000);
        sb.AppendLine("### Spectral resolution (production `EnergyAnalyser` at 48 kHz)\n");
        sb.AppendLine(Table(new[] { "Measurement", "Production (512-sample hop, zero-padded to 2048)", "Reference (true 2048-sample Hann)" },
            new[]
            {
                new[] { "Bin spacing (Hz)", S(fft.ProductionBinHz, "0.0"), S(fft.ProductionBinHz, "0.0") },
                new[] { "−3 dB width of a 500 Hz sine (Hz)", S(fft.ProductionPeakWidthHz, "0"), S(fft.ReferencePeakWidthHz, "0") },
                new[] { "Separate spectral peaks seen for 100 Hz + 160 Hz tones (should be 2)", fft.ProductionPeaksFor100And160Hz.ToString(), fft.ReferencePeaksFor100And160Hz.ToString() },
            }));
        sb.AppendLine($"Named-band attribution: a 40 Hz tone gives SubBass {fft.Production40HzSubBass:0.000} / Bass {fft.Production40HzBass:0.000}; an 80 Hz tone gives SubBass {fft.Production80HzSubBass:0.000} / Bass {fft.Production80HzBass:0.000} (SubBass is 20-60 Hz, Bass 60-250 Hz). " +
                      $"A 1 kHz sine of amplitude 0.8 (RMS {fft.Production1kHzOverallRms:0.00}) reads Mid = {fft.Production1kHzMid:0.000}; the code comment says a full-scale sine reads about 1.0.\n");

        // ── contracts
        sb.Append(ContractSection(scenarios));
        return sb.ToString();
    }

    public static string ContractSection(IReadOnlyList<Scenario> scenarios)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Experimental contract models (isolated; not production)\n");
        sb.AppendLine("**Sequenced event journal** — every perishable event the scenario `full-128` produces (+ a retained state change every 7 s), read by independent cursors; `maxAge` 250 ms; ring capacity 1024 unless noted.\n");
        var truth = (scenarios.FirstOrDefault(x => x.Id == "full-128") ?? Scenarios.FourOnFloor(128, true)).Truth;
        var events = ContractSim.EventsFrom(truth);
        double dur = truth.Seconds(truth.TotalSamples);
        var rows = new List<string[]>();
        foreach (var (prof, cap) in new[] { (ConsumerProfile.Show30, 1024), (ConsumerProfile.Dmx44, 1024), (ConsumerProfile.ShowJittery, 1024), (ConsumerProfile.ShowStalls, 1024),
                                            (new ConsumerProfile("Show 30 Hz, one 8 s stall", 30, 0, 0, 20, 8), 1024), (new ConsumerProfile("Show 30 Hz, one 8 s stall, ring of 16", 30, 0, 0, 20, 8), 16) })
        {
            var r = ContractSim.RunJournal(prof, events, dur, cap);
            rows.Add(new[] { prof.Name, r.Produced.ToString(), r.Delivered.ToString(), r.SkippedStale.ToString(), r.Missed.ToString(), $"{r.RetainedDelivered}/{r.RetainedProduced}", r.Duplicates.ToString(), r.InOrder ? "yes" : "NO", r.InvariantHolds ? "holds" : "VIOLATED" });
        }
        sb.AppendLine(Table(new[] { "Consumer", "Produced", "Delivered", "Skipped (stale)", "Missed (overrun)", "Retained delivered", "Duplicates", "In order", "delivered+skipped+missed(+unread)=produced" }, rows));

        sb.AppendLine("**Beat crossings under grid revision** — a 128 BPM truth, a tracker model that revises its grid every 1.5–3 s (phase noise σ 15 ms, 5% outliers of ±80 ms), 120 s, consumer polling at 30 Hz with 2 ms jitter. " +
                      "*Time window* reports beats whose time lies in (previous poll, now] on the current grid. *Beat-number cursor* reports each beat number above the last one shown, with its lateness.\n");
        var g = new List<string[]>();
        var cons = new ConsumerProfile("Show 30 Hz", 30, 2);
        foreach (var (style, label, sigma, every) in new[]
        {
            (ContractSim.RevisionStyle.PhaseCorrections, "PhaseCorrections", 0.015, (1.5, 3.0)),
            (ContractSim.RevisionStyle.PhaseAndTempo, "PhaseAndTempo", 0.015, (1.5, 3.0)),
            (ContractSim.RevisionStyle.WithDiscontinuity, "WithDiscontinuity", 0.015, (1.5, 3.0)),
            (ContractSim.RevisionStyle.PhaseCorrections, "PhaseCorrections, aggressive (sigma 50 ms, every 0.4-0.8 s)", 0.050, (0.4, 0.8)),
        })
        {
            foreach (var (name, f) in new (string, Func<ICrossingStrategy>)[] { ("time window", () => new TimeWindowCrossings()), ("beat-number cursor", () => new BeatNumberCursorCrossings()) })
            {
                var r = ContractSim.RunGrid(style, f, name, cons, phaseSigmaS: sigma, revisionEvery: every);
                g.Add(new[] { label, name, r.TrueBeats.ToString(), r.Emitted.ToString(), r.Duplicates.ToString(), r.Skipped.ToString(), r.Stale.ToString(), S(r.EmissionLatencyMedianMs), S(r.EmissionLatencyP95Ms), r.Discontinuities.ToString() });
            }
        }
        sb.AppendLine(Table(new[] { "Revision style", "Strategy", "True beats", "Emitted", "Duplicates", "Skipped", "Flagged stale", "Latency med ms", "Latency p95 ms", "Discontinuities" }, g));

        sb.AppendLine("**Recovery after consumer stalls** — same grid model with a 400 ms stall every 5 s (and an 8 s stall):\n");
        var rr = new List<string[]>();
        foreach (var prof in new[] { ConsumerProfile.ShowStalls, new ConsumerProfile("Show 30 Hz, one 8 s stall", 30, 0, 0, 40, 8) })
            foreach (var (name, f) in new (string, Func<ICrossingStrategy>)[] { ("time window", () => new TimeWindowCrossings()), ("beat-number cursor", () => new BeatNumberCursorCrossings(0.25)) })
            {
                var r = ContractSim.RunGrid(ContractSim.RevisionStyle.PhaseCorrections, f, name, prof);
                rr.Add(new[] { prof.Name, name, r.Emitted.ToString(), r.Stale.ToString(), r.Duplicates.ToString(), r.Skipped.ToString(), S(r.EmissionLatencyP95Ms) });
            }
        sb.AppendLine(Table(new[] { "Consumer", "Strategy", "Beats acted on", "Beats flagged too old to act on", "Duplicates", "Skipped", "Latency p95 ms" }, rr));
        return sb.ToString();
    }
}
