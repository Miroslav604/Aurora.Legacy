using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Aurora.Show.Tests.Measurement;

namespace Aurora.Show.Tests;

/// <summary>
/// S5b — Curtain Atmosphere (WL, WR and all eight Pixel Bar zones) run end to end through the real <see cref="ShowDirector"/> on a Vibe that lights far more
/// (Immersive Glow), for 16 simulated minutes under five audio conditions and three seeds; plus the before/after of the look-scheduling policy. Invariants and
/// measurements of the simulation: they say nothing about how the room looks.
/// </summary>
public sealed class CurtainAtmosphereSimulationTests
{
    private static readonly AudioCondition[] AllAudio =
        [AudioCondition.None, AudioCondition.Silent, AudioCondition.Steady120, AudioCondition.VariableEnergy, AudioCondition.LockLostRegained];
    private static readonly int[] Seeds = [1, 2, 3];

    private static readonly Lazy<IReadOnlyDictionary<(AudioCondition, int), (WallRun Run, CurtainProbeResult Probe)>> Runs = new(() =>
    {
        var bag = new ConcurrentDictionary<(AudioCondition, int), (WallRun, CurtainProbeResult)>();
        Parallel.ForEach(AllAudio.SelectMany(a => Seeds.Select(s => (a, s))), k => bag[k] = CurtainStudy.Run(k.a, k.s));
        return bag.ToDictionary(kv => kv.Key, kv => kv.Value);
    });

    private static IEnumerable<(WallRun Run, CurtainProbeResult Probe)> All => Runs.Value.Values;

    // ── Participation and safety, on the composed output ─────────────────

    [Fact]
    public void OnlyWLWRAndThePixelBar_areEverActive_afterTheHandover()
    {
        foreach (var (r, _) in All) r.ForeignActiveTicks.Should().Be(0, $"{r.Audio} seed {r.Seed}: nothing but WL, WR and the bar may be lit");
    }

    [Fact]
    public void EveryCeilingIsRespected_andTheRoomBudgetNeverEngages()
    {
        foreach (var (r, p) in All)
        {
            r.MaxDimmerWL.Should().BeInRange(0.18f, 0.32f + 1e-4f, $"{r.Audio} seed {r.Seed}");
            r.MaxDimmerWR.Should().BeInRange(0.18f, 0.32f + 1e-4f, $"{r.Audio} seed {r.Seed}");
            p.MaxBarDimmer.Should().BeInRange(0.50, 0.70 + 1e-4, $"{r.Audio} seed {r.Seed}: the bar's band is 0.50–0.70");
            r.MinBudgetScale.Should().Be(1f, $"{r.Audio} seed {r.Seed}: no budget pumping");
        }
    }

    [Fact]
    public void NoEffect_noFault_noGestureAheadOfItsLooks()
    {
        foreach (var (r, _) in All)
        {
            r.EffectTicks.Should().Be(0);
            r.FaultTicks.Should().Be(0);
            r.CoordinationViolations.Should().Be(0);
            r.OpposingBeforeStageTicks.Should().Be(0, $"{r.Audio} seed {r.Seed}: breath only against the Opposing Stage look");
        }
    }

    [Fact]
    public void TheBarIsAMeaningfulContributor_notAnAccent()
    {
        foreach (var (r, p) in All)
        {
            p.BarMean.Should().BeGreaterThan(0.25, $"{r.Audio} seed {r.Seed}: the bar's mean level");
            p.BarMean.Should().BeGreaterThan(p.WallMean, "the curtain leads the walls");
        }
    }

    // ── Colour ───────────────────────────────────────────────────────────

    [Fact]
    public void TheBarBridgesTheWalls_exactly_whileHomeIsEstablished()
    {
        foreach (var (r, p) in All)
        {
            p.BridgeSamples.Should().BeGreaterThan(500, $"{r.Audio} seed {r.Seed}");
            p.MaxBridgeError.Should().BeLessThan(0.01, $"{r.Audio} seed {r.Seed}: the bar's end zones are the colours WL and WR wear");
        }
    }

    [Fact]
    public void AColorCompositionReallyChangesTheColorLook_andOthersKeepTheVibes()
    {
        foreach (var (r, p) in All)
        {
            p.EstablishedSamples.Should().BeGreaterThan(5000);
            p.ColorMismatchTicks.Should().Be(0, $"{r.Audio} seed {r.Seed}: while answer / gather are established their palette family is the look on stage, otherwise the Vibe's");
        }
        All.SelectMany(x => x.Run.Visits).Select(v => v.Id).Should().Contain(["answer", "gather"], "both Color compositions are reached somewhere in the runs");
    }

    [Fact]
    public void ColourKeepsEvolving_inSilenceAndWithoutAudio()
    {
        foreach (var audio in new[] { AudioCondition.None, AudioCondition.Silent })
        foreach (var s in Seeds) Runs.Value[(audio, s)].Run.HueTravelPerMin.Should().BeGreaterThan(15, $"{audio} seed {s}");
    }

    // ── Continuity ───────────────────────────────────────────────────────

    [Fact]
    public void TheCurtainNeverJumps_andNeitherDoTheWalls()
    {
        foreach (var (r, p) in All)
        {
            p.MaxZoneStep.Should().BeLessThan(0.12, $"{r.Audio} seed {r.Seed}: no bar zone changes by more than 0.12 of full in 0.1 s ({p.MaxZoneStepAt})");
            r.MaxTickStep.Should().BeLessThan(0.05, $"{r.Audio} seed {r.Seed}: no wall changes by more than 0.05 in one tick");
        }
    }

    // ── Sequence ─────────────────────────────────────────────────────────

    [Fact]
    public void TheSequence_isVaried_returnsHome_andRepeatsNoShortLoop()
    {
        foreach (var (r, _) in All)
        {
            var ids = r.Visits.Select(v => v.Id).ToList();
            ids.Count.Should().BeGreaterThanOrEqualTo(4, $"{r.Audio} seed {r.Seed}");
            ids.Distinct().Count().Should().BeGreaterThanOrEqualTo(3, $"{r.Audio} seed {r.Seed}");
            r.HomeShare.Should().BeInRange(0.25, 0.6, $"{r.Audio} seed {r.Seed}");
            r.ConsecutiveRepeats.Should().Be(0);
            int away = 0;
            foreach (var id in ids) { away = id == "home" ? 0 : away + 1; away.Should().BeLessThanOrEqualTo(2, $"{r.Audio} seed {r.Seed}"); }
        }
        All.SelectMany(x => x.Run.Visits).Select(v => v.Id).Distinct()
            .Should().BeEquivalentTo("home", "tide-right", "tide-left", "gather", "answer", "breath");
        Seeds.Select(s => string.Join(">", Runs.Value[(AudioCondition.Steady120, s)].Run.Visits.Select(v => v.Id))).Distinct().Count().Should().BeGreaterThan(1);
    }

    [Fact]
    public void SilenceAndNoAudio_doNotFreezeIt()
    {
        foreach (var audio in new[] { AudioCondition.None, AudioCondition.Silent })
        foreach (var s in Seeds) Runs.Value[(audio, s)].Run.Visits.Count.Should().BeGreaterThanOrEqualTo(4, $"{audio} seed {s}");
    }

    [Fact]
    public void ASeedGivesIdenticalOutput_andSeedsDiffer()
    {
        var again = CurtainStudy.Run(AudioCondition.Steady120, 2, withEvents: false).Run;
        again.Hash.Should().Be(Runs.Value[(AudioCondition.Steady120, 2)].Run.Hash);
        Seeds.Select(s => Runs.Value[(AudioCondition.Steady120, s)].Run.Hash).Distinct().Count().Should().BeGreaterThan(1);
    }

    // ── Spatial behaviour, on the bar ────────────────────────────────────

    [Fact]
    public void Tide_travelsTheWayItSays_Gather_goesBothWays_Answer_passesEmphasisAcross()
    {
        int Up(string id) => All.Sum(x => x.Probe.HeadSteps.GetValueOrDefault(id).Up);
        int Down(string id) => All.Sum(x => x.Probe.HeadSteps.GetValueOrDefault(id).Down);

        Up("tide-right").Should().BeGreaterThan(Down("tide-right") * 5, "WL → WR: the most-deviating zone steps toward higher indices");
        Down("tide-left").Should().BeGreaterThan((int)(Up("tide-left") * 1.5), "WR → WL");
        Up("gather").Should().BeGreaterThan(100); Down("gather").Should().BeGreaterThan(100);   // converge and release: both directions

        foreach (var id in new[] { "tide-right", "tide-left", "gather", "answer" })
            All.Where(x => x.Probe.Activity.ContainsKey(id)).Average(x => x.Probe.Activity[id].Sum / x.Probe.Activity[id].N).Should().BeGreaterThan(0.05, $"{id} moves the bar");

        double Flips(string id)
        {
            var ps = All.Select(x => x.Probe).Where(x => x.Exchange.ContainsKey(id)).ToList();
            return ps.Sum(x => x.Exchange[id].Flips) / Math.Max(1.0, ps.Sum(x => x.Exchange[id].Samples) * 0.1 / 60);
        }
        Flips("answer").Should().BeGreaterThan(5, "emphasis passes between the halves several times a minute");
        All.Where(x => x.Probe.Activity.ContainsKey("home")).Average(x => x.Probe.Activity["home"].Sum / x.Probe.Activity["home"].N)
            .Should().BeLessThan(0.01, "Home leaves the bar exactly the curtain ramp");
    }

    [Fact]
    public void Breath_runsTheWallsInAntiphase_andHomeTheirOwnCycles()
    {
        var breath = All.Where(x => x.Run.Breathing.ContainsKey("breath")).Select(x => x.Run.Breathing["breath"]).ToList();
        breath.Should().NotBeEmpty();
        foreach (var b in breath) { b.AmpWL.Should().BeGreaterThan(0.008); b.AmpWR.Should().BeGreaterThan(0.008); b.CosPhase.Should().BeLessThan(-0.5); }
        foreach (var h in All.Where(x => x.Run.Breathing.ContainsKey("home")).Select(x => x.Run.Breathing["home"]))
        { h.AmpWL.Should().BeGreaterThan(0.008); h.AmpWR.Should().BeGreaterThan(0.008); }
    }

    // ── Activation timing: S5a versus the scheduling policy ──────────────

    private static readonly Lazy<IReadOnlyList<(string Name, WallRun Run)>> Timing = new(() =>
    {
        var wallPolicy = WallAtmosphere.Character with { Preferences = WallAtmosphere.Character.Preferences with { NaturalWaitSeconds = 30f } };
        var curtainNatural = CurtainAtmosphere.Character with { Preferences = CurtainAtmosphere.Character.Preferences with { NaturalWaitSeconds = 3600f } };
        var jobs = new List<(string, int)>();
        foreach (var s in Seeds) { jobs.Add(("wall-natural", s)); jobs.Add(("wall-policy", s)); jobs.Add(("curtain-natural", s)); jobs.Add(("curtain-policy", s)); jobs.Add(("curtain-plain", s)); }
        var bag = new ConcurrentBag<(string, WallRun)>();
        Parallel.ForEach(jobs, j =>
        {
            var (name, s) = j;
            WallRun r = name switch
            {
                "wall-natural"    => WallStudy.Run(AudioCondition.Steady120, s, withEvents: false),
                "wall-policy"     => WallStudy.Run(AudioCondition.Steady120, s, character: wallPolicy, withEvents: false),
                "curtain-natural" => CurtainStudy.Run(AudioCondition.Steady120, s, curtainNatural, withEvents: false).Run,
                "curtain-policy"  => CurtainStudy.Run(AudioCondition.Steady120, s, withEvents: false).Run,
                _                 => WallStudy.Run(AudioCondition.Steady120, s, plain: true, withEvents: false, allowed: CurtainStudy.Allowed),
            };
            bag.Add(($"{name}#{s}", r));
        });
        return bag.OrderBy(x => x.Item1).ToList();
    });

    private static IEnumerable<WallRun> Of(string name) => Timing.Value.Where(x => x.Name.StartsWith(name + "#")).Select(x => x.Run);

    [Fact]
    public void TheSchedulingPolicy_shortensTheWaitForALook_withoutBreakingAnythingElse()
    {
        foreach (var (name, pair) in new[] { ("wall", ("wall-natural", "wall-policy")), ("curtain", ("curtain-natural", "curtain-policy")) })
        {
            var before = Of(pair.Item1).ToList(); var after = Of(pair.Item2).ToList();
            before.Sum(r => r.Visits.Count(v => v.LooksActiveAt - v.PlannedAt > 1)).Should().BeGreaterThan(0, $"{name}: the natural-only runs do wait for looks, or the comparison is empty");

            before.Max(r => r.MaxLookWaitSeconds).Should().BeGreaterThan(after.Max(r => r.MaxLookWaitSeconds), $"{name}: the longest wait");
            before.Average(r => r.InvisibleSeconds).Should().BeGreaterThan(after.Average(r => r.InvisibleSeconds) * 0.9, $"{name}: time without a gesture");
            before.Sum(r => r.LookInterventions).Should().Be(0, $"{name}: natural-only never asks");
            after.Max(r => r.MaxLookWaitSeconds).Should().BeLessThan(60, $"{name}: with the policy no look takes a minute");

            foreach (var r in before.Concat(after))
            {
                r.ForeignActiveTicks.Should().Be(0); r.CoordinationViolations.Should().Be(0); r.OpposingBeforeStageTicks.Should().Be(0); r.FaultTicks.Should().Be(0);
                r.MaxTickStep.Should().BeLessThan(0.05);
            }
        }
    }

    [Fact]
    public void ControlledTransitions_areFew_andNeverMoreBlendsThanTheyReplace()
    {
        var plain = Of("curtain-plain").ToList(); var after = Of("curtain-policy").ToList();
        for (int i = 0; i < after.Count; i++)
        {
            after[i].LookInterventions.Should().BeLessThanOrEqualTo(3, "a few controlled transitions in fifteen minutes, not a stream");
            // A controlled transition restarts the layer's timer, so it replaces rather than adds to the natural cadence; the handover is the one extra.
            after[i].BlendStarts.Should().BeLessThanOrEqualTo(plain.Max(p => p.BlendStarts) + after[i].LookInterventions + 3, "no more blends than the Vibe alone makes, plus the controlled ones and the handover");
        }
    }


    [Fact]
    public void WriteReport()
    {
        if (Environment.GetEnvironmentVariable("AURORA_S5B") != "1") return;
        var dir = Path.Combine(Path.GetDirectoryName(P0Runner.OutputDirectory())!, "s5b");
        Directory.CreateDirectory(dir);
        string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

        var sb = new StringBuilder();
        sb.AppendLine("| audio | seed | visits | home % | max WL/WR | foreign | effects | viol | forced looks | blends | hue °/min | invisible s | longest pause s | mean wait s | max wait s | bar mean | wall mean | room est mean/max | budget scale | bridge err mean/max | max zone step |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var ((a, s), (r, p)) in Runs.Value.OrderBy(k => k.Key.Item1.ToString()).ThenBy(k => k.Key.Item2))
            sb.AppendLine($"| {a} | {s} | {r.Visits.Count} | {F(r.HomeShare * 100, "0")} | {F(r.MaxDimmerWL)}/{F(r.MaxDimmerWR)} | {r.ForeignActiveTicks} | {r.EffectTicks} | {r.CoordinationViolations + r.OpposingBeforeStageTicks} | {r.LookInterventions} | {r.BlendStarts} | {F(r.HueTravelPerMin, "0")} | {F(r.InvisibleSeconds, "0")} | {F(r.LongestPauseSeconds, "0")} | {F(r.MeanLookWaitSeconds, "0")} | {F(r.MaxLookWaitSeconds, "0")} | {F(p.BarMean)} | {F(p.WallMean)} | {F(r.RoomEstimateMean, "0.000")}/{F(r.RoomEstimateMax, "0.000")} | {F(r.MinBudgetScale)} | {F(p.MeanBridgeError)}/{F(p.MaxBridgeError)} | {F(p.MaxZoneStep, "0.000")} |");
        File.WriteAllText(Path.Combine(dir, "summary.md"), sb.ToString());

        var tm = new StringBuilder("| run | seeds | visits needing a look | mean wait s | max wait s | gesture-free s (total) | longest pause s | controlled transitions | blends begun |\n|---|---|---|---|---|---|---|---|---|\n");
        foreach (var name in new[] { "wall-natural", "wall-policy", "curtain-natural", "curtain-policy", "curtain-plain" })
        {
            var rs = Of(name).ToList();
            var waits = rs.SelectMany(r => r.Visits).Select(v => v.LooksActiveAt - v.PlannedAt).Where(w => w > 1).ToList();
            tm.AppendLine($"| {name} | {rs.Count} | {waits.Count} | {F(waits.DefaultIfEmpty(0).Average(), "0")} | {F(waits.DefaultIfEmpty(0).Max(), "0")} | {F(rs.Average(r => r.InvisibleSeconds), "0")} | {F(rs.Max(r => r.LongestPauseSeconds), "0")} | {rs.Sum(r => r.LookInterventions)} | {F(rs.Average(r => r.BlendStarts), "0.0")} |");
        }
        File.WriteAllText(Path.Combine(dir, "timing.md"), tm.ToString());
        File.WriteAllText(Path.Combine(dir, "zone-steps.txt"), string.Join(Environment.NewLine, Runs.Value.OrderBy(k => k.Key.Item1.ToString()).ThenBy(k => k.Key.Item2).Select(kv => $"{kv.Key.Item1} seed {kv.Key.Item2}: {kv.Value.Probe.MaxZoneStep:0.000} at {kv.Value.Probe.MaxZoneStepAt}")));

        var beh = new StringBuilder("| composition | visits | bar activity (mean zone deviation) | head steps up/down | centre vs edge: centre leads % | left/right flips per minute |\n|---|---|---|---|---|---|\n");
        foreach (var id in new[] { "home", "tide-right", "tide-left", "gather", "answer", "breath" })
        {
            var ps = All.Where(x => x.Probe.Activity.ContainsKey(id)).Select(x => x.Probe).ToList();
            if (ps.Count == 0) { beh.AppendLine($"| {id} | 0 | | | | |"); continue; }
            int up = ps.Sum(x => x.HeadSteps.GetValueOrDefault(id).Up), down = ps.Sum(x => x.HeadSteps.GetValueOrDefault(id).Down);
            double lead = ps.Sum(x => x.Convergence.GetValueOrDefault(id).CentreLeads) / Math.Max(1, ps.Sum(x => x.Convergence.GetValueOrDefault(id).Samples)) * 100;
            double flips = ps.Sum(x => x.Exchange.GetValueOrDefault(id).Flips) / Math.Max(1.0, ps.Sum(x => x.Exchange.GetValueOrDefault(id).Samples) * 0.1 / 60);
            beh.AppendLine($"| {id} | {All.Count(x => x.Run.Visits.Any(v => v.Id == id))} runs | {F(ps.Average(x => x.Activity[id].Sum / x.Activity[id].N), "0.000")} | {up}/{down} | {F(lead, "0")} | {F(flips, "0.0")} |");
        }
        File.WriteAllText(Path.Combine(dir, "behaviour.md"), beh.ToString());
        foreach (var key in new[] { (AudioCondition.Steady120, 1), (AudioCondition.Silent, 2), (AudioCondition.LockLostRegained, 3) })
            File.WriteAllText(Path.Combine(dir, $"timeline-{key.Item1}-seed{key.Item2}.txt"), WallStudy.Timeline(Runs.Value[key].Run).Replace("Wall Atmosphere", "Curtain Atmosphere"));
    }
}
