namespace Aurora.Show.Tests;

/// <summary>
/// S1 — characterisation of what happens at the instant the Motion profile in force changes (an operator override set or cleared;
/// a Vibe change that is not also a forced blend). These tests DESCRIBE the behaviour as it is, known discontinuities included;
/// they do not assert that it is right. When S3 (MotionCue) changes a switch for the better, the relevant assertion here is
/// expected to be edited deliberately, with the reason recorded in the commit.
/// </summary>
/// <remarks>
/// Method: <see cref="MotionEngine"/> alone, fed the same Stage-composed frame every tick (everything lit at 0.6, grey), no audio
/// (timer fallback), seeded. A profile runs for a warm-up, then the next profile replaces it between two <c>Evolve</c> calls.
/// "Step" is the largest change of an output between two consecutive 25 ms frames; the baseline step is the largest such change
/// in the second before the switch, so a switch step far above it is a visible jump, not ordinary motion.
/// </remarks>
public sealed class MotionSwitchTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private const float Dt = 0.025f;

    private static IEnumerable<FixtureInstance> Of(string profileId) => Rig.Fixtures.Where(f => f.ProfileId == profileId);

    private static StageProfile Stage() => new()
    {
        Name     = "all",
        Fixtures = Rig.Fixtures.ToDictionary(f => f.Name, _ => new StageFixtureRules { Enabled = true, MinIntensity = 0f, MaxIntensity = 1f }),
    };

    private static ColorPalette Palette => new() { Primary = new RgbColor(1f, 0f, 0f), Secondary = new RgbColor(0f, 0f, 1f), Accent = new RgbColor(0f, 1f, 0f) };

    private static Dictionary<Guid, FixtureIntent> Composed() => Rig.Fixtures.ToDictionary(
        f => f.Id,
        f => f.ProfileId == FixtureProfileStore.LaserProfileId || f.ProfileId == FixtureProfileStore.AtmosphereProfileId
            ? new FixtureIntent { IsActive = false }
            : new FixtureIntent { IsActive = true, Dimmer = 0.6f, Color = new RgbColor(0.5f, 0.5f, 0.5f) });

    /// <summary>One frame's outputs, grouped the way an observer would see a discontinuity.</summary>
    private sealed record Frame(float[] WashLevel, float[] WashColour, float[] Bar, float[] SpiderLens, float[] SpiderTilt)
    {
        internal static Frame Of(Dictionary<Guid, FixtureIntent> intents)
        {
            static IEnumerable<float> Rgb(RgbColor c) => [c.R, c.G, c.B];
            var washes  = MotionSwitchTests.Of(FixtureProfileStore.WashProfileId).Select(f => intents[f.Id]).ToList();
            var bar     = intents[MotionSwitchTests.Of(FixtureProfileStore.PixelBarProfileId).Single().Id];
            var spiders = MotionSwitchTests.Of(FixtureProfileStore.SpiderProfileId).Select(f => intents[f.Id]).ToList();
            return new Frame(
                [.. washes.Select(w => w.IsActive ? w.Dimmer : 0f)],
                [.. washes.SelectMany(w => Rgb(w.Color))],
                [.. (bar.SegmentColors ?? []).SelectMany(Rgb), bar.IsActive ? bar.Dimmer : 0f],
                [.. spiders.SelectMany(s => (s.SegmentColors ?? []).SelectMany(Rgb))],
                [.. spiders.SelectMany(s => s.SpiderMotion is { } m ? new[] { m.TiltA, m.TiltB } : new[] { 0f, 0f })]);
        }
    }

    private static float Step(float[] a, float[] b)
    {
        if (a.Length != b.Length) return float.PositiveInfinity;   // a shape change (e.g. segments appearing) is itself a discontinuity
        float max = 0f;
        for (int i = 0; i < a.Length; i++) max = MathF.Max(max, MathF.Abs(a[i] - b[i]));
        return max;
    }

    /// <summary>The result of one switch: the step at the switch and the largest step in the second before it, per output group.</summary>
    private sealed record Switch(
        float WashLevel, float WashLevelBase, float WashColour, float WashColourBase, float Bar, float BarBase,
        float SpiderLens, float SpiderLensBase, float SpiderTilt, float SpiderTiltBase);

    private static Switch Run(MotionProfile from, MotionProfile to, double warmupSeconds = 37.3, int seed = 7)
    {
        var engine = new MotionEngine(new Random(seed));
        var stage = Stage();
        var frames = new List<Frame>();

        int warm = (int)(warmupSeconds / Dt);
        for (int i = 0; i < warm; i++) { var f = Composed(); engine.Evolve(from, null, Dt, f, Rig, Palette, stage); frames.Add(Frame.Of(f)); }
        var after = Composed(); engine.Evolve(to, null, Dt, after, Rig, Palette, stage);
        var next = Frame.Of(after);

        int lead = (int)(1f / Dt);
        float Base(Func<Frame, float[]> pick)
        {
            float m = 0f;
            for (int i = frames.Count - lead; i < frames.Count; i++) m = MathF.Max(m, Step(pick(frames[i - 1]), pick(frames[i])));
            return m;
        }
        var last = frames[^1];
        return new Switch(
            Step(last.WashLevel, next.WashLevel), Base(x => x.WashLevel),
            Step(last.WashColour, next.WashColour), Base(x => x.WashColour),
            Step(last.Bar, next.Bar), Base(x => x.Bar),
            Step(last.SpiderLens, next.SpiderLens), Base(x => x.SpiderLens),
            Step(last.SpiderTilt, next.SpiderTilt), Base(x => x.SpiderTilt));
    }

    private const float Tol = 0.02f;

    private static void Pops(float step, float expected) => step.Should().BeApproximately(expected, Tol);

    /// <summary>The output changed shape in one frame: segment colours appeared or vanished, so the fixture jumped between "animated" and "Stage's solid colour".</summary>
    private static void ChangesShape(float step) => float.IsPositiveInfinity(step).Should().BeTrue("the output's shape changes in a single frame");

    // ── Pixel Bar animation ──────────────────────────────────────────────

    [Fact]
    public void PixelBar_animationToAnotherAnimation_isNoMoreAbruptThanTheStepsItAlreadyMakes()
    {
        var s = Run(MotionProfiles.DiscoSparkle, MotionProfiles.ExplosionBar);
        s.Bar.Should().BeLessThanOrEqualTo(s.BarBase + Tol, "both animations step whole zones, so the switch looks like another step");
    }

    [Fact]
    public void PixelBar_animationToNone_dropsStraightBackToStagesSolidColour_noFade()
    {
        ChangesShape(Run(MotionProfiles.DiscoSparkle, MotionProfiles.AllOff).Bar);
    }

    [Fact]
    public void PixelBar_noneToAnimation_appearsInOneFrame()
    {
        ChangesShape(Run(MotionProfiles.AllOff, MotionProfiles.DiscoSparkle).Bar);
    }

    [Fact]
    public void PixelBar_animationToBaseOnly_stepsByAFullChannelInOneFrame()
    {
        var s = Run(MotionProfiles.DiscoSparkle, MotionProfiles.GradientSpan);
        Pops(s.Bar, 1.0f);
    }

    // ── Path gestures ────────────────────────────────────────────────────

    [Fact]
    public void Path_gestureToAnotherGesture_leavesTheWashesAlone_butJumpsTheBar()
    {
        var s = Run(MotionProfiles.CurtainWaveForward, MotionProfiles.CurtainWaveRhythmic);
        Pops(s.WashLevel, 0f);
        Pops(s.WashColour, 0f);
        Pops(s.Bar, 1.0f);                         // against a calm baseline of ~0.03: a visible jump
        s.BarBase.Should().BeLessThan(0.1f);
    }

    [Fact]
    public void Path_forwardToPingPong_jumpsWashColourAndBar()
    {
        var s = Run(MotionProfiles.CurtainWaveForward, MotionProfiles.CurtainWavePingPong);
        Pops(s.WashLevel, 0.125f);
        Pops(s.WashColour, 0.5f);
        Pops(s.Bar, 1.0f);
    }

    [Fact]
    public void Path_enabled_snapsWashColourAndBringsTheBarInInOneFrame()
    {
        var s = Run(MotionProfiles.AllOff, MotionProfiles.CurtainWaveForward);
        Pops(s.WashColour, 0.5f);
        s.WashLevel.Should().BeLessThan(0.05f);
        ChangesShape(s.Bar);
    }

    [Fact]
    public void Path_disabled_restoresDarkenedWashesInOneFrame_theKnownDarkBackgroundCut()
    {
        var s = Run(MotionProfiles.CurtainWaveForward, MotionProfiles.AllOff);
        Pops(s.WashLevel, 0.6f);                   // the Dark background had suppressed them; they return at full composed level at once
        ChangesShape(s.Bar);
    }

    // ── Wash choreography ────────────────────────────────────────────────

    [Fact]
    public void WashChoreography_toAnotherChoreography_isAsAbruptAsItsOwnSteps()
    {
        var s = Run(MotionProfiles.GrooveWave, MotionProfiles.IslandsDrift);
        Pops(s.WashLevel, 0.6f);
        s.WashLevelBase.Should().BeApproximately(0.6f, Tol);
        s.WashColour.Should().BeLessThanOrEqualTo(s.WashColourBase + Tol);
    }

    [Fact]
    public void WashChoreography_removed_returnsTheWashesToStagesLevelInOneFrame()
    {
        var s = Run(MotionProfiles.GrooveWave, MotionProfiles.AllOff);
        Pops(s.WashLevel, 0.6f);
        Pops(s.WashColour, 0.5f);
    }

    [Fact]
    public void WashChoreography_added_takesTheWashesOverInOneFrame()
    {
        var s = Run(MotionProfiles.AllOff, MotionProfiles.GrooveWave);
        Pops(s.WashLevel, 0.6f);
        Pops(s.WashColour, 0.5f);
    }

    // ── Intensity modulation ─────────────────────────────────────────────

    [Fact]
    public void Modulation_depthChange_popsTheLevelByTheDifference()
    {
        var s = Run(MotionProfiles.Pulsation, MotionProfiles.PulsationGentle);
        Pops(s.WashLevel, 0.075f);
        Pops(s.Bar, 0.075f);
        s.WashLevelBase.Should().BeLessThan(0.01f, "with no audio the modulation holds a constant level, so any step is the switch");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Modulation_addedOrRemoved_popsTheLevelWithNoRamp(bool removed)
    {
        var s = removed ? Run(MotionProfiles.Pulsation, MotionProfiles.AllOff) : Run(MotionProfiles.AllOff, MotionProfiles.Pulsation);
        Pops(s.WashLevel, 0.25f);
        Pops(s.Bar, 0.25f);
    }

    // ── Spiders ──────────────────────────────────────────────────────────

    [Fact]
    public void SpiderChoreography_toNone_dropsTheLensColoursAtOnce_andHoldsTheArms()
    {
        var s = Run(MotionProfiles.SymphonyGenerative, MotionProfiles.AllOff);
        ChangesShape(s.SpiderLens);
        Pops(s.SpiderTilt, 0f);
    }

    [Fact]
    public void SpiderChoreography_noneTo_appearsAtOnce()
    {
        ChangesShape(Run(MotionProfiles.AllOff, MotionProfiles.SymphonyGenerative).SpiderLens);
    }

    [Fact]
    public void SpiderChoreography_toMovementProfile_jumpsLensColourAndMovesTheArmsFromTheirCurrentPosition()
    {
        var s = Run(MotionProfiles.SymphonyGenerative, MotionProfiles.KineticBeams);
        Pops(s.SpiderLens, 1.0f);
        Pops(s.SpiderTilt, 0.283f);
    }

    [Fact]
    public void SpiderMovement_toAnotherMovement_jumpsTheArmsAndLensesAtOnce()
    {
        var s = Run(MotionProfiles.FloatingSweep, MotionProfiles.KineticBeams);
        Pops(s.SpiderTilt, 0.297f);
        s.SpiderTiltBase.Should().BeLessThan(0.05f);
        Pops(s.SpiderLens, 1.0f);
    }

    [Fact]
    public void SpiderMovement_removedOrAdded_changesLensShapeAtOnce_andAddedArmsStartWithAStep()
    {
        ChangesShape(Run(MotionProfiles.KineticBeams, MotionProfiles.AllOff).SpiderLens);
        var added = Run(MotionProfiles.AllOff, MotionProfiles.KineticBeams);
        ChangesShape(added.SpiderLens);
        Pops(added.SpiderTilt, 0.099f);
    }
}
