using System.Text;
using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.RealMusic;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;
using Aurora.Audio.Bench.Wasapi;

namespace Aurora.Audio.Bench;

/// <summary>
/// Stage 0 measurement tool for Aurora.Audio. Commands:
/// <code>
///   bench [--quick] [--out file]    run the synthetic catalogue against the production pipeline, write a Markdown report
///   inspect &lt;scenario-id&gt;           one scenario in detail
///   contracts                       the experimental delivery-contract simulations
///   wasapi [--seconds n]            loopback capture feasibility probe on this machine
///   watch [seconds]                 interactive: log device-change notifications and capture errors
///   real [dir]                      benchmark locally supplied WAV files against annotations (RealMusic/README.md)
///   list                            scenario ids
/// </code>
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string cmd = args.Length > 0 ? args[0] : "help";
        string Opt(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : ""; }
        bool Flag(string name) => Array.IndexOf(args, name) >= 0;

        switch (cmd)
        {
            case "list":
                foreach (var s in Scenarios.Catalogue()) Console.WriteLine($"{s.Id,-22} {s.Description}");
                return 0;

            case "bench":
            {
                var scenarios = Flag("--quick") ? Scenarios.Quick() : Scenarios.Catalogue();
                string report = BenchReport.Generate(scenarios, Flag("--quick"));
                string outPath = Opt("--out");
                if (outPath.Length > 0) File.WriteAllText(outPath, report); else Console.WriteLine(report);
                return 0;
            }

            case "s1":
            {
                var sc = Scenarios.Catalogue().First(x => x.Id == (args.Length > 1 ? args[1] : "full-128"));
                foreach (var plan in new[] { PacketPlan.Ideal, PacketPlan.Wasapi10ms, PacketPlan.NaudioDefault })
                {
                    var legacy = Metrics.Evaluate(sc, ReplayRunner.Run(sc, plan));
                    var r = Stage1Replay.Run(sc, plan);
                    var m = Metrics.Evaluate(sc, r.Replay);
                    Console.WriteLine($"{plan.Name,-22} legacy: exact {Stats.Pct(legacy.Bpm.ExactPct)} firstExact {Stats.S(legacy.Bpm.FirstSustainedExactS)} beatMAD {Stats.S(legacy.Beat.ResidualMadMs)} kickDelay {Stats.S(legacy.Kinds[0].TotalDelayMedianMs)} | stage1: exact {Stats.Pct(m.Bpm.ExactPct)} firstExact {Stats.S(m.Bpm.FirstSustainedExactS)} beatMAD {Stats.S(m.Beat.ResidualMadMs)} kickDelay {Stats.S(m.Kinds[0].TotalDelayMedianMs)} drift {r.Clock.DriftPpm:0.0}ppm resid {r.Clock.ResidualRmsMicros:0}us lead {r.Ingest.StampLeadSeconds * 1000:0.0}ms");
                }
                return 0;
            }

            case "s1pulses":
            {
                var sc = Scenarios.Catalogue().First(x => x.Id == (args.Length > 1 ? args[1] : "full-120"));
                var rr = ReplayRunner.Run(sc, PacketPlan.Ideal);
                var ts = rr.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat).Select(f => f.ArrivalSeconds).ToList();
                Console.WriteLine($"{sc.Id}: truth beats={sc.Truth.Beats.Count} pulses={ts.Count}");
                Console.WriteLine("intervals: " + string.Join(' ', ts.Zip(ts.Skip(1), (a, b) => (b - a).ToString("0.00")).Skip(8).Take(40)));
                Console.WriteLine("fusedBpm@end: " + rr.Frames[^1].Snapshot.Rhythm.Bpm.Bpm.ToString("0.0") + " tempo=" + rr.Frames[^1].Snapshot.Rhythm.Tempo);
                return 0;
            }

            case "s1grid":
            {
                string gid = args.Length > 1 ? args[1] : "full-124";
                var sc = Scenarios.Catalogue().FirstOrDefault(x => x.Id == gid) ?? Scenarios.FourOnFloor(double.Parse(gid.Substring(5)), full: true, seconds: 40);
                var col = new GridProbe();
                var r1 = Stage1Replay.Run(sc, PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { col });
                double hop = 512.0 / 48000;
                var pu = r1.Replay.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat).Select(f => f.Snapshot.AudioTime.Seconds - 1.5 * hop).ToList();
                double t0 = pu.Count > 0 ? pu[0] : 0;
                Console.WriteLine($"{sc.Id}: pulses={pu.Count} crossings={col.Crossings.Count}");
                Console.WriteLine("pulse t: " + string.Join(' ', pu.Select(x => (x - t0).ToString("0.00"))));
                Console.WriteLine("pulse dt: " + string.Join(' ', pu.Zip(pu.Skip(1), (a, b) => (b - a).ToString("0.00"))));
                var gr = GridChecks.Verify(pu, col.Crossings);
                Console.WriteLine($"check: beats {gr.Beats} confirmed {gr.Confirmed} bridged {gr.Bridged} unexplained {gr.Unexplained} | pulses {gr.Pulses} answered {gr.PulsesAnswered} | gridEpochs {gr.GridEpochs}");
                foreach (var v in gr.Violations.Take(8)) Console.WriteLine("  violation: " + v);
                if (args.Length > 2) return 0;

                foreach (var c in col.Crossings)
                {
                    double nearest = pu.Count == 0 ? 9 : pu.Min(x => Math.Abs(x - c.Time.Seconds));
                    Console.WriteLine($"  beat {c.Beat,3} epoch {c.GridEpoch} t={c.Time.Seconds - t0,7:0.000} nearestPulse={nearest:0.000} extrap={c.IsExtrapolated} stale={c.IsStale}");
                }
                return 0;
            }

            case "s1compat":
            {
                foreach (var sc in Scenarios.Catalogue().Where(x => args.Length < 2 || x.Id == args[1]))
                {
                    var cr = CompatChecks.CompareIdeal(sc);
                    Console.WriteLine($"{sc.Id,-22} compared {cr.Compared,5} legacy {cr.LegacyFrames,5} stage1 {cr.Stage1Frames,5} bpmDiffs {cr.BpmDiffs} (max {cr.MaxBpmDiff:0.000}) otherMismatches {cr.DiscreteMismatches} extraNonSynthetic {cr.ExtraNonSynthetic} {string.Join("; ", cr.First.Take(2))}");
                }
                return 0;
            }

            case "stage1":
            {
                var rep = Stage1Report.Build();
                Console.WriteLine(rep);
                if (args.Length > 1) File.WriteAllText(args[1], rep);
                return 0;
            }
            case "burst":
                Console.WriteLine(BurstProbe.Run()); return 0;
            case "live":
                Console.WriteLine(args.Length > 1 && args[1] == "semantics" ? LiveValidation.StampSemantics() : args.Length > 1 && args[1] == "tail" ? LiveValidation.TailBehaviour() : args.Length > 1 && args[1] == "cycles" ? LiveValidation.Cycles() : args.Length > 1 && args[1] == "service" ? LiveValidation.Service() : LiveValidation.StampSemantics() + Environment.NewLine + LiveValidation.Service() + Environment.NewLine + LiveValidation.Cycles());
                return 0;

            case "contracts":
                Console.WriteLine(BenchReport.ContractSection(Scenarios.Catalogue()));
                return 0;

            case "inspect":
                return Inspect(args.Length > 1 ? args[1] : "full-128");

            case "wasapi":
                Console.WriteLine(WasapiProbe.Run(int.TryParse(Opt("--seconds"), out var sec) ? sec : 3));
                return 0;

            case "watch":
                Console.WriteLine(WasapiProbe.Watch(args.Length > 1 && int.TryParse(args[1], out var w) ? w : 30));
                return 0;

            case "real":
            {
                string root = args.Length > 1 ? args[1] : RealMusicRunner.DefaultRoot();
                string report = RealMusicRunner.Run(root);
                Console.WriteLine(report);
                string dir = Path.Combine(root, "reports");
                if (Directory.Exists(Path.Combine(root, "audio")) && report.Contains("###"))
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, $"real-{DateTime.Now:yyyyMMdd-HHmmss}.md"), report);
                }
                return 0;
            }

            default:
                Console.WriteLine("usage: bench [--quick] [--out file] | inspect <id> | contracts | wasapi [--seconds n] | watch [s] | real [dir] | list");
                return 0;
        }
    }

    private static int Inspect(string id)
    {
        var sc = Scenarios.Catalogue().FirstOrDefault(s => s.Id == id);
        if (sc == null) { Console.WriteLine($"unknown scenario '{id}' (try: list)"); return 1; }
        var r = ReplayRunner.Run(sc, PacketPlan.Ideal);
        var m = Metrics.Evaluate(sc, r);
        Console.WriteLine($"{sc.Id}: {sc.Description}\n{r.Frames.Count} frames, {r.RealtimeFactor:0}× real time\n");
        Console.WriteLine("t(s)  refBPM  BPM     conf  tempo     reliab.        beats  phase");
        for (double t = 2; t < sc.Seconds; t += 2)
        {
            var f = r.Frames.LastOrDefault(x => x.ArrivalSeconds <= t);
            if (f == null) continue;
            var s = f.Snapshot;
            Console.WriteLine($"{t,4:0}  {sc.Truth.BpmAt((long)(f.SourceEndSeconds * sc.SampleRate)),6:0.0}  {s.Rhythm.Bpm.Bpm,6:0.0}  {s.Rhythm.Bpm.Confidence,4:0.00}  {s.Rhythm.Tempo,-8}  {s.Rhythm.Reliability,-13}  {s.Rhythm.Beat.BeatCount,5}  {s.Rhythm.Beat.Phase,4:0.00}");
        }
        foreach (var k in m.Kinds) Console.WriteLine($"\n{k.Kind}: truth {k.Truth}, detected {k.Detected}, P {Stats.Pct(k.Precision)} R {Stats.Pct(k.Recall)}");
        return 0;
    }
}

internal sealed class GridProbe : IReplayConsumer
{
    private BeatCursor _c;
    public readonly List<BeatCrossing> Crossings = new();
    public IReadOnlyList<double> TickTimes(double d) => ConsumerSim.TickTimes(ConsumerProfile.Dmx44, d);
    public void OnTick(double v, AudioTime now, IAudioTimeline tl, IAudioEventStream ev, AudioSnapshot? latest)
    {
        var buf = new BeatCrossing[64];
        BeatPollResult r;
        do { r = tl.Poll(ref _c, now, buf, TimeSpan.FromSeconds(0.25)); for (int i = 0; i < r.Count; i++) Crossings.Add(buf[i]); } while (r.DestinationFull);
    }
}
