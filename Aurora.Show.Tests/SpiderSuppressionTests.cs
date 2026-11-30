namespace Aurora.Show.Tests;

/// <summary>
/// Two kinds of dark. A fixture <i>Stage disabled</i> is inactive (and an inactive Spider is parked at
/// centre by the DMX mapper). A fixture <i>Motion suppressed</i> is dark but stays active, with its arms
/// still under Motion's control, so it can reposition while dark.
/// </summary>
public sealed class SpiderSuppressionTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    private static Guid Id(string name) => Rig.Fixtures.First(f => f.Name == name).Id;

    private static Dictionary<Guid, FixtureIntent> Lit(params string[] names) =>
        Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => names.Contains(f.Name)
                ? new FixtureIntent
                {
                    IsActive = true, Dimmer = 0.6f, Color = new RgbColor(1f, 0f, 0f),
                    SegmentColors = Enumerable.Repeat(new RgbColor(1f, 0f, 0f), 8).ToArray(),
                }
                : new FixtureIntent { IsActive = false });

    private static StageProfile Stage(params string[] names) => new()
    {
        Name     = "s",
        Fixtures = names.ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.9f }),
    };

    private static IntensityModulation Suppress(float dark = 1f, params string[] names) => new()
    {
        Kind = ModulationKind.Suppression, DarkFraction = dark, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = names,
    };

    private static MotionProfile Stepping(params IntensityModulation[] rules) => new()
    {
        Name = "m",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.BeatStepped, StepSize = 0.1f },
        },
        Modulation = rules,
    };

    private static AudioSnapshot Beat(float phase) => new()
    {
        Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Bpm = new BpmState { Bpm = 120f }, Beat = new BeatState { Phase = phase } },
    };

    private static Dictionary<Guid, FixtureIntent> Run(
        MotionEngine engine, MotionProfile profile, StageProfile stage, float dt, AudioSnapshot? audio, params string[] lit)
    {
        var intents = Lit(lit);
        engine.Evolve(profile, audio, dt, intents, Rig, Palette, stage);
        return intents;
    }

    // ── A suppressed Spider ────────────────────────────────────────────────

    [Fact]
    public void ASuppressedSpider_staysActive_withEveryLensOffAndNoDimmer()
    {
        var intents = Run(new MotionEngine(), Stepping(Suppress(names: "Spider L")), Stage("Spider L", "Spider R"), 0.1f, null, "Spider L", "Spider R");

        var l = intents[Id("Spider L")];
        l.IsActive.Should().BeTrue("so the DMX mapper keeps sending its tilt instead of parking it at centre");
        l.Dimmer.Should().Be(0f);
        l.SegmentColors.Should().HaveCount(8).And.OnlyContain(c => c.Equals(RgbColor.Black));
        l.SpiderMotion.Should().NotBeNull();

        intents[Id("Spider R")].SegmentColors.Should().OnlyContain(c => c.Equals(new RgbColor(1f, 0f, 0f)), "the other Spider is not named by the rule");
        intents[Id("Spider R")].Dimmer.Should().Be(0.6f);
    }

    [Fact]
    public void ASuppressedSpider_keepsItsArmsUnderMotionsControl_theyMoveWhileDark()
    {
        var engine  = new MotionEngine();
        var profile = Stepping(Suppress(names: ["Spider L", "Spider R"]));
        var stage   = Stage("Spider L", "Spider R");

        Run(engine, profile, stage, 0.01f, Beat(0.8f), "Spider L", "Spider R");      // first locked frame
        var tilts = new List<float>();
        for (int beat = 0; beat < 4; beat++)
        {
            var intents = Run(engine, profile, stage, 0.01f, Beat(0.05f), "Spider L", "Spider R");
            Run(engine, profile, stage, 0.01f, Beat(0.8f), "Spider L", "Spider R");

            intents[Id("Spider L")].IsActive.Should().BeTrue();
            intents[Id("Spider L")].SegmentColors.Should().OnlyContain(c => c.Equals(RgbColor.Black));
            tilts.Add(intents[Id("Spider L")].SpiderMotion!.Value.TiltA);
        }

        tilts.Distinct().Should().HaveCountGreaterThan(2, "the arms stepped on the beat while the lenses stayed dark");
    }

    [Fact]
    public void ASuppressedSpider_withNoMovementAuthored_isStillActive_soItsTiltIsNotParked()
    {
        var profile = new MotionProfile { Name = "m", Modulation = [Suppress(names: "Spider L")] };

        var l = Run(new MotionEngine(), profile, Stage("Spider L"), 0.1f, null, "Spider L")[Id("Spider L")];

        l.IsActive.Should().BeTrue();
        l.SegmentColors.Should().OnlyContain(c => c.Equals(RgbColor.Black));
    }

    [Fact]
    public void ASuppressedSpider_cyclesBackToLit_withItsLensesIntact()
    {
        var engine  = new MotionEngine();
        var profile = Stepping(Suppress(0.5f, "Spider L"));
        var stage   = Stage("Spider L");

        var dark = Run(engine, profile, stage, 1f, null, "Spider L")[Id("Spider L")];       // phase 0.25: dark half
        dark.SegmentColors.Should().OnlyContain(c => c.Equals(RgbColor.Black));

        var lit = Run(engine, profile, stage, 2f, null, "Spider L")[Id("Spider L")];        // phase 0.75: lit half
        lit.Dimmer.Should().Be(0.6f);
        lit.SegmentColors.Should().OnlyContain(c => c.Equals(new RgbColor(1f, 0f, 0f)));
    }

    // ── Everything else is as before ───────────────────────────────────────

    [Fact]
    public void ASuppressedWash_isStillSwitchedOffOutright()
    {
        var profile = new MotionProfile { Name = "m", Modulation = [Suppress(names: "WL")] };

        var wl = Run(new MotionEngine(), profile, Stage("WL", "WR"), 0.1f, null, "WL", "WR")[Id("WL")];

        wl.IsActive.Should().BeFalse();
        wl.Dimmer.Should().Be(0f);
        Run(new MotionEngine(), profile, Stage("WL", "WR"), 0.1f, null, "WL", "WR")[Id("WR")].Dimmer.Should().Be(0.6f);
    }

    [Fact]
    public void AFixtureStageDisabled_staysInactive_andIsNeverGivenArmsOrLenses()
    {
        var profile = Stepping(Suppress(names: ["Spider L", "Spider R"]));

        // Spider R is dark in the composed intents: Stage disabled it.
        var intents = Run(new MotionEngine(), profile, Stage("Spider L"), 0.1f, null, "Spider L");

        var r = intents[Id("Spider R")];
        r.IsActive.Should().BeFalse("Stage's disabled fixtures keep the existing parking behaviour");
        r.SpiderMotion.Should().BeNull();
        r.SegmentColors.Should().BeNull();
        intents[Id("Spider L")].IsActive.Should().BeTrue();
    }

    [Fact]
    public void TheWashChase_stillSwitchesItsNonRunnersOff()
    {
        var profile = new MotionProfile
        {
            Name  = "chase",
            WashChoreography = new WashChoreographySettings { Fixtures = ["L1", "L2", "R1", "R2"], StepBeats = ChaseStepBeats.One, Size = 1 },
        };

        var intents = Run(new MotionEngine(), profile, Stage(), 0.05f, null, "L1", "L2", "R1", "R2");

        intents[Id("L1")].IsActive.Should().BeTrue();
        foreach (var name in new[] { "L2", "R1", "R2" })
        {
            intents[Id(name)].IsActive.Should().BeFalse(name);
            intents[Id(name)].Dimmer.Should().Be(0f, name);
        }
    }

    // ── Dark repositioning and the M0 hold ─────────────────────────────────

    [Fact]
    public void DarkRepositioning_isUnchanged_lensesBlackOnAnActiveFixture()
    {
        var engine = new MotionEngine(new Random(4));
        var profile = new MotionProfile
        {
            Name = "c",
            SpiderChoreography = new SpiderChoreographySettings
            {
                Timing = MotionTimingMode.Timer, StepSeconds = 1f, Families = [ChoreographyFamily.ArmToArm],
                DensityMin = 4, DensityMax = 4, RepositionProbability = 1f, StepSize = 0.005f,
                MoveProbability = 1f, HoldStepsMax = 0, MoveStepsMin = 2, MoveStepsMax = 2, LifetimeMin = 2, LifetimeMax = 2,
            },
        };

        for (int i = 0; i < 3; i++)
        {
            var intents = Run(engine, profile, Stage("Spider L", "Spider R"), 1f, null, "Spider L", "Spider R");

            engine.Choreography.Stage.Should().Be(ChoreographyStage.Reposition);
            intents[Id("Spider L")].IsActive.Should().BeTrue();
            intents[Id("Spider L")].SegmentColors.Should().OnlyContain(c => c.Equals(RgbColor.Black));
            intents[Id("Spider L")].SpiderMotion.Should().NotBeNull();
        }
    }

    [Fact]
    public void ASuppressedSpiderArm_isHeldByAForcedHandover_justLikeALitOne()
    {
        var engine  = new MotionEngine();
        var profile = Stepping(Suppress(names: "Spider L"));
        var stage   = Stage("Spider L");

        Run(engine, profile, stage, 0.01f, Beat(0.8f), "Spider L");
        Run(engine, profile, stage, 0.01f, Beat(0.05f), "Spider L");
        var held = Run(engine, profile, stage, 0.01f, Beat(0.5f), "Spider L")[Id("Spider L")].SpiderMotion!.Value;

        engine.FreezeSpiderMotion();

        for (int i = 0; i < 6; i++)
        {
            Run(engine, profile, stage, 0.01f, Beat(0.8f), "Spider L");
            var during = Run(engine, profile, stage, 0.01f, Beat(0.05f), "Spider L")[Id("Spider L")];

            during.SpiderMotion!.Value.Should().Be(held, "the arm holds through the handover whether or not it is lit");
            during.IsActive.Should().BeTrue();
            during.SegmentColors.Should().OnlyContain(c => c.Equals(RgbColor.Black));
        }
    }

    // ── Through the whole Show pipeline ────────────────────────────────────

    [Fact]
    public void ThroughShowService_aSuppressedSpiderReachesRigActive_andDark()
    {
        var rig = RigDefinition.CreateDefaultRig();
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage = new StageProfile
            {
                Name     = "spiders",
                Fixtures = new Dictionary<string, StageFixtureRules>
                {
                    ["Spider L"] = new() { Enabled = true, MinIntensity = 0.5f, MaxIntensity = 0.5f },
                    ["Spider R"] = new() { Enabled = true, MinIntensity = 0.5f, MaxIntensity = 0.5f },
                },
            },
            Motion     = Stepping(Suppress(names: "Spider L")),
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f },
        });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(new ShowContext { Now = t, Audio = null });
        t = t.AddSeconds(1);
        var intent = svc.Tick(new ShowContext { Now = t, Audio = null });

        var l = intent.Fixtures[rig.Fixtures.First(f => f.Name == "Spider L").Id];
        var r = intent.Fixtures[rig.Fixtures.First(f => f.Name == "Spider R").Id];
        l.IsActive.Should().BeTrue();
        l.Dimmer.Should().Be(0f);
        r.IsActive.Should().BeTrue();
        r.Dimmer.Should().BeGreaterThan(0f, "the unsuppressed Spider is lit");
    }
}
