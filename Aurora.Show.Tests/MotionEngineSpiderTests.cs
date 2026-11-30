namespace Aurora.Show.Tests;

/// <summary>
/// Covers Motion Engine 2.0's Spider movement/lens-animation scoping (Batch B), pattern/color/
/// intensity composition (Batch D), and timing (Batch E). <see cref="MotionEngine"/> is exercised
/// directly — it is internal, visible to this assembly via <c>InternalsVisibleTo</c> — rather than
/// through <see cref="ShowDirector"/>, so these tests do not depend on Stage/Color/Transition.
/// </summary>
public sealed class MotionEngineSpiderTests
{
    private static RigDefinition Rig => TestRigs.WithRetiredSpiderC();

    private static Guid SpiderL(RigDefinition rig) => rig.Fixtures.First(f => f.Name == "Spider L").Id;
    private static Guid SpiderR(RigDefinition rig) => rig.Fixtures.First(f => f.Name == "Spider R").Id;
    private static Guid SpiderC(RigDefinition rig) => rig.Fixtures.First(f => f.Name == "Spider C").Id;

    private static Dictionary<Guid, FixtureIntent> AllActive(RigDefinition rig) =>
        rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = true, Dimmer = 0.5f });

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    // ── Compatibility — the Sunset Vibes 5-8 regression-safety requirement ──

    [Fact]
    public void NoSpiderMovementConfigured_LeavesSpiderMotionNull()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();

        engine.Evolve(new MotionProfile { Name = "x" }, audio: null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion.Should().BeNull();
        intents[SpiderC(rig)].SpiderMotion.Should().BeNull();
    }

    [Fact]
    public void NoSpiderLensAnimationConfigured_LeavesStagesSegmentColorsUntouched()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var stageSegments = new RgbColor[] { RgbColor.White, RgbColor.White, RgbColor.White, RgbColor.White,
                                              RgbColor.Black, RgbColor.Black, RgbColor.Black, RgbColor.Black };
        intents[SpiderC(rig)] = intents[SpiderC(rig)] with { SegmentColors = stageSegments };

        var engine = new MotionEngine();
        engine.Evolve(new MotionProfile { Name = "x" }, audio: null, 0.1f, intents, rig, Palette);

        intents[SpiderC(rig)].SegmentColors.Should().Equal(stageSegments,
            "a scope with no SpiderLensAnimation entry must leave Stage's static SegmentColors exactly as planned");
    }

    // ── Scoping — Spider C independently configurable from SL/SR ──

    [Fact]
    public void FixedMovement_CurtainScope_AffectsSpiderCOnly()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = new MotionProfile
        {
            Name = "x",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Curtain] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = 0f, FixedTiltB = -0.1333f },
            },
        };

        new MotionEngine().Evolve(profile, audio: null, 0.1f, intents, rig, Palette);

        intents[SpiderC(rig)].SpiderMotion!.Value.TiltA.Should().Be(0f);
        intents[SpiderC(rig)].SpiderMotion!.Value.TiltB.Should().BeApproximately(-0.1333f, 0.0001f);
        intents[SpiderL(rig)].SpiderMotion.Should().BeNull("Spiders scope has no entry — SL must be untouched");
        intents[SpiderR(rig)].SpiderMotion.Should().BeNull("Spiders scope has no entry — SR must be untouched");
    }

    [Fact]
    public void SweepMovement_SpidersScope_AffectsSLAndSRNotCurtain()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = new MotionProfile
        {
            Name = "x",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new()
                {
                    Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, BaseAngle = 0f, SweepRange = 0.5f,
                },
            },
        };

        new MotionEngine().Evolve(profile, audio: null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion.Should().NotBeNull();
        intents[SpiderR(rig)].SpiderMotion.Should().NotBeNull();
        intents[SpiderC(rig)].SpiderMotion.Should().BeNull("Curtain scope has no entry — Spider C must be untouched");
    }

    [Fact]
    public void SweepMovement_ScopesAdvanceIndependently()
    {
        // Both scopes sweeping at the same speed from the same engine instance must not share one
        // phase clock — each scope owns its own, so giving Curtain a head start (via a prior tick
        // with only Curtain configured) must not show up on the Spiders scope's own first tick.
        var rig    = Rig;
        var engine = new MotionEngine();

        var curtainOnly = new MotionProfile
        {
            Name = "x",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Curtain] = new() { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, SweepRange = 1f },
            },
        };
        var bothScopes = new MotionProfile
        {
            Name = "x",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Curtain] = new() { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, SweepRange = 1f },
                [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, SweepRange = 1f },
            },
        };

        var warm = AllActive(rig);
        for (int i = 0; i < 20; i++) engine.Evolve(curtainOnly, null, 0.1f, warm, rig, Palette);
        float curtainTiltAfterWarm = warm[SpiderC(rig)].SpiderMotion!.Value.TiltA;

        var fresh = AllActive(rig);
        engine.Evolve(bothScopes, null, 0.1f, fresh, rig, Palette);
        float spidersTiltFirstTick = fresh[SpiderL(rig)].SpiderMotion!.Value.TiltA;

        spidersTiltFirstTick.Should().NotBe(curtainTiltAfterWarm,
            "the Spiders scope's own clock must start fresh, unaffected by how far the Curtain scope's clock had already advanced");
    }

    // ── Spider-arm freeze (M0 — forced-blend protection) ──

    [Fact]
    public void FreezeSpiderMotion_HoldsLastTarget_EvenWhenIncomingProfileDiffers()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var low     = FixedSpiders(0.2f);
        var high    = FixedSpiders(0.9f);

        engine.Evolve(low, null, 0.1f, intents, rig, Palette);
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(0.2f);

        engine.FreezeSpiderMotion();
        engine.Evolve(high, null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(0.2f,
            "frozen movement must hold the pre-freeze target, not the incoming profile's");
    }

    [Fact]
    public void FreezeSpiderMotion_HoldsLastTarget_EvenWhenIncomingProfileAuthorsNothing()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var moving  = FixedSpiders(0.4f);
        var none    = new MotionProfile { Name = "None" };

        engine.Evolve(moving, null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(none, null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(0.4f,
            "the hold must survive even when the incoming profile has no SpiderMovement entry for this scope at all");
    }

    [Fact]
    public void UnfreezeSpiderMotion_EasesTowardTheActiveProfile_ReachingItOnlyAfterTheReleaseWindow()
    {
        // Superseded by the M0 refinement: release no longer resumes instantly on the next tick —
        // it eases over ~0.4s (ReleaseEase_* tests below cover the mechanism in detail). This test
        // only pins the two end states: still mid-ease partway through, fully arrived once the
        // window has elapsed.
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var low     = FixedSpiders(0.2f);
        var high    = FixedSpiders(0.9f);

        engine.Evolve(low, null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(high, null, 0.1f, intents, rig, Palette); // held at 0.2 while frozen

        engine.UnfreezeSpiderMotion();
        engine.Evolve(high, null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().BeInRange(0.2f, 0.9f)
            .And.NotBe(0.9f, "one 0.1s tick into a ~0.4s release, the arm must still be easing, not already arrived");

        for (int i = 0; i < 10; i++) engine.Evolve(high, null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(0.9f,
            "once the release window has fully elapsed, movement must have arrived at the now-active profile's target");
    }

    [Fact]
    public void FreezeSpiderMotion_PreservesPerFixtureMirroredValues()
    {
        // Mirror gives Spider L and Spider R opposite tilt — the hold must be per-fixture, not one
        // shared value for the whole scope, or a frozen mirrored sweep would snap both arms to the
        // same angle.
        var rig       = Rig;
        var intents   = AllActive(rig);
        var engine    = new MotionEngine();
        var mirrored  = new MotionProfile
        {
            Name = "Mirrored",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new()
                {
                    Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast,
                    BaseAngle = 0f, SweepRange = 0.8f, Mirror = true,
                },
            },
        };

        engine.Evolve(mirrored, null, 0.1f, intents, rig, Palette);
        float leftBefore  = intents[SpiderL(rig)].SpiderMotion!.Value.TiltA;
        float rightBefore = intents[SpiderR(rig)].SpiderMotion!.Value.TiltA;
        leftBefore.Should().NotBe(rightBefore, "Mirror must give the two fixtures opposite tilt before the freeze is even tested");

        engine.FreezeSpiderMotion();
        for (int i = 0; i < 5; i++) engine.Evolve(mirrored, null, 0.1f, intents, rig, Palette);

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(leftBefore,
            "each fixture must hold its own last target, not a value shared across the scope");
        intents[SpiderR(rig)].SpiderMotion!.Value.TiltA.Should().Be(rightBefore);
    }

    // ── Release-ease (M0 refinement) — eases from the held position toward the continuously
    // re-evaluated incoming target over ~0.4s, rather than snapping on the release tick ──

    // SpeedToHz's own mapping (MotionEngine.cs) — duplicated here as the independent oracle these
    // tests check the engine's output against, not re-derived from the production code itself.
    private const float FastHz = 0.7f;

    [Fact]
    public void ReleaseEase_FixedToFixed_ContinuityAtStartAndEnd()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();

        engine.Evolve(FixedSpiders(0.2f), null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(FixedSpiders(0.8f), null, 0.1f, intents, rig, Palette); // held at 0.2

        // Beginning: the instant release starts, with a negligible tick, the arm must still read
        // (almost exactly) its held position — no snap on the release tick itself.
        engine.UnfreezeSpiderMotion();
        engine.Evolve(FixedSpiders(0.8f), null, 0.001f, intents, rig, Palette);
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().BeApproximately(0.2f, 0.01f,
            "at the very start of the release, the arm must still read essentially its held position");

        // Midpoint: exactly halfway through 0.4s, the arm must be exactly halfway between 0.2 and 0.8.
        engine.Evolve(FixedSpiders(0.8f), null, 0.1995f, intents, rig, Palette); // total elapsed ~0.2005s
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().BeApproximately(0.5f, 0.005f,
            "halfway through the release window, the arm must be exactly halfway between the held and incoming targets");

        // End: once the full 0.4s has elapsed, the arm must sit exactly at the incoming target —
        // no residual gap, no overshoot.
        engine.Evolve(FixedSpiders(0.8f), null, 0.2005f, intents, rig, Palette); // total elapsed ~0.4005s
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(0.8f,
            "once the release window has fully elapsed, the arm must sit exactly at the incoming Fixed target");
    }

    [Fact]
    public void ReleaseEase_FixedToSweep_ContinuouslyRetargetsTheLiveValue_NoResidualGapAtArrival()
    {
        const float baseAngle  = 0.1f;
        const float sweepRange = 0.9f;

        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var sweep = new MotionProfile
        {
            Name = "Wide",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new()
                {
                    Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast,
                    BaseAngle = baseAngle, SweepRange = sweepRange, Mirror = false,
                },
            },
        };

        // Fixed never touches the Spiders-scope sweep phase clock, so it starts this test at
        // exactly 0 the first time Sweep is evaluated below — a known, reproducible starting point.
        engine.Evolve(FixedSpiders(0.3f), null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(sweep, null, 0.1f, intents, rig, Palette); // held at 0.3; phase still untouched

        engine.UnfreezeSpiderMotion();
        engine.Evolve(sweep, null, 0.1f, intents, rig, Palette);
        engine.Evolve(sweep, null, 0.1f, intents, rig, Palette); // 0.2s elapsed -> t = 0.5

        float liveAt02s = LiveSweepTiltA(baseAngle, sweepRange, FastHz * 0.1f * 2);
        float expectedAt02s = 0.3f + (liveAt02s - 0.3f) * 0.5f;
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().BeApproximately(expectedAt02s, 0.001f,
            "midway through the release, the eased value must track that instant's live Sweep target, not a stale snapshot taken at release start");

        engine.Evolve(sweep, null, 0.1f, intents, rig, Palette);
        engine.Evolve(sweep, null, 0.1f, intents, rig, Palette); // 0.4s elapsed -> arrived

        float expectedAt04s = LiveSweepTiltA(baseAngle, sweepRange, FastHz * 0.1f * 4);
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().BeApproximately(expectedAt04s, 0.001f,
            "once the release window has fully elapsed, the arm must land exactly on the live Sweep target with no residual gap or second jump");
    }

    [Fact]
    public void ReleaseEase_SweepToFixed_ArrivesExactlyAtTheFixedTarget()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var sweep = new MotionProfile
        {
            Name = "Sweeping",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, BaseAngle = 0f, SweepRange = 0.6f },
            },
        };

        engine.Evolve(sweep, null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(FixedSpiders(-0.4f), null, 0.1f, intents, rig, Palette); // held at wherever Sweep left it

        engine.UnfreezeSpiderMotion();
        for (int i = 0; i < 5; i++) engine.Evolve(FixedSpiders(-0.4f), null, 0.1f, intents, rig, Palette); // 0.5s > 0.4s release

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(-0.4f,
            "once released into a Fixed target, the arm must arrive exactly at it — a stationary target makes the live value trivial to reach");
    }

    [Fact]
    public void ReleaseEase_SweepToSweep_DifferentRangeAndMirror_PerFixtureIndependence()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var mirroredNarrow = new MotionProfile
        {
            Name = "Narrow",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Slow, BaseAngle = 0f, SweepRange = 0.2f, Mirror = true },
            },
        };
        var pendulumWide = new MotionProfile
        {
            Name = "Wide",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Sweep, Speed = MotionSpeed.Fast, BaseAngle = 0.2f, SweepRange = 0.9f, Mirror = false },
            },
        };

        engine.Evolve(mirroredNarrow, null, 0.1f, intents, rig, Palette);
        float leftHeld  = intents[SpiderL(rig)].SpiderMotion!.Value.TiltA;
        float rightHeld = intents[SpiderR(rig)].SpiderMotion!.Value.TiltA;
        leftHeld.Should().NotBe(rightHeld, "Mirror must give the two fixtures opposite tilt before any freeze/release is involved");

        engine.FreezeSpiderMotion();
        engine.Evolve(pendulumWide, null, 0.1f, intents, rig, Palette); // both held at their own pre-freeze value

        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(leftHeld);
        intents[SpiderR(rig)].SpiderMotion!.Value.TiltA.Should().Be(rightHeld);

        engine.UnfreezeSpiderMotion();
        for (int i = 0; i < 5; i++) engine.Evolve(pendulumWide, null, 0.1f, intents, rig, Palette); // 0.5s > 0.4s release

        // Pendulum (Mirror = false): both arms converge onto the *same* live value once released,
        // even though they started the release at two different (mirrored) positions.
        float leftFinal  = intents[SpiderL(rig)].SpiderMotion!.Value.TiltA;
        float rightFinal = intents[SpiderR(rig)].SpiderMotion!.Value.TiltA;
        leftFinal.Should().BeApproximately(rightFinal, 0.0001f,
            "once fully released into a non-Mirror profile, both fixtures must converge onto the same live target, despite easing from two different held positions");
    }

    [Fact]
    public void ReleaseEase_MissingIncomingMovement_HoldsLastValidPositionThroughoutAndAfter()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var none    = new MotionProfile { Name = "None" };

        engine.Evolve(FixedSpiders(0.4f), null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(none, null, 0.1f, intents, rig, Palette); // held at 0.4

        engine.UnfreezeSpiderMotion();
        for (int i = 0; i < 6; i++)
        {
            engine.Evolve(none, null, 0.1f, intents, rig, Palette);
            intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(0.4f,
                "with nothing authored for this scope, the arm must hold its last valid commanded position throughout the release and indefinitely after — never reset to zero");
        }
    }

    [Fact]
    public void ReleaseEase_SpiderC_CommissionedFixedPosition_NeverDeviatesAcrossAVibeHandover()
    {
        // The real catalog's Curtain target — see MotionProfiles.cs's Curtain entries (every one
        // of them uses exactly this Fixed pose; Arm A damaged, must stay at 0, Arm B commissioned
        // at -6 degrees).
        var curtainRest = new MotionProfile
        {
            Name = "CurtainRest",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Curtain] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = 0f, FixedTiltB = -6f / 45f },
            },
        };

        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();

        engine.Evolve(curtainRest, null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(curtainRest, null, 0.1f, intents, rig, Palette); // held

        engine.UnfreezeSpiderMotion();
        for (int i = 0; i < 6; i++)
        {
            engine.Evolve(curtainRest, null, 0.1f, intents, rig, Palette);
            intents[SpiderC(rig)].SpiderMotion!.Value.TiltA.Should().Be(0f,
                "Arm A is damaged and must never move, including during a release ease");
            intents[SpiderC(rig)].SpiderMotion!.Value.TiltB.Should().BeApproximately(-6f / 45f, 0.0001f,
                "Arm B must stay exactly at its commissioned -6 degree rest position throughout and after the release");
        }
    }

    [Fact]
    public void ReleaseEase_RepeatedForcedBlendDuringActiveRelease_PausesAndResumesFromThePausedPosition()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var engine  = new MotionEngine();
        var a = FixedSpiders(0.0f);
        var b = FixedSpiders(1.0f);
        var c = FixedSpiders(-1.0f);

        engine.Evolve(a, null, 0.1f, intents, rig, Palette);
        engine.FreezeSpiderMotion();
        engine.Evolve(b, null, 0.1f, intents, rig, Palette); // held at 0.0

        // First release starts, heading toward 1.0, but is interrupted partway through.
        engine.UnfreezeSpiderMotion();
        engine.Evolve(b, null, 0.1f, intents, rig, Palette); // 0.1s into a 0.4s release -> t = 0.25 -> 0.25
        float pausedAt = intents[SpiderL(rig)].SpiderMotion!.Value.TiltA;
        pausedAt.Should().BeApproximately(0.25f, 0.01f, "sanity-check the interruption actually lands mid-ease, not at an endpoint");

        // A second forced blend arrives before the first release finished — it must re-hold
        // exactly at the paused position, not snap back to 0.0 or forward to 1.0.
        engine.FreezeSpiderMotion();
        engine.Evolve(c, null, 0.1f, intents, rig, Palette);
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(pausedAt,
            "re-freezing mid-release must hold exactly wherever the interrupted release had gotten to");

        for (int i = 0; i < 3; i++) engine.Evolve(c, null, 0.1f, intents, rig, Palette); // still frozen, still held
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(pausedAt,
            "the hold must survive for as long as the engine stays frozen, regardless of how many ticks pass");

        // Releasing now must ease from the paused position toward the newest target (-1.0), not
        // resume the original (b) release or jump straight to it.
        engine.UnfreezeSpiderMotion();
        engine.Evolve(c, null, 0.001f, intents, rig, Palette);
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().BeApproximately(pausedAt, 0.01f,
            "the second release must start from the paused position, not the original pre-interruption value");

        for (int i = 0; i < 5; i++) engine.Evolve(c, null, 0.1f, intents, rig, Palette); // > 0.4s
        intents[SpiderL(rig)].SpiderMotion!.Value.TiltA.Should().Be(-1.0f,
            "the second release must fully arrive at the newest target once its own release window elapses");
    }

    private static float LiveSweepTiltA(float baseAngle, float sweepRange, float phase)
    {
        float p    = phase % 1f;
        float swing = sweepRange * (1f - MathF.Abs(baseAngle));
        return baseAngle + swing * MathF.Sin(p * MathF.PI * 2f);
    }

    private static MotionProfile FixedSpiders(float tilt) => new()
    {
        Name = $"Fixed{tilt}",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = tilt, FixedTiltB = tilt },
        },
    };

    // ── Guard — never reactivate or color a fixture Stage/transition left inactive ──

    [Fact]
    public void FixedMovement_InactiveFixture_NeverReceivesSpiderMotion()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        intents[SpiderC(rig)] = intents[SpiderC(rig)] with { IsActive = false };

        var profile = new MotionProfile
        {
            Name = "x",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Curtain] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = 1f, FixedTiltB = 1f },
            },
        };

        new MotionEngine().Evolve(profile, null, 0.1f, intents, rig, Palette);

        intents[SpiderC(rig)].IsActive.Should().BeFalse();
        intents[SpiderC(rig)].SpiderMotion.Should().BeNull("an inactive fixture must never be given movement");
    }

    [Fact]
    public void LensAnimation_InactiveFixture_NeverReceivesSegmentColors()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        intents[SpiderC(rig)] = intents[SpiderC(rig)] with { IsActive = false };

        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff);
        new MotionEngine().Evolve(profile, null, 0.1f, intents, rig, Palette);

        intents[SpiderC(rig)].IsActive.Should().BeFalse();
        intents[SpiderC(rig)].SegmentColors.Should().BeNull("an inactive fixture must never be given a lens pattern");
    }

    // ── Color/intensity composition (Batch D) ──

    [Fact]
    public void LensAnimation_OnOffMode_EveryLensIsExactlyForegroundOrBackground()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 2);

        new MotionEngine().Evolve(profile, null, 0.1f, intents, rig, Palette);

        var segments = intents[SpiderC(rig)].SegmentColors!;
        segments.Should().HaveCount(8);
        segments.Should().AllSatisfy(c => (c == Palette.Primary || c == RgbColor.Black).Should().BeTrue(),
            "OnOff must threshold heat to exactly foreground or exactly background, never an in-between blend");
    }

    [Fact]
    public void LensAnimation_BackgroundOff_UnlitLensesAreExactlyBlack()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1);

        new MotionEngine().Evolve(profile, null, 0.1f, intents, rig, Palette);

        var segments = intents[SpiderC(rig)].SegmentColors!;
        segments.Count(c => c == RgbColor.Black).Should().Be(7, "Background = Off and a 1-wide runner lights exactly one lens");
        segments.Count(c => c == Palette.Primary).Should().Be(1);
    }

    [Fact]
    public void LensAnimation_FadeMode_ScalesForegroundTowardBlack_HueUnaffected()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.Fade, runnerSize: 3);

        new MotionEngine().Evolve(profile, null, 0.1f, intents, rig, Palette);

        var segments = intents[SpiderC(rig)].SegmentColors!;
        // Fade with Background = Off is Lerp(Black, Foreground, heat) == Foreground.Scale(heat) —
        // every partially-lit lens must stay on the Primary hue (R only, since Primary is pure red
        // here), never pick up Secondary/Accent or go achromatic.
        foreach (var c in segments.Where(c => c != RgbColor.Black))
        {
            c.G.Should().Be(0f);
            c.B.Should().Be(0f);
            c.R.Should().BeInRange(0f, 1f);
        }
    }

    [Fact]
    public void LensAnimation_NeverTouchesDimmer()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        float before = intents[SpiderC(rig)].Dimmer;
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.Fade);

        new MotionEngine().Evolve(profile, null, 0.1f, intents, rig, Palette);

        intents[SpiderC(rig)].Dimmer.Should().Be(before, "Stage's per-fixture Dimmer is authoritative; lens color must never touch it");
    }

    [Fact]
    public void Modulation_ComposesWithLensAnimation_ChangesDimmerOnly_ColorUnaffected()
    {
        var rig     = Rig;
        var intents = AllActive(rig);   // composed Dimmer 0.5 everywhere
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1) with
        {
            Modulation = [new IntensityModulation { Kind = ModulationKind.MusicReactive, FixtureNames = ["Spider C"], Depth = 1f }],
        };
        var stage = new StageProfile
        {
            Name     = "x",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Spider C"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.8f },
            },
        };
        var audio = new AudioSnapshot { Energy = new EnergyState { Overall = 1f } }; // peak energy -> top of the swing

        new MotionEngine().Evolve(profile, audio, 0.1f, intents, rig, Palette, stage);

        var segmentsBefore = intents[SpiderC(rig)].SegmentColors;
        intents[SpiderC(rig)].Dimmer.Should().BeApproximately(0.8f, 0.001f, "peak energy at full depth lifts the composed 0.5 by half the 0.2–0.8 band, to its top");
        intents[SpiderC(rig)].SegmentColors.Should().Equal(segmentsBefore, "modulation must never touch SegmentColors");
    }

    // ── Timing (Batch E) ──

    [Fact]
    public void TimerMode_AdvancesPhaseContinuously_WithoutAudio()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = new MotionProfile
        {
            Name = "x",
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Curtain] = new()
                {
                    Pattern = MotionPatternKind.Chase, RunnerSize = 1,
                    Foreground = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                    Background = SpiderLensColorSource.Off,
                    Intensity  = SpiderLensIntensityMode.OnOff,
                    Timing     = MotionTimingMode.Timer,
                    StepSeconds = 1f,
                },
            },
        };
        var engine = new MotionEngine();

        engine.Evolve(profile, null, 0.1f, intents, rig, Palette);
        var first = intents[SpiderC(rig)].SegmentColors!.ToArray();

        // Timer mode must not require audio or beat ticks to move at all — after enough elapsed
        // time on a 1-second-per-cycle pattern, the lit lens must have moved on. 23 ticks (not a
        // multiple of the 10-tick cycle period at this step size) avoids landing back on the same
        // phase by periodic coincidence.
        for (int i = 0; i < 23; i++) engine.Evolve(profile, null, 0.1f, intents, rig, Palette);
        var later = intents[SpiderC(rig)].SegmentColors!.ToArray();
        later.SequenceEqual(first).Should().BeFalse("after over 2 seconds of a 1-second-per-cycle Timer pattern, the lit lens must have moved");
    }

    [Fact]
    public void BeatMode_DoesNotStep_UntilAWrapIsDetected()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1);
        var engine  = new MotionEngine();

        // Phase held at a constant, non-zero value — no wrap, so no step should occur no matter
        // how many ticks pass.
        var audio = new AudioSnapshot
        {
            Rhythm = new RhythmState
            {
                Reliability = RhythmReliability.Stable,
                Bpm  = new BpmState { Bpm = 120f },
                Beat = new BeatState { Phase = 0.5f },
            },
        };

        engine.Evolve(profile, audio, 0.1f, intents, rig, Palette);
        var first = intents[SpiderC(rig)].SegmentColors!.ToArray();

        for (int i = 0; i < 10; i++) engine.Evolve(profile, audio, 0.1f, intents, rig, Palette);
        var later = intents[SpiderC(rig)].SegmentColors!.ToArray();

        later.Should().Equal(first, "no beat wrap was ever observed, so the pattern must not have stepped");
    }

    [Fact]
    public void BeatMode_Steps_OnPhaseWrap()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1);
        var engine  = new MotionEngine();

        var highPhase = new AudioSnapshot
        {
            Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Bpm = new BpmState { Bpm = 120f }, Beat = new BeatState { Phase = 0.9f } },
        };
        var wrappedLow = new AudioSnapshot
        {
            Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Bpm = new BpmState { Bpm = 120f }, Beat = new BeatState { Phase = 0.1f } },
        };

        engine.Evolve(profile, highPhase, 0.1f, intents, rig, Palette);
        var before = intents[SpiderC(rig)].SegmentColors!.ToArray();

        engine.Evolve(profile, wrappedLow, 0.1f, intents, rig, Palette); // phase 0.9 -> 0.1 is a wrap
        var after = intents[SpiderC(rig)].SegmentColors!.ToArray();

        after.Should().NotEqual(before, "a detected beat wrap must advance the pattern by one step");
    }

    [Fact]
    public void BarSyncMode_Steps_OnBarIndexAdvance()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = new MotionProfile
        {
            Name = "x",
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Curtain] = new()
                {
                    Pattern = MotionPatternKind.Chase, RunnerSize = 1,
                    Foreground = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                    Background = SpiderLensColorSource.Off,
                    Intensity  = SpiderLensIntensityMode.OnOff,
                    Timing     = MotionTimingMode.BarSync,
                    StepBars   = 1,
                },
            },
        };
        var engine = new MotionEngine();

        var bar0 = new AudioSnapshot { Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Beat = new BeatState { BarIndex = 0 } } };
        var bar1 = new AudioSnapshot { Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Beat = new BeatState { BarIndex = 1 } } };

        engine.Evolve(profile, bar0, 0.1f, intents, rig, Palette);
        var before = intents[SpiderC(rig)].SegmentColors!.ToArray();

        engine.Evolve(profile, bar0, 0.1f, intents, rig, Palette); // same bar — must not step again
        intents[SpiderC(rig)].SegmentColors!.ToArray().Should().Equal(before);

        engine.Evolve(profile, bar1, 0.1f, intents, rig, Palette); // next bar — must step
        intents[SpiderC(rig)].SegmentColors!.ToArray().Should().NotEqual(before);
    }

    [Fact]
    public void BeatMode_FallsBackToTimer_WhenReliabilityTooLow()
    {
        var rig     = Rig;
        var intents = AllActive(rig);
        var profile = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1);
        var engine  = new MotionEngine();

        // No audio at all (null) must still make progress via the fallback timer, exactly as
        // Wash chase's own AdvanceChaseStep already falls back without audio.
        engine.Evolve(profile, null, 0.1f, intents, rig, Palette);
        var first = intents[SpiderC(rig)].SegmentColors!.ToArray();

        for (int i = 0; i < 20; i++) engine.Evolve(profile, null, 0.1f, intents, rig, Palette);
        var later = intents[SpiderC(rig)].SegmentColors!.ToArray();

        later.SequenceEqual(first).Should().BeFalse("the fallback timer must advance the pattern even with no audio");
    }

    [Fact]
    public void Progression_Reverse_MovesOppositeDirectionFromForward()
    {
        var rig    = Rig;
        var engine1 = new MotionEngine();
        var engine2 = new MotionEngine();

        var forward = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1)
            with { SpiderLensAnimation = ScopedLens(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, 1, ProgressionMode.Forward) };
        var reverse = LensProfile(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, runnerSize: 1)
            with { SpiderLensAnimation = ScopedLens(FixtureGroup.Curtain, MotionPatternKind.Chase, SpiderLensIntensityMode.OnOff, 1, ProgressionMode.Reverse) };

        var intentsF = AllActive(rig);
        var intentsR = AllActive(rig);

        var audioHigh = new AudioSnapshot { Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Bpm = new BpmState { Bpm = 120f }, Beat = new BeatState { Phase = 0.9f } } };
        var audioWrap = new AudioSnapshot { Rhythm = new RhythmState { Reliability = RhythmReliability.Stable, Bpm = new BpmState { Bpm = 120f }, Beat = new BeatState { Phase = 0.1f } } };

        engine1.Evolve(forward, audioHigh, 0.1f, intentsF, rig, Palette);
        engine2.Evolve(reverse, audioHigh, 0.1f, intentsR, rig, Palette);

        engine1.Evolve(forward, audioWrap, 0.1f, intentsF, rig, Palette);
        engine2.Evolve(reverse, audioWrap, 0.1f, intentsR, rig, Palette);

        intentsF[SpiderC(rig)].SegmentColors!.ToArray()
            .Should().NotEqual(intentsR[SpiderC(rig)].SegmentColors!.ToArray(),
                "Forward and Reverse must step to different lenses after the same single wrap");
    }

    // ── Helpers ──

    private static MotionProfile LensProfile(
        string scope, MotionPatternKind pattern, SpiderLensIntensityMode intensity,
        int runnerSize = 1, ProgressionMode progression = ProgressionMode.Forward) => new()
    {
        Name = "x",
        SpiderLensAnimation = ScopedLens(scope, pattern, intensity, runnerSize, progression),
    };

    private static Dictionary<string, SpiderLensAnimationSettings> ScopedLens(
        string scope, MotionPatternKind pattern, SpiderLensIntensityMode intensity, int runnerSize, ProgressionMode progression) => new()
    {
        [scope] = new SpiderLensAnimationSettings
        {
            Pattern     = pattern,
            Progression = progression,
            RunnerSize  = runnerSize,
            Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
            Background  = SpiderLensColorSource.Off,
            Intensity   = intensity,
            Timing      = MotionTimingMode.Beat,
            StepBeats   = ChaseStepBeats.One,
        },
    };
}
