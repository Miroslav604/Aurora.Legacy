namespace Aurora.Show.Tests;

/// <summary>
/// M6 — the choreography as the Motion engine runs it: stepped by the shared musical clock (with its timer
/// fallback), taking over the Spiders scope only, held with the arms through a forced handover (M0), and
/// kept inside Stage's participation and intensity.
/// </summary>
public sealed class SpiderChoreographyEngineTests
{
    private static readonly RigDefinition Rig = TestRigs.WithRetiredSpiderC();

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    private static Guid Id(string name) => Rig.Fixtures.First(f => f.Name == name).Id;

    private static Dictionary<Guid, FixtureIntent> Active(params string[] names) =>
        Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => names.Length == 0 || names.Contains(f.Name)
                ? new FixtureIntent { IsActive = true, Dimmer = 0.5f }
                : new FixtureIntent { IsActive = false });

    private static SpiderChoreographySettings Pinned() => new()
    {
        Timing        = MotionTimingMode.Timer,
        StepSeconds   = 1f,
        Families      = [ChoreographyFamily.ArmToArm],
        Colors        = [LensRole.Primary],
        ColorModes    = [ChoreographyColorMode.Uniform],
        DensityMin    = 4, DensityMax = 4,
        BuildStyles   = [RevealStyle.Progressive],
        ReleaseStyles = [RevealStyle.Progressive],
        MoveProbability = 1f,
        HoldStepsMax  = 0,
        MoveStepsMin  = 3, MoveStepsMax = 3,
        LifetimeMin   = 3, LifetimeMax = 3,
        Groupings     = [ArmGrouping.AllFour],
        Relationships = [ArmRelationship.Identical],
        StepSize      = 0.1f, StepMin = -0.5f, StepMax = 0.5f,
    };

    private static MotionProfile Profile(SpiderChoreographySettings s) => new() { Name = "choreo", SpiderChoreography = s };

    private static Dictionary<Guid, FixtureIntent> Tick(
        MotionEngine engine, MotionProfile profile, float dt = 1f, AudioSnapshot? audio = null,
        Dictionary<Guid, FixtureIntent>? intents = null)
    {
        intents ??= Active();
        engine.Evolve(profile, audio, dt, intents, Rig, Palette);
        return intents;
    }

    private static int Lit(Dictionary<Guid, FixtureIntent> intents) =>
        new[] { "Spider L", "Spider R" }
            .Select(n => intents[Id(n)].SegmentColors)
            .Where(c => c is not null)
            .Sum(c => c!.Count(x => !x.Equals(RgbColor.Black)));

    private static (float LA, float LB, float RA, float RB) Tilts(Dictionary<Guid, FixtureIntent> intents)
    {
        var l = intents[Id("Spider L")].SpiderMotion!.Value;
        var r = intents[Id("Spider R")].SpiderMotion!.Value;
        return (l.TiltA, l.TiltB, r.TiltA, r.TiltB);
    }

    private static AudioSnapshot Locked(float phase, int bar = 0) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = 120f },
            Beat        = new BeatState { Phase = phase, BarIndex = bar },
        },
    };

    // ── Scope: Spiders only ────────────────────────────────────────────────

    [Fact]
    public void Choreography_takesOverTheSpidersScope_lensesAndArms()
    {
        var engine = new MotionEngine(new Random(1));
        var profile = Profile(Pinned()) with
        {
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = -0.9f, FixedTiltB = -0.9f },
            },
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Spiders] = new() { Timing = MotionTimingMode.Timer, StepSeconds = 8f, RunnerSize = 8, Intensity = SpiderLensIntensityMode.OnOff },
            },
        };

        var intents = Tick(engine, profile);

        Lit(intents).Should().Be(1, "the choreography's first Build step, not the animation's runner");
        Tilts(intents).LA.Should().BeApproximately(0f, 1e-5f, "the choreography's arms at the middle of their band, not the Fixed -0.9");
    }

    [Fact]
    public void SpiderC_isNotTouchedByTheChoreography()
    {
        var engine = new MotionEngine(new Random(1));
        var unauthored = Tick(engine, Profile(Pinned()));
        unauthored[Id("Spider C")].SegmentColors.Should().BeNull();
        unauthored[Id("Spider C")].SpiderMotion.Should().BeNull();
    }

    [Fact]
    public void SpiderC_keepsItsOwnFixedPositionAndLensesWhileTheChoreographyRuns()
    {
        var curtain = new MotionProfile
        {
            Name = "c",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Curtain] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = 0f, FixedTiltB = -6f / 45f },
            },
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Curtain] = new() { Pattern = MotionPatternKind.Alternating, Timing = MotionTimingMode.Timer, StepSeconds = 8f, Intensity = SpiderLensIntensityMode.OnOff },
            },
        };

        var alone = new MotionEngine(new Random(1));
        var together = new MotionEngine(new Random(1));
        var withChoreography = curtain with { SpiderChoreography = Pinned() };

        for (int i = 0; i < 40; i++)
        {
            var a = Tick(alone, curtain);
            var b = Tick(together, withChoreography);

            b[Id("Spider C")].SpiderMotion!.Value.TiltA.Should().Be(0f, "Arm A is damaged and never moves");
            b[Id("Spider C")].SpiderMotion!.Value.TiltB.Should().BeApproximately(-6f / 45f, 1e-5f);
            b[Id("Spider C")].SegmentColors.Should().Equal(a[Id("Spider C")].SegmentColors);
        }
    }

    [Fact]
    public void RemovingTheChoreography_resetsIt_soTheNextOneStartsAFreshExecution()
    {
        var engine = new MotionEngine(new Random(1));
        for (int i = 0; i < 6; i++) Tick(engine, Profile(Pinned()));
        engine.Choreography.Executions.Should().BeGreaterThan(0);

        Tick(engine, new MotionProfile { Name = "none" });

        engine.Choreography.Plan.Should().BeNull();
        engine.Choreography.Executions.Should().Be(0);
    }

    // ── The shared clock ───────────────────────────────────────────────────

    [Fact]
    public void BeatTiming_stepsOnTheBeat()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One });

        float[] phases = [0.9f, 0.95f, 0.05f, 0.5f, 0.9f, 0.05f];
        var lit = phases.Select(p => Lit(Tick(engine, profile, 0.05f, Locked(p)))).ToArray();

        lit.Should().Equal(0, 0, 1, 1, 1, 2);
    }

    [Fact]
    public void BeatTiming_everyTwoBeats()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Two });

        float[] phases = [0.9f, 0.05f, 0.9f, 0.05f, 0.9f, 0.05f, 0.9f, 0.05f];
        var lit = phases.Select(p => Lit(Tick(engine, profile, 0.05f, Locked(p)))).ToArray();

        lit.Should().Equal(0, 0, 0, 1, 1, 1, 1, 2);
    }

    [Fact]
    public void BarTiming_stepsOnTheBar()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.BarSync, StepBars = 1 });

        Lit(Tick(engine, profile, 0.05f, Locked(0.5f, bar: 3))).Should().Be(0, "bar 3 is only the baseline");
        Lit(Tick(engine, profile, 0.05f, Locked(0.6f, bar: 3))).Should().Be(0);
        Lit(Tick(engine, profile, 0.05f, Locked(0.5f, bar: 4))).Should().Be(1, "the bar advanced");
    }

    [Fact]
    public void WithoutAMusicLock_itKeepsStepping_atTheDefaultTempo()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One });

        var lit = Enumerable.Range(0, 4).Select(_ => Lit(Tick(engine, profile, 0.25f))).ToArray();

        lit.Should().Equal(new[] { 0, 1, 1, 2 }, "a step every 0.5 s (120 BPM) with no beat to follow");
    }

    [Fact]
    public void WithoutAMusicLock_itFallsBackAtTheLastTempoHeard()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One });

        var slow = new AudioSnapshot
        {
            Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Bpm = new BpmState { Bpm = 60f }, Beat = new BeatState { Phase = 0.5f } },
        };
        Tick(engine, profile, 0.01f, slow);                    // hear 60 BPM (a 1 s beat)

        Lit(Tick(engine, profile, 0.6f)).Should().Be(0);       // 0.6 s < 1 s
        Lit(Tick(engine, profile, 0.6f)).Should().Be(1);       // 1.2 s ≥ 1 s
    }

    [Fact]
    public void TimerTiming_ignoresTheMusic()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.Timer, StepSeconds = 1f });

        Lit(Tick(engine, profile, 0.5f, Locked(0.9f))).Should().Be(0);
        Lit(Tick(engine, profile, 0.5f, Locked(0.05f))).Should().Be(1, "1 s elapsed, whatever the beat did");
    }

    [Fact]
    public void ArmStepsAndLensSteps_shareOneClock()
    {
        // Lenses come on during Build and the arms step during Move; both advance on the very same
        // beats, so a beat is never taken by one and missed by the other.
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One, MoveStepsMin = 8, MoveStepsMax = 8, LifetimeMin = 8, LifetimeMax = 8 });

        Tick(engine, profile, 0.05f, Locked(0.8f));                              // first locked frame: nothing to step on
        float previousArm = engine.Choreography.Position0;

        for (int beat = 1; beat <= 8; beat++)
        {
            var intents = Tick(engine, profile, 0.05f, Locked(0.05f));           // the wrap is the beat
            Tick(engine, profile, 0.05f, Locked(0.4f));
            Tick(engine, profile, 0.05f, Locked(0.8f));

            if (beat <= 4)
            {
                Lit(intents).Should().Be(beat, $"beat {beat}: one lens per beat while building");
            }
            else
            {
                engine.Choreography.Position0.Should().NotBe(previousArm, $"beat {beat}: the arms step on the beat too");
            }
            previousArm = engine.Choreography.Position0;
        }
    }


    // ── M0 hold across forced handovers ────────────────────────────────────

    [Fact]
    public void AForcedHandover_holdsTheArmsAndTheChoreographyWithThem_thenResumes()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { LifetimeMin = 30, LifetimeMax = 30, MoveStepsMin = 30, MoveStepsMax = 30 });

        Dictionary<Guid, FixtureIntent> last = null!;
        for (int i = 0; i < 8; i++) last = Tick(engine, profile);            // through Build and into a long Move
        engine.Choreography.Stage.Should().Be(ChoreographyStage.Move);

        var held       = Tilts(last);
        var stage      = engine.Choreography.Stage;
        int executions = engine.Choreography.Executions;
        float position = engine.Choreography.Position0;
        int lit        = Lit(last);

        engine.FreezeSpiderMotion();                                          // what every forced Vibe/override change does

        for (int i = 0; i < 12; i++)
        {
            var during = Tick(engine, profile);
            Tilts(during).Should().Be(held, "the arms must not reposition mid-handover");
            Lit(during).Should().Be(lit, "nor may the lenses move on without them");
        }
        engine.Choreography.Stage.Should().Be(stage);
        engine.Choreography.Executions.Should().Be(executions);
        engine.Choreography.Position0.Should().Be(position, "the choreography itself is held");

        engine.UnfreezeSpiderMotion();
        var after = Tick(engine, profile);

        Math.Abs(Tilts(after).LA - held.LA).Should().BeLessThanOrEqualTo(0.1f + 1e-4f, "released: eased out of the hold, no jump");
        engine.Choreography.Position0.Should().NotBe(position, "and the choreography has resumed");
    }

    [Fact]
    public void ADarkRepositioning_staysDarkThroughAHandover()
    {
        var engine  = new MotionEngine(new Random(4));
        var profile = Profile(Pinned() with { RepositionProbability = 1f, StepSize = 0.02f });

        for (int i = 0; i < 3; i++) Tick(engine, profile);
        engine.Choreography.Stage.Should().Be(ChoreographyStage.Reposition);

        engine.FreezeSpiderMotion();
        for (int i = 0; i < 40; i++)
        {
            Lit(Tick(engine, profile)).Should().Be(0, "no premature illumination while the arms are held mid-reposition");
            engine.Choreography.Stage.Should().Be(ChoreographyStage.Reposition);
        }

        engine.UnfreezeSpiderMotion();
        int litAtArrival = -1;
        for (int i = 0; i < 80 && litAtArrival < 0; i++)
        {
            var intents = Tick(engine, profile);
            if (engine.Choreography.Stage == ChoreographyStage.Reposition) Lit(intents).Should().Be(0);
            else litAtArrival = Lit(intents);
        }
        litAtArrival.Should().BeGreaterThanOrEqualTo(0, "it does arrive, and only then do lenses come on");
    }

    // ── Stage participation and intensity ──────────────────────────────────

    [Fact]
    public void AFixtureStageLeftOff_isNeverReactivated_andTheOtherStillGetsItsOwnLenses()
    {
        var engine  = new MotionEngine(new Random(1));
        var profile = Profile(Pinned() with { DensityMin = 16, DensityMax = 16, BuildStyles = [RevealStyle.Instant] });
        var intents = Active("Spider L");

        Tick(engine, profile, 1f, null, intents);

        intents[Id("Spider R")].IsActive.Should().BeFalse();
        intents[Id("Spider R")].SegmentColors.Should().BeNull();
        intents[Id("Spider R")].SpiderMotion.Should().BeNull();
        intents[Id("Spider L")].SegmentColors.Should().HaveCount(8).And.OnlyContain(c => !c.Equals(RgbColor.Black), "all sixteen are lit; L's half is its own eight");
    }

    [Fact]
    public void TheChoreography_neverTouchesIntensity()
    {
        var engine = new MotionEngine(new Random(1));
        for (int i = 0; i < 60; i++)
        {
            var intents = Tick(engine, Profile(Pinned()));
            intents[Id("Spider L")].Dimmer.Should().Be(0.5f);
            intents[Id("Spider R")].Dimmer.Should().Be(0.5f);
            intents[Id("Spider L")].IsActive.Should().BeTrue();
        }
    }

    // ── Determinism ────────────────────────────────────────────────────────

    [Fact]
    public void ASeededEngine_playsTheSameChoreography_tickForTick()
    {
        var generative = new SpiderChoreographySettings
        {
            Timing = MotionTimingMode.Timer, StepSeconds = 1f,
            DensityMin = 0, DensityMax = 16, RepositionProbability = 0.5f,
            HoldStepsMin = 1, HoldStepsMax = 3, MoveStepsMin = 1, MoveStepsMax = 3, LifetimeMin = 2, LifetimeMax = 6,
            IndependentProbability = 0.3f,
        };

        string Play(int seed)
        {
            var engine = new MotionEngine(new Random(seed));
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 300; i++)
            {
                var intents = Tick(engine, Profile(generative));
                sb.Append(Lit(intents)).Append(':').Append(Tilts(intents)).Append(';');
            }
            return sb.ToString();
        }

        Play(5).Should().Be(Play(5));
        Play(5).Should().NotBe(Play(6));
    }

    // ── Authoring output and engine ownership ──────────────────────────────

    [Fact]
    public void ProfileSource_emitsAChoreography_soATunedOneCanBePromoted()
    {
        var profile = Profile(Pinned() with { RepositionProbability = 0.25f });

        string emitted   = ProfileSource.Emit(profile);
        string collapsed = string.Join(' ', emitted.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        collapsed.Should().Contain("SpiderChoreography = new SpiderChoreographySettings")
                 .And.Contain("Families = [ChoreographyFamily.ArmToArm]")
                 .And.Contain("BuildStyles = [RevealStyle.Progressive]")
                 .And.Contain("Groupings = [ArmGrouping.AllFour]")
                 .And.Contain("RepositionProbability = 0.25f");
        emitted.Should().Contain("multi-stage choreography");
    }

    [Theory]
    [InlineData("StageEngine.cs")]
    [InlineData("TransitionEngine.cs")]
    [InlineData("ColorEngine.cs")]
    public void NoOtherEngine_knowsTheChoreography(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "Aurora.Show", "Engines", file));

        text.Should().NotContain("Choreograph").And.NotContain("SpiderArmGroups");
    }

    [Fact]
    public void OnlySpiderSymphony_authorsGenerativeChoreography()
    {
        var vibes = SunsetVibes.All.Concat(MoonlightVibes.All).Concat(StarboundVibes.All).Concat(AfterglowVibes.All);

        vibes.Where(v => v.Motion.SpiderChoreography != null).Select(v => v.Name).Should().Equal("SpiderSymphony");
    }
}
