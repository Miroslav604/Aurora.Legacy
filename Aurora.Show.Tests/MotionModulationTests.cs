namespace Aurora.Show.Tests;

/// <summary>
/// M4 — Motion's intensity modulation. The contract under test: Stage composes a level and a
/// Min/Max/Ceiling band; Motion moves the level around itself strictly inside that band, may
/// separately suppress a fixture to zero, never lights a fixture Stage left off, and never stacks
/// two behaviors on one fixture. Expected values are hand-computed from the waveforms.
/// </summary>
public sealed class MotionModulationTests
{
    private static readonly RigDefinition Rig = TestRigs.WithRetiredSpiderC();

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    private static Guid Id(string name) => Rig.Fixtures.First(f => f.Name == name).Id;

    private const float Tol = 0.002f;

    // ── Builders ───────────────────────────────────────────────────────────

    private static StageFixtureRules Band(
        float min, float max, float ceiling = 1f,
        StageCoordination coordination = StageCoordination.Independent, string? with = null) => new()
    {
        Enabled = true, MinIntensity = min, MaxIntensity = max, Ceiling = ceiling,
        Coordination = coordination, CoordinatesWith = with,
    };

    private static StageProfile Stage(params (string Name, StageFixtureRules Rules)[] fixtures) => new()
    {
        Name     = "s",
        Fixtures = fixtures.ToDictionary(f => f.Name, f => f.Rules),
    };

    /// <summary>Every fixture inactive except the named ones, which sit at <paramref name="level"/>.</summary>
    private static Dictionary<Guid, FixtureIntent> Lit(float level, params string[] names) =>
        Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => names.Contains(f.Name)
                ? new FixtureIntent { IsActive = true, Dimmer = level }
                : new FixtureIntent { IsActive = false });

    private static IntensityModulation Rule(
        ModulationKind kind, float depth = 1f, float cycle = 4f, params string[] names) => new()
    {
        Kind = kind, Depth = depth, Timing = MotionTimingMode.Timer, CycleSeconds = cycle, FixtureNames = names,
    };

    private static MotionProfile Profile(params IntensityModulation[] rules) => new() { Name = "m", Modulation = rules };

    private static Dictionary<Guid, FixtureIntent> Step(
        MotionEngine engine, MotionProfile profile, StageProfile stage,
        Dictionary<Guid, FixtureIntent> intents, float dt, AudioSnapshot? audio = null)
    {
        engine.Evolve(profile, audio, dt, intents, Rig, Palette, stage);
        return intents;
    }

    /// <summary>One tick from a fresh engine: WL at <paramref name="level"/>, <paramref name="dt"/> into the cycle.</summary>
    private static float WlAfter(IntensityModulation rule, StageFixtureRules rules, float level, float dt, AudioSnapshot? audio = null) =>
        Step(new MotionEngine(), Profile(rule), Stage(("WL", rules)), Lit(level, "WL"), dt, audio)[Id("WL")].Dimmer;

    private static AudioSnapshot Energy(float overall = 0f, float delta = 0f) =>
        new() { Energy = new EnergyState { Overall = overall, EnergyDelta = delta } };

    private static AudioSnapshot Locked(float phase, float bpm = 120f, float overall = 0f) => new()
    {
        Energy = new EnergyState { Overall = overall },
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = bpm },
            Beat        = new BeatState { Phase = phase },
        },
    };

    // ── The four level behaviors ───────────────────────────────────────────

    [Theory]
    [InlineData(0.01f, 0.592f)]   // kick: just past the cycle start, near the top of the swing
    [InlineData(0.50f, 0.300f)]   // w = 2(0.5)² − 1 = −0.5
    [InlineData(0.99f, 0.200f)]   // decayed to the bottom
    public void Pulsation_kicksAtTheCycleStart_andDecays(float dt, float expected)
    {
        WlAfter(Rule(ModulationKind.Pulsation, cycle: 1f), Band(0.2f, 0.6f), 0.4f, dt)
            .Should().BeApproximately(expected, Tol);
    }

    [Theory]
    [InlineData(1f, 0.5f)]    // quarter cycle: sin = +1, depth 0.5 of a ±0.2 swing
    [InlineData(2f, 0.4f)]    // half cycle: back on the baseline
    [InlineData(3f, 0.3f)]    // three quarters: sin = −1
    public void Oscillate_swingsAroundTheBaseline(float dt, float expected)
    {
        WlAfter(Rule(ModulationKind.Oscillate, depth: 0.5f, cycle: 4f), Band(0.2f, 0.6f), 0.4f, dt)
            .Should().BeApproximately(expected, Tol);
    }

    [Fact]
    public void RiseAndHold_risesHoldsAndReleases()
    {
        var rule   = Rule(ModulationKind.RiseAndHold, cycle: 10f) with { RiseFraction = 0.4f, HoldFraction = 0.2f };
        var engine = new MotionEngine();
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));

        // One-second ticks across a ten-second cycle: phases 0.1 … 1.0.
        var expected = new[] { 0.3f, 0.4f, 0.5f, 0.6f, 0.6f, 0.6f, 0.5f, 0.4f, 0.3f, 0.2f };
        var actual   = expected.Select(_ => Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 1f)[Id("WL")].Dimmer).ToArray();

        for (int i = 0; i < expected.Length; i++)
            actual[i].Should().BeApproximately(expected[i], Tol, $"phase {(i + 1) / 10f:0.0}");
    }

    [Theory]
    [InlineData(0f, 0.2f)]    // silence: the bottom of the band
    [InlineData(0.5f, 0.4f)]  // mid energy: on the baseline
    [InlineData(1f, 0.6f)]    // peak: the top
    public void MusicReactive_overall_followsLoudness_aboveAndBelowTheBaseline(float overall, float expected)
    {
        WlAfter(new IntensityModulation { Kind = ModulationKind.MusicReactive, Depth = 1f }, Band(0.2f, 0.6f), 0.4f, 0.03f, Energy(overall))
            .Should().BeApproximately(expected, Tol);
    }

    [Theory]
    [InlineData(0.25f, 0.6f)]   // a build lifts it to the top
    [InlineData(0f, 0.4f)]      // no change: rests on the baseline
    [InlineData(-0.5f, 0.4f)]   // falling energy never dips it
    public void MusicReactive_delta_liftsAboveTheBaseline_onEnergyRises(float delta, float expected)
    {
        var rule = new IntensityModulation { Kind = ModulationKind.MusicReactive, Source = MusicReactiveSource.Delta, Depth = 1f };

        WlAfter(rule, Band(0.2f, 0.6f), 0.4f, 0.03f, Energy(delta: delta)).Should().BeApproximately(expected, Tol);
    }

    [Fact]
    public void MusicReactive_beat_liftsOnEachBeat_andDecaysOverOneBeat()
    {
        var rule   = new IntensityModulation { Kind = ModulationKind.MusicReactive, Source = MusicReactiveSource.Beat, Depth = 1f };
        var engine = new MotionEngine();
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));

        float At(float phase, float dt) => Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), dt, Locked(phase))[Id("WL")].Dimmer;

        At(0.9f, 0.01f).Should().BeApproximately(0.4f, Tol, "no beat yet");
        At(0.1f, 0.01f).Should().BeApproximately(0.6f, Tol, "the phase wrap is a beat: full lift");
        At(0.2f, 0.25f).Should().BeApproximately(0.5f, Tol, "a quarter second into a 0.5 s beat: half decayed");
        At(0.3f, 0.25f).Should().BeApproximately(0.4f, Tol, "back on the baseline by the next beat");
    }

    [Fact]
    public void MusicReactive_beat_restsOnTheBaseline_withoutARhythmLock()
    {
        var rule = new IntensityModulation { Kind = ModulationKind.MusicReactive, Source = MusicReactiveSource.Beat, Depth = 1f };

        WlAfter(rule, Band(0.2f, 0.6f), 0.4f, 0.1f, audio: null).Should().BeApproximately(0.4f, Tol);
    }

    // ── Stage's envelope and ceiling ───────────────────────────────────────

    [Fact]
    public void Ceiling_isNeverExceeded_evenWhenMaxIsHigher()
    {
        // Band 0.2–1.0 but ceiling 0.5: at the top of the swing the half-band would reach 0.55.
        WlAfter(Rule(ModulationKind.Oscillate, cycle: 4f), Band(0.2f, 1f, ceiling: 0.5f), 0.4f, 1f)
            .Should().BeApproximately(0.5f, Tol);
    }

    [Fact]
    public void Min_isNeverGoneBelow_byModulation()
    {
        WlAfter(Rule(ModulationKind.Oscillate, cycle: 4f), Band(0.2f, 0.6f), 0.2f, 3f)
            .Should().BeApproximately(0.2f, Tol, "already on the floor at the bottom of the swing: nowhere lower to go");
    }

    [Fact]
    public void ALevelOutsideTheBand_midBlend_isNotSnappedIntoIt()
    {
        // A blend between two looks can hand Motion a level under the incoming band's Min. The clamp
        // is widened to include it, so modulation neither raises it to Min nor pushes it past Max.
        float low = WlAfter(Rule(ModulationKind.Oscillate, cycle: 4f), Band(0.2f, 0.6f), 0.05f, 3f);
        low.Should().BeApproximately(0.05f, Tol, "at the bottom of the swing it stays where Stage left it");

        float high = WlAfter(Rule(ModulationKind.Oscillate, cycle: 4f), Band(0.2f, 0.6f), 0.05f, 1f);
        high.Should().BeInRange(0.05f, 0.6f);
    }

    [Fact]
    public void NoBehavior_atAnyDepthOrPhase_leavesTheStageBand()
    {
        var rng   = new Random(4242);
        var kinds = new[] { ModulationKind.Pulsation, ModulationKind.Oscillate, ModulationKind.RiseAndHold, ModulationKind.MusicReactive };

        for (int i = 0; i < 600; i++)
        {
            float min     = rng.NextSingle() * 0.5f;
            float max     = min + rng.NextSingle() * (1f - min);
            float ceiling = min + rng.NextSingle() * (1f - min);
            float top     = Math.Min(max, ceiling);
            float level   = min + rng.NextSingle() * (top - min);

            var rule = new IntensityModulation
            {
                Kind         = kinds[rng.Next(kinds.Length)],
                Depth        = rng.NextSingle(),
                Timing       = MotionTimingMode.Timer,
                CycleSeconds = 0.5f + rng.NextSingle() * 6f,
                RiseFraction = 0.1f + rng.NextSingle() * 0.5f,
                HoldFraction = rng.NextSingle() * 0.3f,
                Source       = (MusicReactiveSource)rng.Next(2),
            };

            var engine = new MotionEngine();
            var stage  = Stage(("WL", Band(min, max, ceiling)));
            var audio  = Energy(rng.NextSingle(), rng.NextSingle() - 0.3f);

            for (int tick = 0; tick < 4; tick++)
            {
                float result = Step(engine, Profile(rule), stage, Lit(level, "WL"), rng.NextSingle() * 1.5f, audio)[Id("WL")].Dimmer;

                result.Should().BeInRange(min - 1e-5f, top + 1e-5f,
                    $"{rule.Kind} depth {rule.Depth:0.00} on band {min:0.00}–{max:0.00} ceiling {ceiling:0.00} level {level:0.00}");
            }
        }
    }

    [Fact]
    public void WithoutStageLimits_aLevelIsLeftAlone()
    {
        var intents = Lit(0.4f, "WL");
        new MotionEngine().Evolve(Profile(Rule(ModulationKind.Oscillate)), null, 1f, intents, Rig, Palette, stage: null);

        intents[Id("WL")].Dimmer.Should().Be(0.4f, "without Stage's limits there is nothing safe to modulate within");
    }

    // ── Suppression ────────────────────────────────────────────────────────

    [Fact]
    public void Suppression_goesToZero_regardlessOfStagesMin()
    {
        var intents = Step(new MotionEngine(), Profile(Rule(ModulationKind.Suppression, cycle: 4f) with { DarkFraction = 1f }),
            Stage(("WL", Band(0.5f, 0.9f))), Lit(0.7f, "WL"), 0.1f);

        intents[Id("WL")].IsActive.Should().BeFalse();
        intents[Id("WL")].Dimmer.Should().Be(0f, "Min 0.5 is the floor for a lit fixture; suppression is not a lit fixture");
    }

    [Fact]
    public void Suppression_isASeparatePath_levelBehaviorsNeverProduceItsOutput()
    {
        // Same Stage, same Min: every level behavior keeps the fixture lit and at or above Min across a
        // whole cycle; only Suppression turns it off. A below-Min value therefore only ever arrives
        // with IsActive == false.
        var stage = Stage(("WL", Band(0.5f, 0.9f)));

        foreach (var kind in new[] { ModulationKind.Pulsation, ModulationKind.Oscillate, ModulationKind.RiseAndHold, ModulationKind.MusicReactive })
        {
            var engine = new MotionEngine();
            for (int i = 0; i < 20; i++)
            {
                var wl = Step(engine, Profile(Rule(kind, cycle: 2f)), stage, Lit(0.7f, "WL"), 0.1f)[Id("WL")];
                wl.IsActive.Should().BeTrue(kind.ToString());
                wl.Dimmer.Should().BeGreaterThanOrEqualTo(0.5f - 1e-5f, kind.ToString());
            }
        }
    }

    [Fact]
    public void Suppression_cyclesDarkThenLit_andLeavesTheLevelAloneWhenLit()
    {
        var engine = new MotionEngine();
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));
        var rule   = Rule(ModulationKind.Suppression, cycle: 4f) with { DarkFraction = 0.5f };

        var dark = Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 1f)[Id("WL")];     // phase 0.25
        dark.IsActive.Should().BeFalse();
        dark.Dimmer.Should().Be(0f);

        var lit = Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 2f)[Id("WL")];      // phase 0.75
        lit.IsActive.Should().BeTrue();
        lit.Dimmer.Should().Be(0.4f, "the lit half applies no modulation of its own");
    }

    [Fact]
    public void Suppression_ofOneGroup_leavesAnotherIlluminated()
    {
        var intents = Step(new MotionEngine(),
            Profile(Rule(ModulationKind.Suppression, cycle: 4f, names: ["L1", "L2"]) with { DarkFraction = 1f }),
            Stage(("L1", Band(0.2f, 0.6f)), ("L2", Band(0.2f, 0.6f)), ("R1", Band(0.2f, 0.6f)), ("R2", Band(0.2f, 0.6f))),
            Lit(0.4f, "L1", "L2", "R1", "R2"), 0.1f);

        intents[Id("L1")].IsActive.Should().BeFalse();
        intents[Id("L2")].IsActive.Should().BeFalse();
        intents[Id("R1")].IsActive.Should().BeTrue();
        intents[Id("R2")].Dimmer.Should().Be(0.4f);
    }

    // ── Stage ownership of participation ───────────────────────────────────

    [Theory]
    [InlineData(ModulationKind.Pulsation)]
    [InlineData(ModulationKind.Oscillate)]
    [InlineData(ModulationKind.RiseAndHold)]
    [InlineData(ModulationKind.MusicReactive)]
    [InlineData(ModulationKind.Suppression)]
    public void AFixtureStageLeftOff_staysOff_underEveryBehavior(ModulationKind kind)
    {
        // WR is dark in the composed intents (Stage disabled it); the rule names every fixture.
        var intents = Step(new MotionEngine(), Profile(Rule(kind, cycle: 2f)),
            Stage(("WL", Band(0.2f, 0.6f)), ("WR", Band(0.2f, 0.6f))), Lit(0.4f, "WL"), 0.5f, Energy(1f));

        intents[Id("WR")].IsActive.Should().BeFalse();
        intents[Id("WR")].Dimmer.Should().Be(0f);
    }

    // ── Per-fixture scope ──────────────────────────────────────────────────

    [Fact]
    public void RulesScopeToTheFixturesTheyName()
    {
        var intents = Step(new MotionEngine(),
            Profile(Rule(ModulationKind.Oscillate, cycle: 4f, names: ["WL"]),
                    Rule(ModulationKind.Pulsation, cycle: 4f, names: ["WR"])),
            Stage(("WL", Band(0.2f, 0.6f)), ("WR", Band(0.2f, 0.6f)), ("L1", Band(0.2f, 0.6f))),
            Lit(0.4f, "WL", "WR", "L1"), 1f);

        intents[Id("WL")].Dimmer.Should().BeApproximately(0.6f, Tol, "oscillate at a quarter cycle, full depth");
        intents[Id("WR")].Dimmer.Should().BeApproximately(0.425f, Tol, "pulsation at a quarter cycle: w = 2(0.75)² − 1 = 0.125");
        intents[Id("L1")].Dimmer.Should().Be(0.4f, "named by no rule");
    }

    [Fact]
    public void ARuleWithNoNames_governsEveryLitFixture()
    {
        var intents = Step(new MotionEngine(), Profile(Rule(ModulationKind.Oscillate, cycle: 4f)),
            Stage(("WL", Band(0.2f, 0.6f)), ("L1", Band(0.2f, 0.6f))), Lit(0.4f, "WL", "L1"), 1f);

        intents[Id("WL")].Dimmer.Should().BeApproximately(0.6f, Tol);
        intents[Id("L1")].Dimmer.Should().BeApproximately(0.6f, Tol);
    }

    // ── Coordination ───────────────────────────────────────────────────────

    private static StageProfile WashPair(StageFixtureRules wr, StageFixtureRules? wl = null) =>
        Stage(("WL", wl ?? Band(0.2f, 0.6f)), ("WR", wr));

    private static (float Wl, float Wr) PairAtQuarterCycle(StageProfile stage, params IntensityModulation[] rules)
    {
        var intents = Step(new MotionEngine(), Profile(rules), stage, Lit(0.4f, "WL", "WR"), 1f);
        return (intents[Id("WL")].Dimmer, intents[Id("WR")].Dimmer);
    }

    private static readonly IntensityModulation PairOscillate =
        Rule(ModulationKind.Oscillate, depth: 0.5f, cycle: 4f, names: ["WL", "WR"]);

    [Theory]
    [InlineData(StageCoordination.Independent)]
    [InlineData(StageCoordination.Synchronized)]
    public void PairInOneRule_movesTogether_unlessStageSaysOpposing(StageCoordination coordination)
    {
        var (wl, wr) = PairAtQuarterCycle(WashPair(Band(0.2f, 0.6f, coordination: coordination, with: "WL")), PairOscillate);

        wl.Should().BeApproximately(0.5f, Tol);
        wr.Should().BeApproximately(0.5f, Tol);
    }

    [Fact]
    public void OpposingPartner_runsTheSameBehavior_invertedAroundItsBaseline()
    {
        var (wl, wr) = PairAtQuarterCycle(WashPair(Band(0.2f, 0.6f, coordination: StageCoordination.Opposing, with: "WL")), PairOscillate);

        wl.Should().BeApproximately(0.5f, Tol, "up by 0.1");
        wr.Should().BeApproximately(0.3f, Tol, "down by 0.1: the opposite phase");
    }

    [Fact]
    public void MutuallyOpposing_invertsExactlyOne_soTheyStillOppose()
    {
        var stage = WashPair(
            wr: Band(0.2f, 0.6f, coordination: StageCoordination.Opposing, with: "WL"),
            wl: Band(0.2f, 0.6f, coordination: StageCoordination.Opposing, with: "WR"));

        var (wl, wr) = PairAtQuarterCycle(stage, PairOscillate);

        wl.Should().BeApproximately(0.5f, Tol);
        wr.Should().BeApproximately(0.3f, Tol, "two inversions would cancel into synchrony");
    }

    [Fact]
    public void OpposingAPartnerInAnotherRule_isNotInverted()
    {
        var (wl, wr) = PairAtQuarterCycle(
            WashPair(Band(0.2f, 0.6f, coordination: StageCoordination.Opposing, with: "WL")),
            Rule(ModulationKind.Oscillate, depth: 0.5f, cycle: 4f, names: ["WL"]),
            Rule(ModulationKind.Oscillate, depth: 0.5f, cycle: 4f, names: ["WR"]));

        wl.Should().BeApproximately(0.5f, Tol);
        wr.Should().BeApproximately(0.5f, Tol, "opposition needs both fixtures running the same behavior from the same rule");
    }

    [Fact]
    public void OpposingADisabledPartner_isNotInverted()
    {
        var stage = WashPair(
            wr: Band(0.2f, 0.6f, coordination: StageCoordination.Opposing, with: "WL"),
            wl: Band(0.2f, 0.6f) with { Enabled = false });

        var intents = Step(new MotionEngine(), Profile(PairOscillate), stage, Lit(0.4f, "WR"), 1f);

        intents[Id("WR")].Dimmer.Should().BeApproximately(0.5f, Tol);
    }

    [Fact]
    public void OpposingGroups_canTakeTurnsBeingSuppressed()
    {
        var engine = new MotionEngine();
        var stage  = Stage(("L1", Band(0.2f, 0.6f)),
                           ("R1", Band(0.2f, 0.6f, coordination: StageCoordination.Opposing, with: "L1")));
        var rule   = Rule(ModulationKind.Suppression, cycle: 4f, names: ["L1", "R1"]) with { DarkFraction = 0.5f };

        var first = Step(engine, Profile(rule), stage, Lit(0.4f, "L1", "R1"), 1f);     // phase 0.25: dark half
        first[Id("L1")].IsActive.Should().BeFalse();
        first[Id("R1")].IsActive.Should().BeTrue();

        var second = Step(engine, Profile(rule), stage, Lit(0.4f, "L1", "R1"), 2f);    // phase 0.75: lit half
        second[Id("L1")].IsActive.Should().BeTrue();
        second[Id("R1")].IsActive.Should().BeFalse();
    }

    // ── No double modulation ───────────────────────────────────────────────

    [Fact]
    public void AFixtureNamedByTwoRules_isGovernedByTheFirstOnly()
    {
        var stage = Stage(("WL", Band(0.2f, 0.6f)), ("L1", Band(0.2f, 0.6f)));

        // Silence: the catch-all music-reactive rule alone would send anything it governs to 0.2.
        var intents = Step(new MotionEngine(),
            Profile(Rule(ModulationKind.Oscillate, cycle: 4f, names: ["WL"]),
                    new IntensityModulation { Kind = ModulationKind.MusicReactive, Depth = 1f }),
            stage, Lit(0.4f, "WL", "L1"), 1f, Energy(0f));

        intents[Id("WL")].Dimmer.Should().BeApproximately(0.6f, Tol, "oscillate only — stacking the reactive rule on top would pull it down to 0.4");
        intents[Id("L1")].Dimmer.Should().BeApproximately(0.2f, Tol, "the catch-all still governs what the first rule does not name");
    }

    [Fact]
    public void RepeatingARule_doesNotCompound()
    {
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));
        var single = new IntensityModulation { Kind = ModulationKind.MusicReactive, Depth = 1f };

        float once  = Step(new MotionEngine(), Profile(single), stage, Lit(0.4f, "WL"), 0.1f, Energy(1f))[Id("WL")].Dimmer;
        float twice = Step(new MotionEngine(), Profile(single, single), stage, Lit(0.4f, "WL"), 0.1f, Energy(1f))[Id("WL")].Dimmer;

        twice.Should().BeApproximately(once, 1e-6f);
    }

    // ── Timing: fallback, lock, recovery ───────────────────────────────────

    [Theory]
    [InlineData(60f, 0.5414f)]    // 1 s beats → 4 s bar → phase 0.125 → sin(π/4) = 0.7071
    [InlineData(120f, 0.6f)]      // 0.5 s beats → 2 s bar → phase 0.25 → sin(π/2) = 1
    public void BarSyncRule_fallsBackToATimerAtTheConfiguredTempo_whenThereIsNoMusic(float fallbackBpm, float expected)
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.BarSync, StepBars = 1, FallbackBpm = fallbackBpm,
        };

        WlAfter(rule, Band(0.2f, 0.6f), 0.4f, 0.5f).Should().BeApproximately(expected, Tol);
    }

    [Fact]
    public void BeatRule_fallsBackAtTheLastHeardTempo_notTheConfiguredOne()
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One, FallbackBpm = 120f,
        };
        var engine = new MotionEngine();
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));

        // Hear 30 BPM (a 2 s beat) once, then lose the music.
        Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 0.001f, Locked(0.5f, bpm: 30f));
        var wl = Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 0.5f, audio: null)[Id("WL")];

        // 2 s cycle → 0.5 s is a quarter cycle (+1). At the configured 120 BPM it would be a full one.
        wl.Dimmer.Should().BeApproximately(0.6f, 0.01f);
    }

    [Fact]
    public void PhaseDoesNotJump_whenTheMusicIsLost()
    {
        var rule   = new IntensityModulation { Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Two };
        var engine = new MotionEngine();
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));

        float previous = float.NaN;
        for (int tick = 0; tick < 80; tick++)
        {
            var audio = tick < 40 ? Locked(((tick * 0.02f) + 0.3f) % 1f) : null;     // lock lost at tick 40
            float level = Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 0.01f, audio)[Id("WL")].Dimmer;

            if (!float.IsNaN(previous))
                Math.Abs(level - previous).Should().BeLessThan(0.02f, $"tick {tick}: a 10 ms step of a 2 s cycle cannot move the level this far");
            previous = level;
        }
    }

    [Fact]
    public void LockedPulsation_pullsOntoTheBeat_inSteps()
    {
        // The rule starts free-running a quarter of a cycle out of step with the music. Locked, each
        // beat boundary closes part of the gap, so the kick (the top of the swing) lands closer and
        // closer to the beat — gradually, not in one jump.
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Pulsation, Depth = 1f, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
        };
        var engine = new MotionEngine();
        var stage  = Stage(("WL", Band(0.2f, 0.6f)));

        for (int i = 0; i < 13; i++)                                 // 0.13 s unlocked: phase 0.26 of a 0.5 s cycle
            Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 0.01f, audio: null);

        var atBeats = new List<float>();
        float lastPhase = 0.9f;
        for (int tick = 0; tick < 400; tick++)
        {
            float phase = (0.9f + 0.02f * (tick + 1)) % 1f;          // 120 BPM sawtooth
            float level = Step(engine, Profile(rule), stage, Lit(0.4f, "WL"), 0.01f, Locked(phase))[Id("WL")].Dimmer;

            if (phase < lastPhase) atBeats.Add(level);
            lastPhase = phase;
        }

        atBeats.Should().HaveCountGreaterThan(6);
        atBeats[5].Should().BeGreaterThan(atBeats[0] + 0.1f, "the kick converges onto the beat");
        atBeats[5].Should().BeGreaterThan(0.55f, "and ends up near the top of the swing");
        for (int i = 1; i < 6; i++)
            atBeats[i].Should().BeGreaterThanOrEqualTo(atBeats[i - 1] - 1e-4f, "each beat improves on the last");
    }

    // ── Composition with the other Motion behaviors ────────────────────────

    [Fact]
    public void Chase_nonRunners_stayDark_andRunnersAreModulatedInsideTheBand()
    {
        var profile = new MotionProfile
        {
            Name       = "chaseplus",
            WashChoreography = new WashChoreographySettings { Fixtures = ["L1", "L2", "R1", "R2"], StepBeats = ChaseStepBeats.One, Size = 1 },
            Modulation = [Rule(ModulationKind.Oscillate, cycle: 4f)],
        };
        var stage = Stage(("L1", Band(0.5f, 0.9f)), ("L2", Band(0.5f, 0.9f)), ("R1", Band(0.5f, 0.9f)), ("R2", Band(0.5f, 0.9f)));

        var intents = Step(new MotionEngine(), profile, stage, Lit(0.7f, "L1", "L2", "R1", "R2"), 0.1f);   // short enough that the chase has not stepped off L1

        intents[Id("L1")].IsActive.Should().BeTrue();
        intents[Id("L1")].Dimmer.Should().BeInRange(0.5f, 0.9f);
        foreach (var dark in new[] { "L2", "R1", "R2" })
        {
            intents[Id(dark)].IsActive.Should().BeFalse(dark, "the chase suppressed it; modulation must not relight it");
            intents[Id(dark)].Dimmer.Should().Be(0f, dark);
        }
    }

    [Fact]
    public void ChaseLensAndModulation_allStepOnTheSameBeat()
    {
        var profile = new MotionProfile
        {
            Name  = "together",
            WashChoreography = new WashChoreographySettings { Fixtures = ["L1", "L2", "R1", "R2"], StepBeats = ChaseStepBeats.One, Size = 1 },
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Curtain] = new()
                {
                    Pattern = MotionPatternKind.Chase, RunnerSize = 1, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
                    Foreground = SpiderLensColorSource.FromRole(PaletteRole.Primary), Background = SpiderLensColorSource.Off,
                    Intensity = SpiderLensIntensityMode.OnOff,
                },
            },
        };
        var engine = new MotionEngine();
        var all    = new[] { "L1", "L2", "R1", "R2", "Spider C" };

        Dictionary<Guid, FixtureIntent> Tick(float phase) =>
            Step(engine, profile, Stage(), Lit(0.5f, all), 0.05f, Locked(phase));

        string Lit4(Dictionary<Guid, FixtureIntent> i) => string.Concat(new[] { "L1", "L2", "R1", "R2" }.Select(n => i[Id(n)].IsActive ? '1' : '0'));
        string Lens(Dictionary<Guid, FixtureIntent> i) => string.Join(',', i[Id("Spider C")].SegmentColors!.Select(c => c.R));

        var a = Tick(0.9f);
        var b = Tick(0.95f);
        Lit4(b).Should().Be(Lit4(a));
        Lens(b).Should().Be(Lens(a));

        var c = Tick(0.05f);        // the beat
        Lit4(c).Should().NotBe(Lit4(b), "the wash chase stepped");
        Lens(c).Should().NotBe(Lens(b), "the Spider lens animation stepped on the same tick");
    }

    // ── Forced handovers and Spider arm protection ─────────────────────────

    [Fact]
    public void SpiderArmHold_survivesAForcedHandover_whileModulationKeepsRunning()
    {
        var engine = new MotionEngine();
        var stage  = Stage(("Spider L", Band(0.2f, 0.6f)));

        MotionProfile Tilt(float tilt) => new()
        {
            Name = "tilt",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = tilt, FixedTiltB = tilt },
            },
            Modulation = [Rule(ModulationKind.Oscillate, cycle: 4f)],
        };

        Step(engine, Tilt(0.3f), stage, Lit(0.4f, "Spider L"), 0.1f);

        engine.FreezeSpiderMotion();     // what every forced Vibe/override change does
        var held = Step(engine, Tilt(-0.5f), stage, Lit(0.4f, "Spider L"), 1f)[Id("Spider L")];
        held.SpiderMotion!.Value.TiltA.Should().BeApproximately(0.3f, 0.0001f, "the arm must not reposition mid-handover");
        held.Dimmer.Should().BeInRange(0.2f, 0.6f, "but modulation is not frozen");

        engine.UnfreezeSpiderMotion();
        var easing = Step(engine, Tilt(-0.5f), stage, Lit(0.4f, "Spider L"), 0.1f)[Id("Spider L")];
        easing.SpiderMotion!.Value.TiltA.Should().BeInRange(-0.5f, 0.3f).And.NotBe(-0.5f, "it eases out of the hold rather than snapping");
    }

    // ── Engine ownership (code search) ─────────────────────────────────────

    [Theory]
    [InlineData("StageEngine.cs")]
    [InlineData("TransitionEngine.cs")]
    [InlineData("ColorEngine.cs")]
    public void NoOtherEngine_hasAnyIntensityModulationCode(string file)
    {
        string root = FindRepoRoot();
        string text = File.ReadAllText(Path.Combine(root, "Aurora.Show", "Engines", file));

        text.Should().NotContain("Modulat", $"{file}: intensity modulation belongs to Motion alone");
        text.Should().NotContain("MusicalClock").And.NotContain("StepCounter", $"{file}: the musical clock is Motion's");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Could not locate the repository root.");
    }

    // ── Through the whole Show pipeline ────────────────────────────────────

    private static ShowContext Ctx(DateTimeOffset t) => new() { Now = t, Audio = null };

    [Fact]
    public void ThroughShowService_modulationRespectsStagesBand_ceiling_andDisabledFixtures()
    {
        var rig = RigDefinition.CreateDefaultRig();
        var svc = ShowService.Create(rig);

        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage = new StageProfile
            {
                Name     = "banded",
                Fixtures = new Dictionary<string, StageFixtureRules>
                {
                    // Baseline defaults to the midpoint of 0.2–1.0 (0.6); the 0.5 ceiling clamps it to 0.5.
                    ["WL"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 1f, Ceiling = 0.5f },
                    ["WR"] = new() { Enabled = true, MinIntensity = 0.3f, MaxIntensity = 0.7f },
                },
            },
            Motion     = new MotionProfile { Name = "wobble", Modulation = [Rule(ModulationKind.Oscillate, cycle: 1f)] },
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f },
        });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        t = t.AddSeconds(1);
        svc.Tick(Ctx(t));          // the 0.05 s blend into the override has long settled

        float wlMin = float.MaxValue, wlMax = float.MinValue;
        for (int i = 0; i < 60; i++)
        {
            t = t.AddMilliseconds(33);
            var intent = svc.Tick(Ctx(t));

            var wl = intent.Fixtures[Id("WL")];
            var wr = intent.Fixtures[Id("WR")];
            wl.Dimmer.Should().BeInRange(0.2f - 1e-4f, 0.5f + 1e-4f, "never above the ceiling, never below Min");
            wr.Dimmer.Should().BeInRange(0.3f - 1e-4f, 0.7f + 1e-4f);
            intent.Fixtures[Id("L1")].IsActive.Should().BeFalse("Stage never enabled it, and a catch-all modulation rule must not");

            wlMin = Math.Min(wlMin, wl.Dimmer);
            wlMax = Math.Max(wlMax, wl.Dimmer);
        }

        (wlMax - wlMin).Should().BeGreaterThan(0.05f, "the modulation was actually moving the level");
    }
}
