namespace Aurora.Show.Tests;

/// <summary>
/// S3 — what an externally driven presence ramp does to the discontinuities <see cref="MotionSwitchTests"/> documents. MotionCue is not a
/// scheduler: here the test ramps presence itself, 1 → 0 over two seconds, swaps the profile while the gesture is invisible, then 0 → 1.
/// The same swap with no cue is measured in the same harness, so each case compares like with like.
/// </summary>
/// <remarks>
/// "Switch step" is the largest one-frame change, within the groups the case covers, between the last frame of the outgoing profile at
/// presence 0 and the first frame of the incoming one at presence 0 — the moment the swap actually happens. Groups are limited to what
/// the two profiles share a neutral state for: a Pixel Bar <i>Base</i> or a Spider scene is not a gesture and is not hidden by presence,
/// so a case whose two profiles differ there does not compare that group.
/// </remarks>
public sealed class MotionCueTransitionTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private const float Dt = 0.025f;
    private const int RampTicks = 80;      // two seconds

    [Flags] private enum Group { WashLevel = 1, WashColour = 2, Bar = 4 }

    private static StageProfile Stage() => new()
    {
        Name     = "all",
        Fixtures = Rig.Fixtures.ToDictionary(f => f.Name, _ => new StageFixtureRules { Enabled = true, MinIntensity = 0.3f, MaxIntensity = 1f }),
    };

    private static ColorPalette Palette => new() { Primary = new RgbColor(1f, 0f, 0f), Secondary = new RgbColor(0f, 0f, 1f), Accent = new RgbColor(0f, 1f, 0f) };

    private static Dictionary<Guid, FixtureIntent> Composed() => Rig.Fixtures.ToDictionary(
        f => f.Id,
        f => f.ProfileId == FixtureProfileStore.LaserProfileId || f.ProfileId == FixtureProfileStore.AtmosphereProfileId
            ? new FixtureIntent { IsActive = false }
            : new FixtureIntent { IsActive = true, Dimmer = 0.6f, Color = new RgbColor(0.5f, 0.5f, 0.5f) });

    private static float[] Frame(Dictionary<Guid, FixtureIntent> intents, Group groups)
    {
        var v = new List<float>();
        foreach (var f in Rig.Fixtures)
        {
            var i = intents[f.Id];
            if (f.ProfileId == FixtureProfileStore.WashProfileId)
            {
                if (groups.HasFlag(Group.WashLevel)) v.Add(i.IsActive ? i.Dimmer : 0f);
                if (groups.HasFlag(Group.WashColour)) { v.Add(i.Color.R); v.Add(i.Color.G); v.Add(i.Color.B); }
            }
            else if (f.ProfileId == FixtureProfileStore.PixelBarProfileId && groups.HasFlag(Group.Bar))
            {
                for (int z = 0; z < PixelBarPayload.PixelCount; z++)
                {
                    var c = i.SegmentColors is { } s ? (z < s.Count ? s[z] : RgbColor.Black) : i.Color;   // resolved, so appearing segments are not a "shape" jump
                    v.Add(c.R); v.Add(c.G); v.Add(c.B);
                }
            }
        }
        return [.. v];
    }

    private static float Step(float[] a, float[] b) => a.Zip(b, (x, y) => MathF.Abs(x - y)).DefaultIfEmpty(0f).Max();

    private sealed record Result(float Abrupt, float Switch, float RampMax, float LastRampStep);

    private static Result Run(MotionProfile from, MotionProfile to, Group groups, double warmup = 37.3)
    {
        var stage = Stage();
        float[] Tick(MotionEngine e, MotionProfile p, MotionCue cue)
        {
            var intents = Composed();
            e.Evolve(p, null, Dt, intents, Rig, Palette, stage, cue);
            return Frame(intents, groups);
        }

        // Abrupt: the S1 situation, in this harness.
        var abruptEngine = new MotionEngine(new Random(7));
        float[] last = [];
        for (int i = 0; i < (int)(warmup / Dt); i++) last = Tick(abruptEngine, from, MotionCue.Full);
        float abrupt = Step(last, Tick(abruptEngine, to, MotionCue.Full));

        // Ramped: out to nothing, swap while invisible, back in.
        var e = new MotionEngine(new Random(7));
        for (int i = 0; i < (int)(warmup / Dt); i++) last = Tick(e, from, MotionCue.Full);
        float rampMax = 0f, lastRamp = 0f;
        for (int i = 1; i <= RampTicks; i++)
        {
            var f = Tick(e, from, new MotionCue(1f - i / (float)RampTicks));
            lastRamp = Step(last, f); rampMax = MathF.Max(rampMax, lastRamp); last = f;
        }
        var swapped = Tick(e, to, new MotionCue(0f));
        float switchStep = Step(last, swapped); last = swapped;
        for (int i = 1; i <= RampTicks; i++)
        {
            var f = Tick(e, to, new MotionCue(i / (float)RampTicks));
            rampMax = MathF.Max(rampMax, Step(last, f)); last = f;
        }
        return new Result(abrupt, switchStep, rampMax, lastRamp);
    }

    private static void Smoother(Result r, string because)
    {
        r.Abrupt.Should().BeGreaterThan(0.05f, "the unramped swap is a visible jump in this case: " + because);
        r.Switch.Should().BeLessThan(0.02f, "both profiles are at their neutral state when the swap happens: " + because);
        r.Switch.Should().BeLessThan(r.Abrupt * 0.25f);
        r.LastRampStep.Should().BeLessThan(0.1f, "the end of the fade is gradual, not a cut");
    }

    // ── The representative transitions ───────────────────────────────────

    [Fact]
    public void AnimationToBase()
    {
        var animated = MotionProfiles.GroovePulse;
        var baseOnly = animated with { PixelBar = animated.PixelBar! with { Animation = null } };
        Smoother(Run(animated, baseOnly, Group.Bar), "an animation vanishing from over the same base");
    }

    [Fact]
    public void BaseToAnimation()
    {
        var animated = MotionProfiles.GroovePulse;
        var baseOnly = animated with { PixelBar = animated.PixelBar! with { Animation = null } };
        Smoother(Run(baseOnly, animated, Group.Bar), "an animation appearing over the same base");
    }

    [Fact]
    public void PathToBase()
    {
        var r = Run(MotionProfiles.CurtainWaveForward, MotionProfiles.AllOff, Group.WashLevel | Group.WashColour | Group.Bar);
        Smoother(r, "a path ending, which today returns Dark-suppressed washes to full level in one frame");
    }

    [Fact]
    public void BaseToPath()
    {
        var r = Run(MotionProfiles.AllOff, MotionProfiles.CurtainWaveForward, Group.WashLevel | Group.WashColour | Group.Bar);
        Smoother(r, "a path starting, which today snaps wash colour and brings in the bar at once");
    }

    [Fact]
    public void WashChoreographyToSteadyStage()
    {
        var chor = MotionProfiles.IslandsDrift;
        var steady = chor with { WashChoreography = null };
        Smoother(Run(chor, steady, Group.WashLevel | Group.WashColour), "washes released from a choreography");
    }

    [Fact]
    public void ModulationToUnmodulated()
    {
        var modulated = new MotionProfile
        {
            Name = "m",
            Modulation = [new IntensityModulation { Kind = ModulationKind.Oscillate, Depth = 0.6f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f }],
        };
        var r = Run(modulated, new MotionProfile { Name = "none" }, Group.WashLevel | Group.Bar);
        Smoother(r, "modulation switched off, which today pops the level by its depth");
    }

    [Fact]
    public void BetweenTwoDifferentProfiles_exitToNeutralThenEntry()
    {
        var r = Run(MotionProfiles.CurtainWaveForward, MotionProfiles.CurtainWaveRhythmic, Group.WashLevel | Group.WashColour | Group.Bar);
        Smoother(r, "one path replaced by another, which today steps the bar by a full channel");
    }

    // ── What presence cannot do ──────────────────────────────────────────

    [Fact]
    public void Limitation_aGesturesOwnSteps_arePresentUntilThePresenceIsLow()
    {
        // A stepped animation lays whole zones over the base at strength × presence, so at high presence its own steps are
        // as large as ever. Presence hides a gesture; it does not smooth the gesture's internal motion.
        var animated = MotionProfiles.GroovePulse;
        var baseOnly = animated with { PixelBar = animated.PixelBar! with { Animation = null } };
        var r = Run(animated, baseOnly, Group.Bar);
        r.RampMax.Should().BeGreaterThan(r.LastRampStep, "the ramp's worst step is the gesture stepping near full presence, not the fade");
    }

    [Fact]
    public void Limitation_aPathsOwnRoleColourSteps_survivePresenceUntilItIsLow()
    {
        // A wash can show only a whole palette role, so a path moving the colour along its gradient steps wash colour by half a channel
        // however the cue is set; the rhythmic path hops by design. Presence hides the gesture, it does not smooth what it does while visible.
        Run(MotionProfiles.CurtainWaveForward, MotionProfiles.AllOff, Group.WashLevel | Group.WashColour | Group.Bar)
            .RampMax.Should().BeGreaterThan(0.1f);
        Run(MotionProfiles.CurtainWaveForward, MotionProfiles.CurtainWaveRhythmic, Group.WashLevel | Group.WashColour | Group.Bar)
            .RampMax.Should().BeGreaterThan(0.5f);
    }

    [Fact]
    public void Limitation_spiderChangesAreNotCovered()
    {
        // Spiders ignore the cue entirely (covered in MotionCueTests); switching their profile is as abrupt as S1 documents.
        var stage = Stage();
        MotionEngine Prime(MotionCue cue)
        {
            var e = new MotionEngine(new Random(7));
            for (int i = 0; i < 400; i++) { var x = Composed(); e.Evolve(MotionProfiles.KineticBeams, null, Dt, x, Rig, Palette, stage, cue); }
            return e;
        }
        var spiders = Rig.Fixtures.Where(f => f.ProfileId == FixtureProfileStore.SpiderProfileId).ToList();
        float Tilt(Dictionary<Guid, FixtureIntent> x) => spiders.Sum(s => MathF.Abs(x[s.Id].SpiderMotion?.TiltA ?? 0f));

        var withCue = Prime(new MotionCue(0f)); var without = Prime(MotionCue.Full);
        var a = Composed(); withCue.Evolve(MotionProfiles.AllOff, null, Dt, a, Rig, Palette, stage, new MotionCue(0f));
        var b = Composed(); without.Evolve(MotionProfiles.AllOff, null, Dt, b, Rig, Palette, stage, MotionCue.Full);
        Tilt(a).Should().BeApproximately(Tilt(b), 1e-6f, "a zero cue does not soften a Spider profile change");
    }
}
