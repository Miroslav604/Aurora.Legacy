using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Aurora.Show.Tests.Measurement;

namespace Aurora.Show.Tests;

/// <summary>
/// S5a — Wall Atmosphere run end to end through the real <see cref="ShowDirector"/>, on a Vibe that lights far more than WL and WR (Immersive Glow: six
/// washes and the Pixel Bar), for 16 simulated minutes under five audio conditions and three seeds. These are invariants and measurements of the
/// simulation. They say nothing about how the room looks: that needs the rig.
/// </summary>
public sealed class WallAtmosphereSimulationTests
{
    private static readonly AudioCondition[] AllAudio =
        [AudioCondition.None, AudioCondition.Silent, AudioCondition.Steady120, AudioCondition.VariableEnergy, AudioCondition.LockLostRegained];
    private static readonly int[] Seeds = [1, 2, 3];

    // 15 runs of ~1.5 s each, computed once and shared by every test in this class.
    private static readonly Lazy<IReadOnlyDictionary<(AudioCondition, int), WallRun>> Runs = new(() =>
    {
        var bag = new ConcurrentDictionary<(AudioCondition, int), WallRun>();
        Parallel.ForEach(AllAudio.SelectMany(a => Seeds.Select(s => (a, s))), k => bag[k] = WallStudy.Run(k.a, k.s));
        return bag;
    });

    private static IEnumerable<WallRun> All => Runs.Value.Values;

    // ── Invariants ───────────────────────────────────────────────────────

    [Fact]
    public void OnlyWLAndWR_areEverActive_afterTheHandover_onAVibeThatLightsMuchMore()
    {
        foreach (var r in All) r.ForeignActiveTicks.Should().Be(0, $"{r.Audio} seed {r.Seed}: no fixture but WL and WR may be lit");
    }

    [Fact]
    public void BothWallsStayWithinTheirCeiling_andTheyDoLight()
    {
        foreach (var r in All)
        {
            r.MaxDimmerWL.Should().BeInRange(0.18f, 0.32f + 1e-4f, $"{r.Audio} seed {r.Seed}");
            r.MaxDimmerWR.Should().BeInRange(0.18f, 0.32f + 1e-4f, $"{r.Audio} seed {r.Seed}");
        }
    }

    [Fact]
    public void NoEffectIsEverActivated()
    {
        foreach (var r in All) r.EffectTicks.Should().Be(0, $"{r.Audio} seed {r.Seed}");
    }

    [Fact]
    public void NoGestureIsEverVisible_whileALookItDependsOnIsNotOnStage()
    {
        foreach (var r in All)
        {
            r.CoordinationViolations.Should().Be(0, $"{r.Audio} seed {r.Seed}");
            r.OpposingBeforeStageTicks.Should().Be(0, $"{r.Audio} seed {r.Seed}: the opposing gesture appeared before the Opposing Stage look");
        }
    }

    [Fact]
    public void TheConductorNeverFaults_andNeverNeedsToForceALook()
    {
        foreach (var r in All)
        {
            r.FaultTicks.Should().Be(0);
            r.LookInterventions.Should().Be(0, $"{r.Audio} seed {r.Seed}: the looks arrived by themselves");
        }
    }

    [Fact]
    public void ASeedGivesIdenticalOutput_andSeedsDiffer()
    {
        var again = WallStudy.Run(AudioCondition.Steady120, 2, withEvents: false);
        again.Hash.Should().Be(Runs.Value[(AudioCondition.Steady120, 2)].Hash);
        Seeds.Select(s => Runs.Value[(AudioCondition.Steady120, s)].Hash).Distinct().Count().Should().BeGreaterThan(1);
    }

    // ── Behaviour ────────────────────────────────────────────────────────

    [Fact]
    public void SilenceAndNoAudio_doNotFreezeTheExperience()
    {
        foreach (var audio in new[] { AudioCondition.None, AudioCondition.Silent })
        foreach (var s in Seeds)
        {
            var r = Runs.Value[(audio, s)];
            r.Visits.Count.Should().BeGreaterThanOrEqualTo(4, $"{audio} seed {s}: compositions keep changing");
            r.HueTravelPerMin.Should().BeGreaterThan(5, $"{audio} seed {s}: colour keeps evolving");
            r.ByComposition.Values.Any(c => c.StdWL > 0.005 || c.StdWR > 0.005).Should().BeTrue($"{audio} seed {s}: the walls keep breathing");
        }
    }

    [Fact]
    public void TheSequence_usesSeveralExpressions_returnsHomeOften_andIsNotAShortLoop()
    {
        foreach (var r in All)
        {
            var ids = r.Visits.Select(v => v.Id).ToList();
            ids.Count.Should().BeGreaterThanOrEqualTo(4, $"{r.Audio} seed {r.Seed}: something changes every few minutes");
            ids.Distinct().Count().Should().BeGreaterThanOrEqualTo(3, $"{r.Audio} seed {r.Seed}");
            r.HomeShare.Should().BeInRange(0.3, 0.6, $"{r.Audio} seed {r.Seed}: Home is the recognisable self, not all of it");
            r.ConsecutiveRepeats.Should().Be(0, $"{r.Audio} seed {r.Seed}: never the same composition twice running");

            int away = 0;
            foreach (var id in ids) { away = id == "home" ? 0 : away + 1; away.Should().BeLessThanOrEqualTo(2, $"{r.Audio} seed {r.Seed}: Home is returned to after at most two expressions"); }
        }
        // Across seeds the order differs: no fixed sequence.
        Seeds.Select(s => string.Join(">", Runs.Value[(AudioCondition.Steady120, s)].Visits.Select(v => v.Id))).Distinct().Count().Should().BeGreaterThan(1);
        // And every expression is reached somewhere in the 15 runs.
        All.SelectMany(r => r.Visits.Select(v => v.Id)).Distinct().Should().BeEquivalentTo("home", "unison", "dialogue-left", "dialogue-right", "opposing");
    }

    [Fact]
    public void ThePausesBetweenGestures_areBoundedByTheLookWait_notOpenEnded()
    {
        foreach (var r in All)
            r.LongestPauseSeconds.Should().BeLessThan(200, $"{r.Audio} seed {r.Seed}: the longest stretch with no gesture visible (rests plus waiting for a Stage look)");
    }


    [Fact]
    public void EachCompositionBreathesTheWayItSays()
    {
        // Amplitude of each wall at the composition's own period, and the phase between the walls — blind to Stage's slow level changes.
        var seen = new HashSet<string>();
        foreach (var r in All)
        foreach (var (id, b) in r.Breathing)
        {
            seen.Add(id);
            switch (id)
            {
                case "dialogue-left":  b.AmpWL.Should().BeGreaterThan(0.012); b.AmpWR.Should().BeLessThan(b.AmpWL / 3, "WL leads, WR holds"); break;
                case "dialogue-right": b.AmpWR.Should().BeGreaterThan(0.012); b.AmpWL.Should().BeLessThan(b.AmpWR / 3, "WR leads, WL holds"); break;
                case "unison":         b.AmpWL.Should().BeGreaterThan(0.008); b.AmpWR.Should().BeGreaterThan(0.008); b.CosPhase.Should().BeGreaterThan(0.5, "the walls rise and fall together"); break;
                case "opposing":       b.AmpWL.Should().BeGreaterThan(0.008); b.AmpWR.Should().BeGreaterThan(0.008); b.CosPhase.Should().BeLessThan(-0.5, "the walls run in antiphase"); break;
                case "home":           b.AmpWL.Should().BeGreaterThan(0.008); b.AmpWR.Should().BeGreaterThan(0.008); break;
            }
        }
        seen.Should().BeEquivalentTo("home", "unison", "dialogue-left", "dialogue-right", "opposing");
    }


    [Fact]
    public void CompositionBoundaries_neverStepALevelByMoreThanAFewPercent()
    {
        foreach (var r in All)
            r.MaxTickStep.Should().BeLessThan(0.05, $"{r.Audio} seed {r.Seed}: no tick changes a wall by more than 0.05 of full");
    }

    [Fact]
    public void TheOpposingCompositionWaitsForItsStageLook_andThatWaitIsMeasured()
    {
        var withOpposing = All.Where(r => r.Visits.Any(v => v.Id == "opposing")).ToList();
        withOpposing.Should().NotBeEmpty("the opposing composition is reached in at least some runs");
        foreach (var r in withOpposing)
            foreach (var v in r.Visits.Where(v => v.Id == "opposing"))
            {
                v.LooksActiveAt.Should().BeGreaterThanOrEqualTo(v.PlannedAt);
                v.EstablishedAt.Should().BeGreaterThanOrEqualTo(v.LooksActiveAt, "the gesture is established only after the looks");
            }
    }

    // ── The opt-in report ────────────────────────────────────────────────

    [Fact]
    public void WriteReport()
    {
        if (Environment.GetEnvironmentVariable("AURORA_S5A") != "1") return;
        var dir = Path.Combine(Path.GetDirectoryName(P0Runner.OutputDirectory())!, "s5a");
        Directory.CreateDirectory(dir);

        var sb = new StringBuilder();
        string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);
        sb.AppendLine("| audio | seed | visits | home % | distinct 3-grams | max WL / WR | foreign active | effects | violations | forced looks | hue °/min | longest pause s | mean look wait s | max tick step | max 1 s step |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var r in Runs.Value.Values.OrderBy(r => r.Audio).ThenBy(r => r.Seed))
            sb.AppendLine($"| {r.Audio} | {r.Seed} | {r.Visits.Count} | {F(r.HomeShare * 100, "0")} | {F(r.Repetition, "0.00")} | {F(r.MaxDimmerWL)} / {F(r.MaxDimmerWR)} | {r.ForeignActiveTicks} | {r.EffectTicks} | {r.CoordinationViolations + r.OpposingBeforeStageTicks} | {r.LookInterventions} | {F(r.HueTravelPerMin, "0")} | {F(r.LongestPauseSeconds, "0")} | {F(r.MeanLookWaitSeconds, "0")} | {F(r.MaxTickStep, "0.000")} | {F(r.MaxOneSecondStep, "0.000")} |");
        File.WriteAllText(Path.Combine(dir, "summary.md"), sb.ToString());

        var mod = new StringBuilder("| composition | visits measured | WL amplitude at its period | WR amplitude at its period | phase between walls (cos) |" + Environment.NewLine + "|---|---|---|---|---|" + Environment.NewLine);
        foreach (var id in new[] { "home", "unison", "dialogue-left", "dialogue-right", "opposing" })
        {
            var cs = All.Where(r => r.Breathing.ContainsKey(id)).Select(r => r.Breathing[id]).ToList();
            if (cs.Count == 0) { mod.AppendLine($"| {id} | 0 | | | |"); continue; }
            mod.AppendLine($"| {id} | {cs.Sum(c => c.Visits)} | {F(cs.Average(c => c.AmpWL), "0.000")} | {F(cs.Average(c => c.AmpWR), "0.000")} | {F(cs.Average(c => c.CosPhase))} |");
        }
        File.WriteAllText(Path.Combine(dir, "modulation.md"), mod.ToString());

        foreach (var key in new[] { (AudioCondition.Steady120, 1), (AudioCondition.Silent, 2), (AudioCondition.LockLostRegained, 3) })
            File.WriteAllText(Path.Combine(dir, $"timeline-{key.Item1}-seed{key.Item2}.txt"), WallStudy.Timeline(Runs.Value[key]));
    }
}
