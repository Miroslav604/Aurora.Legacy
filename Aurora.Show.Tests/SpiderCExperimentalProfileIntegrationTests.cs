namespace Aurora.Show.Tests;

/// <summary>
/// End-to-end trace for Motion Engine 2.0 Batch F: Color -> Stage -> Transition -> Motion ->
/// Effects (Aurora.Show), then Rig (Aurora.Rig), for the experimental Spider C curtain-animation
/// profile (<see cref="MotionProfiles.ExperimentalSpiderCCurtainAnimation"/>). The final leg to
/// raw DMX bytes is Aurora.Dmx's own concern — this project has no reference to Aurora.Dmx, and
/// nothing in Batches A-F changed <c>SpiderDmxMapper</c>, so that leg is covered unchanged by
/// Aurora.Dmx.Tests/SpiderDmxMapperTests.cs.
/// </summary>
public sealed class SpiderCExperimentalProfileIntegrationTests
{
    private static ShowContext Ctx(DateTimeOffset now) => new() { Now = now };

    [Fact]
    public void ExperimentalProfile_SpiderCAnimates_SLSRUntouched_WLWRFollowStage()
    {
        var rigDef = TestRigs.WithRetiredSpiderC();
        var show   = ShowService.Create(rigDef);
        var rigSvc = RigService.CreateDefault(rigDef);

        show.SetVibe(SunsetVibes.Default); // "ColorFlow" — establishes Color/Transition/Effects
        show.SetProfileOverrides(new ProfileOverrides
        {
            // Per-fixture now: WL/WR + Spider C enabled directly; Spider L/R simply absent from
            // the dictionary, so they stay dark — no group concept involved at all.
            Stage = new StageProfile
            {
                Name     = "BackdropAndCurtain",
                Fixtures = new Dictionary<string, StageFixtureRules>
                {
                    ["WL"]       = new() { Enabled = true, MinIntensity = 0.20f, MaxIntensity = 0.25f, ColorWeights = new ColorWeights { Primary = 1f } },
                    ["WR"]       = new() { Enabled = true, MinIntensity = 0.20f, MaxIntensity = 0.25f, ColorWeights = new ColorWeights { Primary = 1f } },
                    ["Spider C"] = new() { Enabled = true, MinIntensity = 1f,    MaxIntensity = 1f,    ColorWeights = new ColorWeights { Primary = 1f } },
                },
            },
            Motion = MotionProfiles.ExperimentalSpiderCCurtainAnimation,
        });

        var t = DateTimeOffset.UtcNow;
        RigIntent intent = default!;
        for (int i = 0; i < 40; i++) { t = t.AddMilliseconds(100); intent = show.Tick(Ctx(t)); }

        var frame = rigSvc.Render(intent);

        Guid IdOf(string name) => rigDef.Fixtures.First(f => f.Name == name).Id;
        FixtureFrame FrameOf(string name) => frame.FixtureFrames.First(f => f.FixtureId == IdOf(name));

        // Spider C: fixed, non-oscillating tilt at the intended resting position — Arm A 0 deg,
        // Arm B -6 deg, both relative to the hardware's 105 deg physical centre
        // (SpiderMotionIntent: tilt = degrees / 45, since -1..1 spans the LM80's 60-150 deg range).
        var spiderC = FrameOf("Spider C").Payload.Should().BeOfType<SpiderPayload>().Subject;
        spiderC.TiltA.Should().Be(0f, "Arm A must sit at 0 deg relative to center");
        spiderC.TiltB.Should().BeApproximately(-6f / 45f, 0.001f, "Arm B must sit at -6 deg relative to center");

        // The lens chase must actually have reached Rig — not all 8 lenses can be identical,
        // or the pattern never left Stage's uniform starting assignment.
        var lenses = new[]
        {
            spiderC.Lenses.A1, spiderC.Lenses.A2, spiderC.Lenses.A3, spiderC.Lenses.A4,
            spiderC.Lenses.B1, spiderC.Lenses.B2, spiderC.Lenses.B3, spiderC.Lenses.B4,
        };
        lenses.Distinct().Should().HaveCountGreaterThan(1, "the Chase pattern must vary lens color across the 8-lens layout");

        // Each lens is a valid continuous RGBW conversion: the neutral part went to White, so at least
        // one of R/G/B is left at zero (emitters may mix, e.g. yellow = R + G).
        foreach (var lens in lenses)
            Math.Min(lens.R, Math.Min(lens.G, lens.B)).Should().Be(0f, "white extraction leaves at least one RGB emitter off");

        // SL/SR: this Motion profile authors nothing for the Spiders scope, and the overridden
        // Stage profile leaves the Spiders group disabled — both facts combine to leave them dark.
        FrameOf("Spider L").Payload.Should().BeNull("no Stage activation and no Motion for the Spiders scope");
        FrameOf("Spider R").Payload.Should().BeNull();

        // WL/WR: untouched by this Motion profile, lit per the overridden Stage profile alone.
        var wl = FrameOf("WL");
        wl.Payload.Should().NotBeNull();
        wl.Dimmer.Should().BeInRange(0.20f, 0.25f, "BackdropAndCurtainUniform bands WL/WR at 20-25%");
    }

    [Fact]
    public void ExperimentalProfile_IsNotReferencedByAnySunsetVibe()
    {
        // Batch F requires no catalog Vibe to use the experimental profile.
        SunsetVibes.All.Select(v => v.Motion.Name)
            .Should().NotContain(MotionProfiles.ExperimentalSpiderCCurtainAnimation.Name);
    }
}
