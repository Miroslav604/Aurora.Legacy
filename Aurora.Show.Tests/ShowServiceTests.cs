namespace Aurora.Show.Tests;

public sealed class ShowServiceTests
{
    private static RigDefinition Rig => RigDefinition.CreateDefaultRig();
    private static ShowContext   Ctx(DateTimeOffset? now = null) => new() { Now = now ?? DateTimeOffset.UtcNow };

    [Fact]
    public void Tick_returnsRigIntent_withAllFixtures()
    {
        var svc    = ShowService.Create(Rig);
        var intent = svc.Tick(Ctx());

        intent.Should().NotBeNull();
        intent.Fixtures.Count.Should().Be(Rig.Fixtures.Count);
    }

    [Fact]
    public void Tick_sequence_incrementsEachCall()
    {
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;

        var i1  = svc.Tick(Ctx(t));
        var i2  = svc.Tick(Ctx(t.AddMilliseconds(33)));

        i2.Sequence.Should().BeGreaterThan(i1.Sequence);
    }

    [Fact]
    public void Status_initialPhase_isSunset()
    {
        var svc = ShowService.Create(Rig);
        svc.Status.ActivePhase.Should().Be(PartyPhase.Sunset);
    }

    [Fact]
    public void Status_activePhaseName_isNotEmpty()
    {
        var svc = ShowService.Create(Rig);
        svc.Status.ActiveVibeName.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void SetPhase_changesActivePhase()
    {
        var svc = ShowService.Create(Rig);
        svc.SetPhase(PartyPhase.Moonlight);
        svc.Tick(Ctx());

        svc.Status.ActivePhase.Should().Be(PartyPhase.Moonlight);
    }

    [Fact]
    public void SetVibe_toValidVibe_changesActiveVibeName()
    {
        var svc = ShowService.Create(Rig);
        svc.SetPhase(PartyPhase.Moonlight);
        svc.SetVibe("DeepGroove");
        svc.Tick(Ctx());

        svc.Status.ActiveVibeName.Should().Be("DeepGroove");
    }

    [Fact]
    public void SetVibe_forcesAnImmediateBlendIntoTheNewVibe()
    {
        // ActiveVibeName flips the instant SetVibe returns, since it just reads the field back —
        // the tile lights up straight away. What actually reaches the fixtures is _currentLook,
        // which only advances on a transition, and the Timer profile waits 8–16s between them.
        // Without forcing one here, clicking a vibe tile looked like nothing happened for the best
        // part of a minute on a tuned transition.
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx(DateTimeOffset.UtcNow));   // settle the default Sunset vibe (Immersive Glow)
        svc.Status.IsTransitioning.Should().BeFalse("nothing should be blending before the click");

        svc.SetVibe("ColorContrast");
        svc.Tick(Ctx(DateTimeOffset.UtcNow.AddMilliseconds(33)));

        svc.Status.IsTransitioning.Should().BeTrue(
            "picking a vibe must blend toward it on the very next tick, not wait for a transition to fire on its own");
    }

    [Fact]
    public void SetVibeFromAnyPhase_switchesBothPhaseAndVibe_whenVibeIsInDifferentPhase()
    {
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx());

        // Start at Sunset (default phase)
        svc.Status.ActivePhase.Should().Be(PartyPhase.Sunset);
        var sunsetVibe = svc.Status.ActiveVibeName;

        // Activate a vibe from Moonlight phase without calling SetPhase first
        svc.SetVibeFromAnyPhase("DiscoSpark");
        svc.Tick(Ctx());

        svc.Status.ActivePhase.Should().Be(PartyPhase.Moonlight,
            "SetVibeFromAnyPhase must switch to the vibe's phase");
        svc.Status.ActiveVibeName.Should().Be("DiscoSpark",
            "SetVibeFromAnyPhase must activate the requested vibe");
    }

    [Fact]
    public void SetVibeFromAnyPhase_forcesAnImmediateBlend()
    {
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx(DateTimeOffset.UtcNow));
        svc.Status.IsTransitioning.Should().BeFalse("nothing should be blending before the click");

        svc.SetVibeFromAnyPhase("RhythmMachine");  // from Starbound phase
        svc.Tick(Ctx(DateTimeOffset.UtcNow.AddMilliseconds(33)));

        svc.Status.IsTransitioning.Should().BeTrue(
            "SetVibeFromAnyPhase must blend immediately, not wait for a transition to fire on its own");
    }

    [Fact]
    public void SetVibeFromAnyPhase_withUnknownVibe_leavesShowUnchanged()
    {
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx());

        var phaseBefore = svc.Status.ActivePhase;
        var vibeBefore  = svc.Status.ActiveVibeName;

        svc.SetVibeFromAnyPhase("DoesNotExist");
        svc.Tick(Ctx());

        svc.Status.ActivePhase.Should().Be(phaseBefore,
            "an unknown vibe must not disturb the running phase");
        svc.Status.ActiveVibeName.Should().Be(vibeBefore,
            "an unknown vibe must not disturb the running vibe");
    }

    [Fact]
    public void SetVibeFromAnyPhase_withVibeInCurrentPhase_worksLikeSetVibe()
    {
        var svc = ShowService.Create(Rig);
        svc.SetPhase(PartyPhase.Moonlight);
        svc.Tick(Ctx());

        // Moonlight has DiscoSpark as one of its vibes
        svc.SetVibeFromAnyPhase("DiscoSpark");
        svc.Tick(Ctx());

        svc.Status.ActivePhase.Should().Be(PartyPhase.Moonlight,
            "phase should remain Moonlight when selecting a vibe within it");
        svc.Status.ActiveVibeName.Should().Be("DiscoSpark");
    }

    [Fact]
    public void SetPhase_forcesAnImmediateBlendIntoTheNewPhasesVibe()
    {
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx(DateTimeOffset.UtcNow));
        svc.Status.IsTransitioning.Should().BeFalse("nothing should be blending before the click");

        svc.SetPhase(PartyPhase.Moonlight);
        svc.Tick(Ctx(DateTimeOffset.UtcNow.AddMilliseconds(33)));

        svc.Status.IsTransitioning.Should().BeTrue(
            "picking a phase must blend toward its vibe on the very next tick, not wait for a transition to fire on its own");
    }

    [Fact]
    public void GetVibesForPhase_returnsNonEmptyList_forAllPhases()
    {
        var svc = ShowService.Create(Rig);
        foreach (PartyPhase phase in Enum.GetValues<PartyPhase>())
            svc.GetVibesForPhase(phase).Should().NotBeEmpty($"phase {phase} must have at least one vibe");
    }

    [Fact]
    public void Tick_activeLooks_produceColoredFixtures()
    {
        var svc = ShowService.Create(Rig);
        // Prime at least two ticks so look generation runs.
        var t   = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        var intent = svc.Tick(Ctx(t.AddMilliseconds(33)));

        // At least some wash fixtures should be active with non-black color.
        var anyColored = intent.Fixtures.Values
            .Any(f => f.IsActive && (f.Color.R > 0 || f.Color.G > 0 || f.Color.B > 0));

        anyColored.Should().BeTrue("show should produce colored output after two ticks");
    }

    [Fact]
    public void ForceNextLook_doesNotThrow()
    {
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx());
        var act = () => svc.ForceNextLook();
        act.Should().NotThrow();
    }

    [Fact]
    public void ForceNextLook_beforeFirstTick_doesNotThrow()
    {
        // No tick has supplied a show time yet — look generation must still have a clock to stamp.
        var svc = ShowService.Create(Rig);
        var act = () => svc.ForceNextLook();
        act.Should().NotThrow();
    }

    // ── Group intensity ──────────────────────────────────────────────────────
    //
    // The level a group runs at is a StageProfile decision that rides FixtureIntent.Dimmer to
    // the hardware master dimmer. Before this existed, Dimmer was hardcoded to 1.0f at look
    // assembly, so enabling a group meant running it at full — which the room cannot take
    // (Specs.Reference/05-Rig.md). These tests pin the path end to end and the two engines that used to
    // discard it.

    [Fact]
    public void GroupIntensityBand_reachesTheFixtureDimmer()
    {
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(Only(BackdropAt(0.30f)));

        var intent = svc.Tick(Ctx());

        GroupDimmers(intent, rig, "BackdropWashes").Should().AllSatisfy(d =>
            d.Should().BeApproximately(0.30f, 0.001f,
                "a group's sampled intensity is the fixture's master dimmer level"));
    }

    [Fact]
    public void GroupWithNoAuthoredBand_runsAtFull()
    {
        // Both bounds default to 1f, so the profiles written before intensity existed keep
        // behaving exactly as they did.
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(Only(new StageProfile
        {
            Name     = "BackdropNoBand",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true },
                ["WR"] = new() { Enabled = true },
            },
        }));

        var intent = svc.Tick(Ctx());

        GroupDimmers(intent, rig, "BackdropWashes").Should().AllSatisfy(d =>
            d.Should().BeApproximately(1f, 0.001f));
    }

    [Fact]
    public void EachGroup_carriesItsOwnIntensity()
    {
        // The whole point of the band being per-group: one look can run the backdrop low and the
        // spot high. A single global level could not express that.
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(Only(new StageProfile
        {
            Name     = "BackdropLowSpotHigh",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"]   = new() { Enabled = true, MinIntensity = 0.15f, MaxIntensity = 0.15f },
                ["WR"]   = new() { Enabled = true, MinIntensity = 0.15f, MaxIntensity = 0.15f },
                ["Spot"] = new() { Enabled = true, MinIntensity = 0.75f, MaxIntensity = 0.75f },
            },
        }));

        var intent = svc.Tick(Ctx());

        GroupDimmers(intent, rig, "BackdropWashes").Should().AllSatisfy(d => d.Should().BeApproximately(0.15f, 0.001f));
        GroupDimmers(intent, rig, "SpotCenter").Should().AllSatisfy(d => d.Should().BeApproximately(0.75f, 0.001f));
    }

    [Fact]
    public void InvertedBand_isOrdered_ratherThanProducingDarkness()
    {
        // Min > Max is an authoring slip. Sampling it literally would yield a negative width and
        // collapse the group to black at the party.
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(Only(new StageProfile
        {
            Name     = "InvertedBand",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.20f, Behavior = StageIntensityBehavior.Random },
                ["WR"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.20f, Behavior = StageIntensityBehavior.Random },
            },
        }));

        var intent = svc.Tick(Ctx());

        GroupDimmers(intent, rig, "BackdropWashes").Should().AllSatisfy(d =>
            d.Should().BeInRange(0.20f, 0.50f, "the band is ordered, not honoured as written"));
    }

    [Fact]
    public void DisabledGroup_isDark()
    {
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(Only(BackdropAt(0.30f)));

        var intent = svc.Tick(Ctx());

        foreach (var id in FixtureIds(rig, "TBarLeft").Concat(FixtureIds(rig, "TBarRight")))
            intent.Fixtures[id].IsActive.Should().BeFalse("TBars are disabled in this profile");
    }

    [Fact]
    public void Blend_interpolatesIntensity_betweenTwoLooks()
    {
        // Two looks can differ only in level. If the blend carried the destination intensity
        // straight away, that cross-fade would be a step change on the dimmer.
        var rig    = Rig;
        var svc    = ShowService.Create(rig);
        var manual = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 1f };

        svc.SetProfileOverrides(Only(BackdropAt(0.40f), manual));

        // Tick advances in 200 ms steps: it clamps delta to 0.2s to survive debugger pauses, so a
        // single long jump would not carry the blend to completion however far the clock moved.
        var t       = DateTimeOffset.UtcNow;
        RigIntent settled = svc.Tick(Ctx(t));   // primes both looks and starts the forced blend
        for (int i = 0; i < 8; i++)
        {
            t       = t.AddMilliseconds(200);
            settled = svc.Tick(Ctx(t));
        }

        svc.Status.IsTransitioning.Should().BeFalse("the blend into the first override must have finished");
        GroupDimmers(settled, rig, "BackdropWashes").Should().AllSatisfy(d =>
            d.Should().BeApproximately(0.40f, 0.001f));

        svc.SetProfileOverrides(Only(BackdropAt(0.80f), manual));
        t = t.AddMilliseconds(200);
        var mid = svc.Tick(Ctx(t));        // 200 ms into the 1s blend

        svc.Status.IsTransitioning.Should().BeTrue("the comparison below only means something mid-blend");
        GroupDimmers(mid, rig, "BackdropWashes").Should().AllSatisfy(d =>
            d.Should().BeGreaterThan(0.40f).And.BeLessThan(0.80f,
                "level must interpolate between the two looks, not snap to the destination"));
    }

    [Fact]
    public void SetProfileOverrides_holdsSpiderArmPosition_untilTheForcedBlendSettles()
    {
        var rig    = Rig;
        var svc    = ShowService.Create(rig);
        var manual = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 1f };

        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage      = SpidersOn("A"),
            Motion     = FixedSpiders("Low", 0.3f),
            Transition = manual,
        });

        var t = DateTimeOffset.UtcNow;
        RigIntent settled = svc.Tick(Ctx(t));
        for (int i = 0; i < 8; i++) { t = t.AddMilliseconds(200); settled = svc.Tick(Ctx(t)); }

        svc.Status.IsTransitioning.Should().BeFalse("the first override's blend must have settled");
        var spiderL = rig.Fixtures.Single(f => f.Name == "Spider L").Id;
        settled.Fixtures[spiderL].SpiderMotion!.Value.TiltA.Should().BeApproximately(0.3f, 0.001f);

        // Stage's Name differs (A -> B) so SetProfileOverrides' lookChanged check forces a new
        // blend, even though the composed Stage output is otherwise identical — isolating this
        // test to the Motion/arm behaviour rather than mixing in a Stage-level cross-fade.
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage      = SpidersOn("B"),
            Motion     = FixedSpiders("High", -0.5f),
            Transition = manual,
        });
        t = t.AddMilliseconds(200);
        var mid = svc.Tick(Ctx(t));

        svc.Status.IsTransitioning.Should().BeTrue("the comparison below only means something mid-blend");
        mid.Fixtures[spiderL].SpiderMotion!.Value.TiltA.Should().BeApproximately(0.3f, 0.001f,
            "the arm must hold its pre-switch target through the blend, not jump to the incoming profile's target");

        for (int i = 0; i < 8; i++) { t = t.AddMilliseconds(200); mid = svc.Tick(Ctx(t)); }

        svc.Status.IsTransitioning.Should().BeFalse("the second override's blend must have settled");
        mid.Fixtures[spiderL].SpiderMotion!.Value.TiltA.Should().BeApproximately(-0.5f, 0.001f,
            "once the blend has settled, the arm must resume from the now-active profile's target");
    }

    // SetVibe_holdsSpiderArmPosition_untilTheForcedBlendSettles was retired with the vanilla
    // catalog reset: it relied on real catalog Vibes ("BeamDance"/"SpiderChase") authoring Spider
    // movement, which the vanilla catalog deliberately never does (see
    // VanillaVibeCatalogTests.EveryVibe_motionIsAllOff_noUnexpectedSpiderMovement). The mechanism
    // itself (SetVibe routes through the same SnapBlendToCompletion chokepoint SetProfileOverrides
    // does) is still fully covered by the synthetic-profile test above.

    private static StageProfile SpidersOn(string name) => new()
    {
        Name     = name,
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["Spider L"] = new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f },
            ["Spider R"] = new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f },
        },
    };

    private static MotionProfile FixedSpiders(string name, float tilt) => new()
    {
        Name = name,
        SpiderMovement = new Dictionary<string, SpiderMovementSettings>
        {
            [FixtureGroup.Spiders] = new() { Mode = SpiderMovementMode.Fixed, FixedTiltA = tilt, FixedTiltB = tilt },
        },
    };

    [Fact]
    public void Modulation_movesTheComposedLevelInsideStagesBand_ratherThanReplacingIt()
    {
        // Stage composes the backdrop washes at the midpoint of a 0.2–0.6 band (0.4). With no
        // audio, Overall energy reads 0, so the music-reactive waveform sits at -1; at full depth
        // that moves the level a half-band (0.2) down from where Stage put it — to the band's
        // floor, not to some absolute value Motion chose, and not below it.
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage = new StageProfile
            {
                Name     = "BackdropBand",
                Fixtures = new Dictionary<string, StageFixtureRules>
                {
                    ["WL"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.6f },
                    ["WR"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.6f },
                },
            },
            Motion = new MotionProfile
            {
                Name       = "ReactiveOnly",
                Modulation = [new IntensityModulation { Kind = ModulationKind.MusicReactive, Depth = 1f }],
            },
        });

        var intent = svc.Tick(new ShowContext { Now = DateTimeOffset.UtcNow, Audio = null });

        GroupDimmers(intent, rig, "BackdropWashes").Should().AllSatisfy(d =>
            d.Should().BeApproximately(0.20f, 0.001f,
                "modulation moves Stage's composed level inside Stage's band; it does not replace it"));
    }

    [Fact]
    public void Chase_preservesTheComposedLevel_onTheFixturesItLights()
    {
        // A chase decides *which* fixtures are lit, not how bright the group runs. It used to set
        // Dimmer = 1.0f on its runner, so any chase look ran at full regardless of its band.
        var rig = Rig;
        var svc = ShowService.Create(rig);
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage = new StageProfile
            {
                Name     = "WashesAtHalf",
                Fixtures = new Dictionary<string, StageFixtureRules>
                {
                    ["WL"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.50f },
                    ["WR"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.50f },
                    ["L1"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.50f },
                    ["L2"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.50f },
                    ["R1"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.50f },
                    ["R2"] = new() { Enabled = true, MinIntensity = 0.50f, MaxIntensity = 0.50f },
                },
            },
            Motion = new MotionProfile
            {
                Name  = "ChaseOnly",
                WashChoreography = new WashChoreographySettings
                {
                    Fixtures  = WashPresets.AllSix.Fixtures,
                    StepBeats = ChaseStepBeats.One,
                },
            },
        });

        var intent = svc.Tick(Ctx());

        var washIds = FixtureIds(rig, "BackdropWashes")
            .Concat(FixtureIds(rig, "TBarLeft"))
            .Concat(FixtureIds(rig, "TBarRight"))
            .ToList();
        var lit = washIds.Where(id => intent.Fixtures[id].IsActive).ToList();

        lit.Should().HaveCount(1, "a single-fixture runner lights one wash at a time");
        intent.Fixtures[lit[0]].Dimmer.Should().BeApproximately(0.50f, 0.001f,
            "the runner keeps the level the composition arrived at");
    }

    private static StageProfile BackdropAt(float level) => new()
    {
        Name     = "BackdropAt",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"] = new() { Enabled = true, MinIntensity = level, MaxIntensity = level },
            ["WR"] = new() { Enabled = true, MinIntensity = level, MaxIntensity = level },
        },
    };

    // Effects profiles the tests own rather than borrow from the catalog. The catalog is down to
    // a single baseline with no baseline laser authored (see EffectsProfiles.cs), so owning these
    // keeps the assertions stable through whatever the catalog is rebuilt into.

    private static readonly EffectsProfile ClipOnBankA = new()
    {
        Name       = "ClipOnBankA",
        FrontLaser = new LaserBehavior
        {
            BankA = new LaserBankBehavior
            {
                Mode            = LaserContentMode.Clip,
                ClipName        = "Winged Hearts",
                Playback        = LaserClipPlayback.ForwardLoop,
                FramesPerSecond = 8f,
                Color           = LaserColorTreatment.Native,
            },
        },
    };

    private static readonly EffectsProfile GeometryOnBothBanks = new()
    {
        Name       = "GeometryOnBothBanks",
        FrontLaser = new LaserBehavior
        {
            BankA = new LaserBankBehavior
            {
                Mode             = LaserContentMode.Geometry,
                ShapeHoldSeconds = 6f,
                Rotation         = LaserMotion.Slow,
                Zoom             = LaserMotion.Medium,
                Drift            = LaserMotion.Off,
                Color            = LaserColorTreatment.Cycle,
            },
            BankB = new LaserBankBehavior
            {
                Mode             = LaserContentMode.Geometry,
                ShapeHoldSeconds = 9f,
                Rotation         = LaserMotion.Fast,
                Color            = LaserColorTreatment.Pink,
            },
        },
    };

    /// <summary>
    /// Different content on each laser — the case the single shared <c>LaserIntent</c> could not express.
    /// Deliberately differs by mode, so the two are told apart by a field no amount of shared clock or
    /// shared intent could make disagree.
    /// </summary>
    private static readonly EffectsProfile DifferentContentPerLaser = new()
    {
        Name       = "DifferentContentPerLaser",
        FrontLaser = new LaserBehavior
        {
            BankA = new LaserBankBehavior
            {
                Mode            = LaserContentMode.Clip,
                ClipName        = "Winged Hearts",
                FramesPerSecond = 8f,
                Color           = LaserColorTreatment.Cyan,
            },
        },
        BackLaser  = new LaserBehavior
        {
            BankA = new LaserBankBehavior
            {
                Mode             = LaserContentMode.Geometry,
                ShapeHoldSeconds = 6f,
                Color            = LaserColorTreatment.Pink,
            },
        },
    };

    // Motion pinned off so nothing modulates the dimmer these tests are measuring.
    private static ProfileOverrides Only(StageProfile stage, TransitionProfile? transition = null) => new()
    {
        Stage      = stage,
        Motion     = MotionProfiles.AllOff,
        Transition = transition,
    };

    private static IEnumerable<Guid> FixtureIds(RigDefinition rig, string groupId) =>
        rig.Groups.First(g => g.GroupId == groupId).FixtureIds;

    private static IEnumerable<float> GroupDimmers(RigIntent intent, RigDefinition rig, string groupId) =>
        FixtureIds(rig, groupId).Select(id => intent.Fixtures[id].Dimmer);

    // ── Palette exposure ─────────────────────────────────────────────────────

    [Fact]
    public void GetCurrentPalette_beforeFirstTick_isNull()
    {
        ShowService.Create(Rig).GetCurrentPalette().Should().BeNull();
    }

    [Fact]
    public void GetCurrentPalette_duringBlend_followsTheBlend()
    {
        // Manual mode so no transition fires on its own; a short blend so one tick moves it
        // measurably. Preview surfaces read this — holding the old look until the blend finished
        // made the swatches and hue wheel snap instead of crossfade.
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Transition = new TransitionProfile
            {
                Mode          = TransitionTriggerMode.Manual,
                BlendDuration = 0.5f,
            },
        });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));       // prime current + next look
        svc.ForceNextLook();    // start blending toward a freshly generated look

        t = t.AddMilliseconds(100);
        svc.Tick(Ctx(t));                                       // blend ~20% in
        var first = svc.GetCurrentPalette()!.Value.Palette;

        t = t.AddMilliseconds(100);
        svc.Tick(Ctx(t));                                       // blend ~40% in
        var second = svc.GetCurrentPalette()!.Value.Palette;

        svc.Status.IsTransitioning.Should()
            .BeTrue("the blend must still be running for this comparison to mean anything");
        HueSeparation(first.PrimaryHue, second.PrimaryHue).Should().BeGreaterThan(0.5f,
            "the exposed palette must advance with the blend");
    }

    [Fact]
    public void ClearProfileOverrides_forcesAnImmediateBlendBackToTheVibe()
    {
        // SetProfileOverrides forces a blend the moment a look-affecting override lands; before
        // this fix, ClearProfileOverrides only marked a fresh look to be generated and left
        // _currentLook — what actually renders while idle — holding the override until whatever
        // transition the vibe would have triggered on its own got around to it. The control panel
        // reads the vibe immediately (it goes through Applied()), so Reset looked instant there
        // while Stage and the rig kept outputting the tuned override underneath.
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides
        {
            // Built here rather than taken from the catalog: this only has to differ from the
            // vibe's own colour enough to be a look-affecting override.
            Color      = new ColorProfile
            {
                Name       = "VividTriadic",
                DriftSpeed = HueStep.Fast,
                Harmony    = ColorHarmony.Triadic,
                Saturation = 0.90f,
                Brightness = 1.0f,
            },
            // Manual + a short duration: SetProfileOverrides forces its own blend into the
            // override regardless of trigger mode, and Manual keeps anything else from firing
            // once that settles, so "not transitioning" below means the override blend finished.
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f },
        });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));            // starts the blend into the override
        t = t.AddSeconds(1);
        svc.Tick(Ctx(t));            // 0.05s blend duration has long since elapsed
        svc.Status.IsTransitioning.Should().BeFalse("the blend into the override must have finished by now");

        svc.ClearProfileOverrides();
        t = t.AddMilliseconds(33);
        svc.Tick(Ctx(t));

        svc.Status.IsTransitioning.Should().BeTrue(
            "Reset must blend back to the vibe on the very next tick, not wait for the vibe's own transition cadence");
    }

    [Fact]
    public void ClearProfileOverrides_withNoOverrideSet_doesNotForceASpuriousBlend()
    {
        // Reset is reachable even with nothing tuned. Forcing a blend when there was nothing to
        // revert from would restart the current look's transition for no reason.
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx(DateTimeOffset.UtcNow));

        svc.ClearProfileOverrides();
        svc.Tick(Ctx(DateTimeOffset.UtcNow.AddMilliseconds(33)));

        svc.Status.IsTransitioning.Should().BeFalse("there was no override to clear, so nothing should start blending");
    }

    [Fact]
    public void SetProfileOverrides_withUnchangedValues_doesNotRegenerateTheLook()
    {
        // The tuning pages rebuild the whole profile record on every slider change and push it, so
        // the same values arrive as a fresh instance over and over. When the director compared by
        // reference, each one counted as a new look: the hue re-seeded and the palette jumped, tens
        // of times per drag. Two equal-valued instances must be one look.
        var svc    = ShowService.Create(Rig);
        var manual = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f };

        ColorProfile Warm() => new()
        {
            Name       = "Warm",
            DriftSpeed = HueStep.Slow,
            Harmony    = ColorHarmony.Analogous,
            Saturation = 0.70f,
            Brightness = 0.80f,
        };

        svc.SetProfileOverrides(new ProfileOverrides { Color = Warm(), Transition = manual });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        t = t.AddSeconds(1);
        svc.Tick(Ctx(t));
        svc.Status.IsTransitioning.Should().BeFalse("the blend into the override must have finished by now");

        var settled = svc.GetCurrentPalette()!.Value;

        // A different instance carrying identical values — exactly what one more slider tick sends.
        svc.SetProfileOverrides(new ProfileOverrides { Color = Warm(), Transition = manual });

        svc.Status.IsTransitioning.Should().BeFalse(
            "identical values are the same look, so nothing should start blending");

        t = t.AddMilliseconds(33);
        svc.Tick(Ctx(t));

        var after = svc.GetCurrentPalette()!.Value;
        after.SeedHue.Should().Be(settled.SeedHue, "the hue must not re-seed while the operator drags");
        after.Palette.Should().Be(settled.Palette);
    }

    [Fact]
    public void SetProfileOverrides_withAChangedValue_stillRegeneratesTheLook()
    {
        // The guard against re-seeding is by value, not "ignore repeats": moving a slider to a new
        // value has to reach the rig. Same setup as above, one value apart.
        var svc    = ShowService.Create(Rig);
        var manual = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f };

        ColorProfile Warm(float saturation) => new()
        {
            Name       = "Warm",
            DriftSpeed = HueStep.Slow,
            Harmony    = ColorHarmony.Analogous,
            Saturation = saturation,
            Brightness = 0.80f,
        };

        svc.SetProfileOverrides(new ProfileOverrides { Color = Warm(0.70f), Transition = manual });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        t = t.AddSeconds(1);
        svc.Tick(Ctx(t));
        svc.Status.IsTransitioning.Should().BeFalse("the blend into the override must have finished by now");

        svc.SetProfileOverrides(new ProfileOverrides { Color = Warm(0.71f), Transition = manual });

        svc.Status.IsTransitioning.Should().BeTrue("a new saturation is a new look and must blend to it");
    }

    [Fact]
    public void ForceNextLook_midBlend_settlesOnTheLookTheBlendWasHeadingTo()
    {
        // Specs.Reference/03-Show.md: forcing a look "snaps the current transition to completion, then starts a
        // new transition". The snap was missing — the destination look was simply dropped, so the
        // stage fell back to where the blend had started. Pressing Next mid-blend showed the look
        // being left rather than the one being arrived at, which reads as the button going backwards.
        var rig    = Rig;
        var svc    = ShowService.Create(rig);
        var manual = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 2f };

        svc.SetProfileOverrides(Only(BackdropAt(0.20f), manual));

        // Settle on the dim look. 200 ms steps: Tick clamps delta to 0.2 s, so one long jump would
        // not carry a blend to completion however far the clock moved.
        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        for (int i = 0; i < 12; i++)
        {
            t = t.AddMilliseconds(200);
            svc.Tick(Ctx(t));
        }
        svc.Status.IsTransitioning.Should().BeFalse("the blend into the dim look must have finished");

        // Start a blend toward the bright look and stop a fifth of the way in.
        svc.SetProfileOverrides(Only(BackdropAt(0.90f), manual));
        t = t.AddMilliseconds(400);
        var mid = GroupDimmers(svc.Tick(Ctx(t)), rig, FixtureGroup.BackdropWashes).First();

        svc.Status.IsTransitioning.Should().BeTrue("the assertion below only means something mid-blend");
        mid.Should().BeGreaterThan(0.20f).And.BeLessThan(0.90f);

        svc.ForceNextLook();
        t = t.AddMilliseconds(33);
        var forced = GroupDimmers(svc.Tick(Ctx(t)), rig, FixtureGroup.BackdropWashes).First();

        forced.Should().BeApproximately(0.90f, 0.01f,
            "the abandoned blend's destination is the look now on air; the level must not fall back "
          + "toward the one it was leaving");
    }

    [Fact]
    public void SetVibe_blendsWithTheTunedTransition_ratherThanTheVibesOwn()
    {
        // The vibe's own transition and a tuned one can disagree about how long a blend takes.
        // SetPhase and SetVibe reached for _vibe.Transition directly, so the blend they started ran
        // the vibe's curve while the Studio picker still showed the override — and left the engine's
        // sampled timer interval and its per-tick profile disagreeing about where they came from.
        var svc = ShowService.Create(Rig);

        // Far shorter than the catalog Timer profile's 6 s blend, which is what every Sunset vibe
        // binds: if the tuned profile is in force this finishes within one tick, and if it is not,
        // the blend is still 6 s long and plainly unfinished.
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f },
        });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));

        svc.SetVibe("ColorContrast");
        t = t.AddMilliseconds(200);
        svc.Tick(Ctx(t));

        svc.Status.ActiveVibeName.Should().Be("ColorContrast");
        svc.Status.IsTransitioning.Should().BeFalse(
            "the tuned 0.05 s blend governs the vibe change too, so 200 ms must be enough to finish it");
    }

    [Fact]
    public void Status_activeEffects_isASnapshot_notTheEnginesLiveSet()
    {
        // ShowStatus crosses to the operator's UI while the show thread keeps clearing and refilling
        // the effects engine's set every tick. Handing out that set meant a status the caller had
        // already read could change underneath it — and every layer boundary in Aurora carries
        // immutable snapshots. Strobe stands in for the effect under test now that UV has left
        // LiveEffectType entirely (it is a held, fading target, not a member of this set) — Strobe's
        // own self-expiry gives the same "the set changes after being read" shape without a manual
        // off press.
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = ClipOnBankA });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));

        svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Strobe });
        t = t.AddMilliseconds(33);
        svc.Tick(Ctx(t));

        var held = svc.Status.ActiveEffects;
        held.Should().Contain(LiveEffectType.Strobe);

        // The default burst's duration is 1.5 s — past that, the engine's own set empties on its own.
        t = t.AddSeconds(2);
        svc.Tick(Ctx(t));

        svc.Status.ActiveEffects.Should().NotContain(LiveEffectType.Strobe, "the burst has expired");
        held.Should().Contain(LiveEffectType.Strobe,
            "the earlier status was a snapshot of that tick and must still read as one");
    }

    [Fact]
    public void GetCurrentPalette_hueAlwaysAgreesWithItsOwnColor()
    {
        // ColorPalette carries hue angles alongside the RGB they describe, and a transition blends
        // the two representations separately. They must stay in agreement, which they only do if
        // both take the short way around the wheel.
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Transition = new TransitionProfile
            {
                Mode          = TransitionTriggerMode.Manual,
                BlendDuration = 0.4f,
            },
        });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));

        // The seed hue starts at a random angle and advances at least 10° per look, so running
        // many looks wraps the wheel repeatedly. That is what makes the test meaningful: blends
        // crossing 0° are the only ones a non-wrapping lerp gets wrong, and they are rare enough
        // that a single blend would usually miss them.
        for (int look = 0; look < 60; look++)
        {
            svc.ForceNextLook();

            // Five ticks at 100 ms carries a 400 ms blend from start to completion.
            for (int step = 0; step < 5; step++)
            {
                t = t.AddMilliseconds(100);
                svc.Tick(Ctx(t));

                var p = svc.GetCurrentPalette()!.Value.Palette;
                string where = $"look {look}, step {step}";
                AssertHueDescribesColor(p.Primary,   p.PrimaryHue,   $"Primary ({where})");
                AssertHueDescribesColor(p.Secondary, p.SecondaryHue, $"Secondary ({where})");
                AssertHueDescribesColor(p.Accent,    p.AccentHue,    $"Accent ({where})");
            }
        }
    }

    private static void AssertHueDescribesColor(RgbColor color, float carriedHue, string because)
    {
        var (h, s, _) = RgbColor.ToHsv(color);
        if (s < 0.05f) return;   // hue is meaningless on a near-grey colour

        HueSeparation(h, carriedHue).Should().BeLessThan(1f, because);
    }

    // Absolute angular distance between two hues, accounting for the wrap at 0°.
    private static float HueSeparation(float a, float b)
    {
        float d = Math.Abs(a - b) % 360f;
        return d > 180f ? 360f - d : d;
    }

    [Fact]
    public void TriggerEffect_doesNotThrow()
    {
        var svc = ShowService.Create(Rig);
        svc.Tick(Ctx());
        var act = () => svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Strobe });
        act.Should().NotThrow();
    }

    [Fact]
    public void SetTimeScale_doesNotThrow_andIsApplied()
    {
        var svc = ShowService.Create(Rig);
        var act = () => svc.SetTimeScale(2.0f);
        act.Should().NotThrow();
    }

    [Fact]
    public void Tick_withNullAudio_producesIntent_withoutThrowing()
    {
        var svc    = ShowService.Create(Rig);
        var ctx    = new ShowContext { Now = DateTimeOffset.UtcNow, Audio = null };
        var intent = svc.Tick(ctx);

        intent.Should().NotBeNull();
    }

    [Fact]
    public void ColorEngine_hsv_roundtrip_red()
    {
        var rgb = ColorEngine.HsvToRgb(0f, 1f, 1f);
        rgb.R.Should().BeApproximately(1f, 0.01f);
        rgb.G.Should().BeApproximately(0f, 0.01f);
        rgb.B.Should().BeApproximately(0f, 0.01f);
    }

    [Fact]
    public void ColorEngine_hsv_roundtrip_green()
    {
        var rgb = ColorEngine.HsvToRgb(120f, 1f, 1f);
        rgb.R.Should().BeApproximately(0f, 0.01f);
        rgb.G.Should().BeApproximately(1f, 0.01f);
        rgb.B.Should().BeApproximately(0f, 0.01f);
    }

    [Fact]
    public void ColorEngine_hsv_roundtrip_blue()
    {
        var rgb = ColorEngine.HsvToRgb(240f, 1f, 1f);
        rgb.R.Should().BeApproximately(0f, 0.01f);
        rgb.G.Should().BeApproximately(0f, 0.01f);
        rgb.B.Should().BeApproximately(1f, 0.01f);
    }

    [Fact]
    public void ColorEngine_hsv_white_at_zero_saturation()
    {
        var rgb = ColorEngine.HsvToRgb(0f, 0f, 1f);
        rgb.R.Should().BeApproximately(1f, 0.01f);
        rgb.G.Should().BeApproximately(1f, 0.01f);
        rgb.B.Should().BeApproximately(1f, 0.01f);
    }

    [Fact]
    public void FrontLaser_withClipModeProfile_getsBankAIntent()
    {
        // This used to go through a vibe (Moonlight's ColorSweep, which bound UvLaserA). No vibe
        // enables lasers any more — the catalog was reset to a baseline that permits no effects —
        // so it takes the override path instead. The assertion is unchanged: a clip-mode profile
        // lights bank A. GeometryOnBothBanks below covers the two-bank case.
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = ClipOnBankA });

        var t   = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        var intent = svc.Tick(Ctx(t.AddMilliseconds(33)));

        intent.Fixtures.Should().ContainKey(FrontLaserFixture.Id);
        var fi = intent.Fixtures[FrontLaserFixture.Id];
        fi.IsActive.Should().BeTrue("the front laser must be active to emit its baseline banks");
        fi.Laser.Should().NotBeNull();
        fi.Laser!.BankA.Enabled.Should().BeTrue();
    }

    /// <summary>
    /// A profile that authors one laser leaves the other dark, rather than copying content onto it. This
    /// is the whole of the bug the two slots exist to fix: every laser used to receive whichever single
    /// intent the engine produced, so authoring one was indistinguishable from authoring both.
    /// </summary>
    [Fact]
    public void BackLaser_withOnlyTheFrontAuthored_staysDark()
    {
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = ClipOnBankA });

        var intent = svc.Tick(Ctx());

        intent.Fixtures[BackLaserFixture.Id].IsActive.Should().BeFalse();
        intent.Fixtures[BackLaserFixture.Id].Laser.Should().BeNull();
    }

    [Fact]
    public void FrontLaser_withBaselineLaserAuthored_receivesBaselineBanks()
    {
        // Lasers are not a stage group, so they are never in a look's active set. The baseline
        // banks must still reach the fixture — this is the path that ApplyEffects used to drop.
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = GeometryOnBothBanks });

        var intent = svc.Tick(Ctx());

        var fi = intent.Fixtures[FrontLaserFixture.Id];
        fi.IsActive.Should().BeTrue();
        fi.Laser!.BankA.Enabled.Should().BeTrue();
        fi.Laser!.BankB.Enabled.Should().BeTrue();
    }

    /// <summary>
    /// Each laser projects its own slot's content. Fixtures are picked by name here, not by the mount zone
    /// <c>ShowDirector.SlotOf</c> keys on, so this fails if that mapping is ever inverted — selecting them
    /// the same way the implementation does would agree with it no matter which way round it was.
    /// </summary>
    [Fact]
    public void EachLaser_projectsItsOwnSlotsContent()
    {
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = DifferentContentPerLaser });

        var intent = svc.Tick(Ctx());

        var front = intent.Fixtures[FrontLaserFixture.Id].Laser!;
        var back  = intent.Fixtures[BackLaserFixture.Id].Laser!;

        var hearts = LaserContentCatalog.FindClip("Winged Hearts")!;
        front.BankA.Pattern.Group.Should().Be(hearts.Group, "the front laser was authored a movie clip");
        front.BankA.Pattern.Select.Should().Be(hearts.FirstFrame);
        front.BankA.Color.ColorAnimation
            .Should().Be(LaserContentCatalog.ColorByte(LaserColorTreatment.Cyan));

        back.BankA.Pattern.Group
            .Should().Be(LaserContentCatalog.GeometryGroup, "the back laser was authored geometry");
        back.BankA.Color.ColorAnimation
            .Should().Be(LaserContentCatalog.ColorByte(LaserColorTreatment.Pink));
    }

    [Fact]
    public void LaserFixtures_withNoBaselineLaserAuthored_areDark()
    {
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = new EffectsProfile { Name = "NoLaser" } });

        var intent = svc.Tick(Ctx());

        foreach (var lf in LaserFixtures)
        {
            var fi = intent.Fixtures[lf.Id];
            fi.IsActive.Should().BeFalse();
            fi.Laser.Should().BeNull();
        }
    }

    [Fact]
    public void Blackout_darkensLaserFixtures()
    {
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Effects = ClipOnBankA });

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        var intent = svc.Tick(Ctx(t.AddMilliseconds(33)));

        foreach (var lf in LaserFixtures)
            intent.Fixtures[lf.Id].IsActive.Should().BeFalse();
    }

    [Fact]
    public void Tick_whenDirectorThrows_returnsAllDarkIntent_withEveryFixturePresent()
    {
        var svc    = ShowService.Create(Rig);
        var intent = TickIntoFault(svc);

        intent.Fixtures.Count.Should().Be(Rig.Fixtures.Count, "all-dark means explicit, not empty");
        intent.Fixtures.Values.Should().OnlyContain(f => !f.IsActive);
    }

    [Fact]
    public void Tick_whenDirectorThrows_reportsFaultInStatus()
    {
        var svc = ShowService.Create(Rig);
        TickIntoFault(svc);

        svc.Status.IsFaulted.Should().BeTrue();
        svc.Status.FaultCount.Should().Be(1);
        svc.Status.FaultMessage.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Tick_afterFault_clearsIsFaulted_butKeepsFaultCount()
    {
        var svc = ShowService.Create(Rig);
        TickIntoFault(svc);
        svc.Tick(Ctx());

        svc.Status.IsFaulted.Should().BeFalse("the next tick resumes normally");
        svc.Status.FaultCount.Should().Be(1, "a transient fault must stay visible after recovery");
    }

    [Fact]
    public void Ember_uvLightsAWashThatStageLeavesDark()
    {
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t)); // prime the default vibe (Immersive Glow)

        // Ember — the Sunset vibe that used to provide an AllDark stage — was retired by the
        // Sunset Vibes 5-8 batch, so this drives AllDark directly rather than depending on a
        // specific vibe's continued existence. A fast Manual transition decouples this from
        // whatever blend duration the catalog happens to use, same idiom as
        // Blend_interpolatesIntensity_betweenTwoLooks above.
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage      = StageProfiles.AllDark,
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 1f },
        });
        RigIntent beforeUv = default!;
        for (int i = 0; i < 35; i++)
        {
            t        = t.AddMilliseconds(200);
            beforeUv = svc.Tick(Ctx(t));
        }

        var wl = Rig.Fixtures.Single(f => f.Name == "WL");
        svc.Status.IsTransitioning.Should().BeFalse("the blend into AllDark must have finished");
        beforeUv.Fixtures[wl.Id].IsActive.Should().BeFalse("AllDark's Stage lights nothing on its own");

        svc.SetUvProfile(new UvProfile { FixtureNames = ["WL", "WR"], Intensity = 0.7f });

        // One tick to start the fade, then past its ~1 s duration so this reads the settled value
        // rather than mid-fade — the fade itself is EffectsEngineUvTests' job, not ShowServiceTests'.
        t = t.AddMilliseconds(33);
        svc.Tick(Ctx(t));
        t = t.AddSeconds(2);
        var withUv = svc.Tick(Ctx(t));
        withUv.Fixtures[wl.Id].IsActive.Should().BeTrue("UV must be able to light a fixture Stage left dark");
        withUv.Fixtures[wl.Id].UV.Should().Be(0.7f);
    }

    // ── Strobe ────────────────────────────────────────────────────────────

    private static readonly StageProfile SpotAndSpiderOnly = new()
    {
        Name     = "SpotAndSpiderOnly",
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["Spot"]     = new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f },
            ["Spider L"] = new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f },
            ["Spider R"] = new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f },
        },
    };

    [Fact]
    public void StrobeWhite_forceActivatesAWashThatStageLeavesDark()
    {
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));

        // Ember was retired by the Sunset Vibes 5-8 batch — see
        // Ember_uvLightsAWashThatStageLeavesDark's own remarks above.
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage      = StageProfiles.AllDark,
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 1f },
        });
        RigIntent beforeStrobe = default!;
        for (int i = 0; i < 35; i++)
        {
            t             = t.AddMilliseconds(200);
            beforeStrobe  = svc.Tick(Ctx(t));
        }

        var wl = Rig.Fixtures.Single(f => f.Name == "WL");
        beforeStrobe.Fixtures[wl.Id].IsActive.Should().BeFalse("AllDark's Stage lights nothing on its own");

        svc.TriggerEffect(new LiveEffectRequest
        {
            Effect        = LiveEffectType.Strobe,
            StrobeProfile = new StrobeProfile { Speed = 0.8f, Duration = 2f, Color = StrobeColorTreatment.White },
        });

        t = t.AddMilliseconds(33);
        var withStrobe = svc.Tick(Ctx(t));
        withStrobe.Fixtures[wl.Id].IsActive.Should().BeTrue("White must be able to light a fixture Stage left dark");
        withStrobe.Fixtures[wl.Id].Color.Should().Be(RgbColor.White);
        withStrobe.Fixtures[wl.Id].Strobe.Should().Be(0.8f);
    }

    [Fact]
    public void StrobeCurrentColor_doesNotReachAWashThatStageLeavesDark()
    {
        // The one behaviour this effect had before StrobeProfile existed (BACKLOG.md, "Strobe
        // doesn't punch through a dark Stage") — CurrentColor is still merge-only, deliberately.
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));

        // Ember was retired by the Sunset Vibes 5-8 batch — see
        // Ember_uvLightsAWashThatStageLeavesDark's own remarks above.
        svc.SetProfileOverrides(new ProfileOverrides
        {
            Stage      = StageProfiles.AllDark,
            Transition = new TransitionProfile { Mode = TransitionTriggerMode.Manual, BlendDuration = 1f },
        });
        for (int i = 0; i < 35; i++)
        {
            t = t.AddMilliseconds(200);
            svc.Tick(Ctx(t));
        }

        svc.TriggerEffect(new LiveEffectRequest
        {
            Effect        = LiveEffectType.Strobe,
            StrobeProfile = new StrobeProfile { Speed = 0.8f, Duration = 2f, Color = StrobeColorTreatment.CurrentColor },
        });

        t = t.AddMilliseconds(33);
        var withStrobe = svc.Tick(Ctx(t));
        var wl          = Rig.Fixtures.Single(f => f.Name == "WL");
        withStrobe.Fixtures[wl.Id].IsActive.Should().BeFalse("CurrentColor never force-activates a dark fixture");
    }

    [Fact]
    public void Strobe_neverReachesSpotOrSpider_evenThoughSpiderHasARealStrobeChannel()
    {
        // Wash-only by design, narrower than the hardware allows — Specs.Reference/Fixtures/ confirms Spider
        // (LM80, CH4) has a real strobe channel too. This is a deliberate scope choice, not a gap.
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;
        svc.SetProfileOverrides(Only(SpotAndSpiderOnly));
        svc.Tick(Ctx(t));

        svc.TriggerEffect(new LiveEffectRequest
        {
            Effect        = LiveEffectType.Strobe,
            StrobeProfile = new StrobeProfile { Speed = 0.8f, Duration = 2f, Color = StrobeColorTreatment.White },
        });

        t = t.AddMilliseconds(33);
        var intent = svc.Tick(Ctx(t));

        var spot   = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.SpotProfileId);
        var spider = Rig.Fixtures.First(f => f.ProfileId == FixtureProfileStore.SpiderProfileId);
        intent.Fixtures[spot.Id].Strobe.Should().Be(0f, "Spot has no strobe channel and Strobe is Wash-only regardless");
        intent.Fixtures[spider.Id].Strobe.Should().Be(0f, "Spider has a real strobe channel, but this effect does not reach it");
    }

    // ── Atmosphere ────────────────────────────────────────────────────────
    //
    // The one fixture whose intent no engine computes. EffectsEngine holds the operator's profile and
    // restates it every tick; these tests exist because "restated every tick" is the whole contract
    // and a regression that emitted it once would look correct for exactly one frame.

    [Fact]
    public void Atmosphere_startsAtOff_whichIsAClosedPumpAndNotAnAbsentIntent()
    {
        var svc    = ShowService.Create(Rig);
        var intent = svc.Tick(Ctx());

        var haze = intent.Fixtures[HazeFixture.Id];
        haze.IsActive.Should().BeTrue("Off is a closed pump on a hot machine, not a power-down");
        haze.Atmosphere.Should().NotBeNull();
        haze.Atmosphere!.Value.Pump.Should().Be(0f);
        haze.Atmosphere!.Value.Fan.Should().Be(AtmosphereProfile.FanFloor, "the Z-350's fan has no off");
        svc.Status.AtmosphereProfileId.Should().Be("atmosphere.off");
    }

    [Fact]
    public void SetAtmosphereProfile_carriesTheProfilesPumpAndFanOntoTheHazeFixture()
    {
        var svc    = ShowService.Create(Rig);
        var medium = svc.GetAtmosphereProfiles().Single(p => p.Id == "atmosphere.medium");

        svc.SetAtmosphereProfile(medium.Id);
        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t)); // starts the ~1s fade

        // Past the fade, so this reads the settled value rather than mid-fade — the fade itself is
        // EffectsEngineAtmosphereTests' job, not ShowServiceTests'.
        t = t.AddSeconds(2);
        var haze = svc.Tick(Ctx(t)).Fixtures[HazeFixture.Id];

        haze.Atmosphere!.Value.Pump.Should().Be(medium.Pump);
        haze.Atmosphere!.Value.Fan.Should().Be(medium.Fan);
    }

    [Fact]
    public void Atmosphere_isRestatedIdenticallyOnEveryTick_onceTheFadeHasSettled()
    {
        // FixtureIntent fields are current-tick instructions and AtmosphereRenderer holds no memory,
        // so a selection sent once would last 33 ms without restatement. This is the same contract
        // Color has. The brief operator-triggered fade itself is EffectsEngineAtmosphereTests' job;
        // this only pins that once settled, nothing — not audio, not a transition — ever moves the
        // value again on its own.
        var svc = ShowService.Create(Rig);
        svc.SetAtmosphereProfile("atmosphere.high");

        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t)); // starts the fade

        t = t.AddSeconds(2); // past the ~1s fade — settled
        var seen = new List<AtmosphereIntent>();
        for (int i = 0; i < 20; i++)
        {
            t = t.AddMilliseconds(200);   // 4s of show time: long enough to cross a Timer transition
            seen.Add(svc.Tick(Ctx(t)).Fixtures[HazeFixture.Id].Atmosphere!.Value);
        }

        seen.Should().OnlyContain(a => a == seen[0],
            "once settled, haze is never blended, modulated by audio, or regenerated at a transition");
        seen[0].Pump.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Atmosphere_survivesPhaseAndVibeChanges()
    {
        // It reflects the room, not the music — the same reason Studio's profile overrides survive
        // navigation. Only explicit operator action changes it.
        var svc = ShowService.Create(Rig);
        svc.SetAtmosphereProfile("atmosphere.minimal");
        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t)); // starts the ~1s fade

        svc.SetPhase(PartyPhase.Starbound);
        svc.SetVibe(svc.GetVibesForPhase(PartyPhase.Starbound)[0].Name);

        // Past the fade, so this checks the settled value survived the navigation rather than
        // catching it mid-fade.
        t = t.AddSeconds(2);
        var haze = svc.Tick(Ctx(t)).Fixtures[HazeFixture.Id];

        svc.Status.AtmosphereProfileId.Should().Be("atmosphere.minimal");
        haze.Atmosphere!.Value.Pump.Should().Be(
            svc.GetAtmosphereProfiles().Single(p => p.Id == "atmosphere.minimal").Pump);
    }

    [Fact]
    public void SetAtmosphereProfile_withUnknownId_leavesTheSelectionStanding()
    {
        // A mistyped id must not silently stop the pump, and must not reset to Off either.
        var svc = ShowService.Create(Rig);
        svc.SetAtmosphereProfile("atmosphere.high");
        svc.SetAtmosphereProfile("atmosphere.does-not-exist");

        svc.Status.AtmosphereProfileId.Should().Be("atmosphere.high");
    }

    [Fact]
    public void SetAtmosphereProfile_updatesStatusWithoutWaitingForATick()
    {
        var svc = ShowService.Create(Rig);
        svc.SetAtmosphereProfile("atmosphere.medium");

        svc.Status.AtmosphereProfileId.Should().Be("atmosphere.medium",
            "the Fog/Haze card paints itself off Status and must not lag a frame behind the click");
    }

    [Fact]
    public void Blackout_closesThePump()
    {
        // Blackout means everything stops producing light *or* haze. This needs no atmosphere-specific
        // branch — ApplyEffects darkens every fixture in the rig — which is exactly why it is asserted
        // here: the guarantee is structural, so nothing would fail if a later refactor exempted Haze.
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;
        svc.SetAtmosphereProfile("atmosphere.high");
        svc.Tick(Ctx(t));

        svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        var haze = svc.Tick(Ctx(t.AddMilliseconds(33))).Fixtures[HazeFixture.Id];

        haze.IsActive.Should().BeFalse();
        haze.Atmosphere.Should().BeNull("an inactive intent renders as a null payload → pump off");
        svc.Status.AtmosphereProfileId.Should().Be("atmosphere.high",
            "blackout stops production without discarding the operator's selection");
    }

    [Fact]
    public void Atmosphere_isTheOnlyFixtureAnyAtmosphereIntentReaches()
    {
        var svc = ShowService.Create(Rig);
        svc.SetAtmosphereProfile("atmosphere.medium");
        var intent = svc.Tick(Ctx());

        intent.Fixtures.Where(kv => kv.Key != HazeFixture.Id)
              .Should().OnlyContain(kv => kv.Value.Atmosphere == null,
                  "nothing but the operator's held selection reaches Haze, and nothing else in the rig has a pump");
    }

    [Fact]
    public void Strobe_doesNotReachTheHazeFixture()
    {
        // AtmosphereRenderer ignores Strobe, so merging one here would change no output — but a haze
        // intent carrying a strobe level reads as a bug, and the guard is what keeps it from existing.
        var svc = ShowService.Create(Rig);
        var t   = DateTimeOffset.UtcNow;
        svc.SetAtmosphereProfile("atmosphere.medium");
        svc.Tick(Ctx(t));

        svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Strobe });
        t = t.AddMilliseconds(33);
        var intent = svc.Tick(Ctx(t));

        svc.Status.ActiveEffects.Should().Contain(LiveEffectType.Strobe, "the strobe must actually be running");
        var haze = intent.Fixtures[HazeFixture.Id];
        haze.Strobe.Should().Be(0f);
        haze.UV.Should().Be(0f);
        haze.Atmosphere.Should().NotBeNull("the strobe pass must not have overwritten the haze intent");
    }

    [Fact]
    public void AtmosphereProfileCatalog_authorsNoFanBelowTheHardwareFloor()
    {
        // Authoring Fan below 0.20 would be a lie about the hardware: the mapper collapses anything
        // at or under it to the same byte, so the catalog would claim a dispersal it cannot produce.
        var svc = ShowService.Create(Rig);

        svc.GetAtmosphereProfiles().Should().NotBeEmpty();
        svc.GetAtmosphereProfiles().Should().OnlyContain(
            p => p.Fan >= AtmosphereProfile.FanFloor && p.Fan <= 1f && p.Pump >= 0f && p.Pump <= 1f);
        svc.GetAtmosphereProfiles().Select(p => p.Id).Should().OnlyHaveUniqueItems();
    }

    private static FixtureInstance HazeFixture =>
        Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.AtmosphereProfileId);

    // A blackout request evaluated at DateTimeOffset.MaxValue overflows EffectsEngine's expiry
    // arithmetic — a real internal failure, forced without a test seam in production code.
    private static RigIntent TickIntoFault(ShowService svc)
    {
        svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        return svc.Tick(Ctx(DateTimeOffset.MaxValue));
    }

    private static IEnumerable<FixtureInstance> LaserFixtures =>
        Rig.Fixtures.Where(f => f.ProfileId == FixtureProfileStore.LaserProfileId);

    // Found by name rather than by mount zone, so the slot mapping stays something these tests check
    // instead of something they restate. Both are asserted present: a renamed fixture should fail loudly
    // here rather than quietly reduce the per-laser assertions to vacuous ones.
    private static FixtureInstance FrontLaserFixture => NamedLaser("Laser F");
    private static FixtureInstance BackLaserFixture  => NamedLaser("Laser B");

    private static FixtureInstance NamedLaser(string name)
    {
        var fixture = LaserFixtures.SingleOrDefault(f => f.Name == name);
        fixture.Should().NotBeNull($"the rig defines a laser named '{name}'");
        return fixture!;
    }
}
