namespace Aurora.Show.Tests;

/// <summary>
/// M4 — the Pixel Bar in the Effects Engine's UV: named like any UV fixture, optionally UV-only (colour off, every
/// zone), part of Full Room, and unable to show a Motion animation through a takeover. Driven through
/// <see cref="ShowDirector"/> so Stage, Motion, Effects and the room budget all run as they do live.
/// </summary>
public sealed class PixelBarEffectsTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);
    private static readonly FixtureInstance Wl  = Rig.Fixtures.Single(f => f.Name == "WL");
    private static readonly FixtureInstance Spot = Rig.Fixtures.Single(f => f.Name == "Spot");
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    private static readonly MotionProfile Animated = new()
    {
        Name = "bar",
        PixelBar = new PixelBarSettings
        {
            Base = new PixelBarBase { Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Accent, DriftSeconds = 4f },
            Animation = PixelBarPresets.Chase.Animation with { Timing = MotionTimingMode.Timer, StepSeconds = 0.2f, Colour = PixelBarColour.Secondary },
        },
    };

    private static StageProfile Stage(bool barLit, RoomBrightnessBudget? budget = null) => new()
    {
        Name = "s",
        Budget = budget,
        Fixtures = new Dictionary<string, StageFixtureRules>
        {
            ["WL"]   = new() { Enabled = true, MinIntensity = 0.6f, MaxIntensity = 0.6f },
            ["Spot"] = new() { Enabled = true, MinIntensity = 0.6f, MaxIntensity = 0.6f },
            ["Pixel Bar"] = new() { Enabled = barLit, MinIntensity = 0.5f, MaxIntensity = 0.5f },
        },
    };

    private sealed class Run
    {
        public readonly ShowDirector Director;
        private int _tick;
        public Run(StageProfile stage, MotionProfile? motion = null, EffectsProfile? effects = null)
        {
            Director = new ShowDirector(Rig, 7);
            Director.SetVibeFromAnyPhase(SunsetVibes.All[0].Name);
            Director.SetProfileOverrides(new ProfileOverrides { Stage = stage, Motion = motion ?? Animated, Effects = effects });
            Tick(150);   // let the override blend settle
        }

        public RigIntent Tick(int n = 1)
        {
            RigIntent last = null!;
            for (int i = 0; i < n; i++)
                last = Director.Tick(new ShowContext { Now = T0.AddMilliseconds(_tick++ * 33L) });
            return last;
        }

        /// <summary>Past the ~1 s UV fade, so the value read is the settled one.</summary>
        public RigIntent Settle() => Tick(90);
    }

    private static bool AllBlack(FixtureIntent fi) =>
        fi.Color == RgbColor.Black && (fi.SegmentColors is null || fi.SegmentColors.All(c => c == RgbColor.Black));

    private static UvProfile Uv(float intensity, params string[] names) => new() { FixtureNames = names, Intensity = intensity };

    // ── Participation ────────────────────────────────────────────────────

    [Fact]
    public void TheCatalog_offersPixelBarUv_andFullRoomUvIsUvOnlyAcrossWashesAndBar()
    {
        UvProfiles.All.Should().Contain(UvProfiles.PixelBarUv);
        UvProfiles.PixelBarUv.FixtureNames.Should().Equal("Pixel Bar");
        UvProfiles.PixelBarUv.UvOnlyNames.Should().Equal("Pixel Bar");
        UvProfiles.FullRoom.FixtureNames.Should().Contain("Pixel Bar");
        UvProfiles.FullRoom.FixtureNames.Should().BeEquivalentTo("WL", "WR", "L1", "L2", "R1", "R2", "Pixel Bar");
        UvProfiles.FullRoom.UvOnlyNames.Should().BeEquivalentTo(UvProfiles.FullRoom.FixtureNames, "Full Room UV is UV Only across everything it selects");
        UvProfiles.FullRoom.DarkenSpotAndSpiders.Should().BeTrue();
        UvProfiles.PixelBarUv.Intensity.Should().Be(0.5f);
        UvProfiles.FullRoom.Intensity.Should().Be(0.5f);
        UvProfiles.PixelBarUv.Description.Should().Be("Pixel Bar only, UV Only enabled — illuminates the curtains with blacklight.");

        foreach (var washOnly in new[] { UvProfiles.BackdropGlow, UvProfiles.TBarGlow, UvProfiles.WashesGlow })
        {
            washOnly.FixtureNames.Should().NotContain("Pixel Bar");
            washOnly.UvOnlyNames.Should().BeEmpty("existing wash profiles are unchanged");
        }
    }

    [Fact]
    public void BarOnlyUv_lightsEveryZoneAtTheProfilesIntensity_andNothingElse()
    {
        var run = new Run(Stage(barLit: true));
        var before = run.Tick();
        run.Director.SetUvProfile(Uv(0.8f, "Pixel Bar"));
        var after = run.Settle();

        var bar = after.Fixtures[Bar.Id];
        bar.UV.Should().BeApproximately(0.8f, 1e-4f);
        bar.SegmentUv.Should().BeNull("one scalar, so all eight zones get it");
        bar.IsActive.Should().BeTrue();

        after.Fixtures[Wl.Id].UV.Should().Be(0f, "the washes were not named");
        after.Fixtures[Wl.Id].Color.Should().NotBe(RgbColor.Black, "the wash keeps whatever colour Stage and Color give it");
        _ = before;
    }

    [Fact]
    public void BarOnlyUv_keepsItsMotionColours_whenNotMarkedUvOnly()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(Uv(0.5f, "Pixel Bar"));
        var bar = run.Settle().Fixtures[Bar.Id];

        bar.UV.Should().BeApproximately(0.5f, 1e-4f);
        bar.SegmentColors.Should().NotBeNull();
        bar.SegmentColors!.Should().Contain(c => c != RgbColor.Black, "UV rides the colour, as it does on a wash");
    }

    [Fact]
    public void AProfileThatDoesNotNameTheBar_leavesItEntirelyAlone()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(UvProfiles.WashesGlow);
        var bar = run.Settle().Fixtures[Bar.Id];

        bar.UV.Should().Be(0f);
        bar.Dimmer.Should().BeLessThan(1f, "Stage's level stands");
        bar.SegmentColors.Should().Contain(c => c != RgbColor.Black);
        run.Tick().Fixtures[Wl.Id].UV.Should().BeApproximately(0.5f, 1e-4f, "and the washes still get theirs");
    }

    [Fact]
    public void AnExplicitUvTakeover_lightsABarStageLeftDark()
    {
        var run = new Run(Stage(barLit: false));
        run.Tick().Fixtures[Bar.Id].IsActive.Should().BeFalse("Stage does not name it");

        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        var bar = run.Settle().Fixtures[Bar.Id];

        bar.IsActive.Should().BeTrue("UV is the operator's, not the show's");
        bar.UV.Should().BeApproximately(0.5f, 1e-4f);
        AllBlack(bar).Should().BeTrue();
    }

    // ── Pixel Bar UV (UV only) ─────────────────────────────────────────────

    [Fact]
    public void PixelBarUv_clearsAllEightZones_everyTick_whileAMotionAnimationRuns()
    {
        var run = new Run(Stage(barLit: true));
        run.Tick().Fixtures[Bar.Id].SegmentColors!.Should().Contain(c => c != RgbColor.Black, "the animation is running");

        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        run.Settle();

        for (int i = 0; i < 90; i++)   // three seconds of chase and drift
        {
            var bar = run.Tick().Fixtures[Bar.Id];
            AllBlack(bar).Should().BeTrue($"tick {i}: Motion must not reintroduce colour after Effects");
            bar.UV.Should().BeApproximately(0.5f, 1e-4f);
        }
    }

    [Fact]
    public void PixelBarUv_runsTheUvAtItsOwnLevel_notStagesDimmer()
    {
        var run = new Run(Stage(barLit: true));
        run.Tick().Fixtures[Bar.Id].Dimmer.Should().BeLessThan(1f);

        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        run.Settle().Fixtures[Bar.Id].Dimmer.Should().BeApproximately(1f, 1e-4f);
    }

    [Fact]
    public void TurningUvOff_restoresTheLiveMotionOutput_withoutStaleState()
    {
        var run = new Run(Stage(barLit: true));
        var baseline = run.Tick().Fixtures[Bar.Id];

        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        run.Settle();
        run.Director.SetUvProfile(null);
        var restored = run.Settle().Fixtures[Bar.Id];

        restored.UV.Should().Be(0f);
        restored.SegmentUv.Should().BeNull();
        restored.Dimmer.Should().BeApproximately(baseline.Dimmer, 1e-4f);
        restored.SegmentColors.Should().NotBeNull();
        restored.SegmentColors!.Should().Contain(c => c != RgbColor.Black, "the animation was never paused, only covered");
    }

    [Fact]
    public void TheColourFades_inAndOut_withTheUv_ratherThanSnapping()
    {
        var run = new Run(Stage(barLit: true));
        float full = run.Tick().Fixtures[Bar.Id].SegmentColors!.Max(c => Math.Max(c.R, Math.Max(c.G, c.B)));

        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        run.Tick();                                    // fade starts
        var mid = run.Tick(15).Fixtures[Bar.Id];       // ~half a second in

        mid.UV.Should().BeInRange(0.05f, 0.45f);
        mid.SegmentColors!.Max(c => Math.Max(c.R, Math.Max(c.G, c.B))).Should().BeLessThan(full);
        mid.SegmentColors!.Max(c => Math.Max(c.R, Math.Max(c.G, c.B))).Should().BeGreaterThan(0f, "still easing, not yet black");
    }

    // ── Full Room ────────────────────────────────────────────────────────

    [Fact]
    public void FullRoomUv_isUvOnlyAcrossEverySelectedFixture_andSpotAndSpidersStayDark()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(UvProfiles.FullRoom);
        var after = run.Settle();

        foreach (var name in new[] { "WL", "WR", "L1", "L2", "R1", "R2", "Pixel Bar" })
        {
            var fi = after.Fixtures[Rig.Fixtures.Single(f => f.Name == name).Id];
            fi.UV.Should().BeApproximately(0.5f, 1e-4f, name);
            AllBlack(fi).Should().BeTrue($"{name}: UV Only suppresses its colour");
        }

        after.Fixtures[Spot.Id].Dimmer.Should().Be(0f, "Spot and Spiders still go dark, exactly as before");
    }

    [Fact]
    public void GlobalUvOnly_appliesToSelectedWashesAndTheBar_andLeavesTheRestAlone()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(new UvProfile
        {
            FixtureNames = ["WL", "Pixel Bar"], UvOnlyNames = ["WL", "Pixel Bar"], Intensity = 0.8f,
        });
        var after = run.Settle();

        var wl = after.Fixtures[Wl.Id];
        wl.UV.Should().BeApproximately(0.8f, 1e-4f);
        AllBlack(wl).Should().BeTrue("a wash can be UV only too");
        wl.Dimmer.Should().BeApproximately(1f, 1e-4f);

        var bar = after.Fixtures[Bar.Id];
        bar.UV.Should().BeApproximately(0.8f, 1e-4f);
        AllBlack(bar).Should().BeTrue();

        var wr = after.Fixtures[Rig.Fixtures.Single(f => f.Name == "WR").Id];
        wr.UV.Should().Be(0f, "WR was not selected");
    }

    [Fact]
    public void WithUvOnlyOff_selectedWashesAndTheBarKeepTheirColourAndGainUv()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(Uv(0.6f, "WL", "Pixel Bar"));
        var after = run.Settle();

        var wl = after.Fixtures[Wl.Id];
        wl.UV.Should().BeApproximately(0.6f, 1e-4f);
        wl.Color.Should().NotBe(RgbColor.Black, "UV is added, nothing is removed");
        wl.Dimmer.Should().BeApproximately(0.6f, 0.05f, "Stage's level stands");

        var bar = after.Fixtures[Bar.Id];
        bar.UV.Should().BeApproximately(0.6f, 1e-4f);
        bar.SegmentColors!.Should().Contain(c => c != RgbColor.Black);
    }


    // ── Precedence ───────────────────────────────────────────────────────

    [Fact]
    public void Blackout_overridesUv_andTheMotionAnimation()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(UvProfiles.FullRoom);
        run.Settle();

        run.Director.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        var dark = run.Tick();

        dark.Fixtures[Bar.Id].Should().Be(new FixtureIntent { IsActive = false }, "zero RGBWA and zero UV");
        dark.Fixtures[Wl.Id].Should().Be(new FixtureIntent { IsActive = false });
    }

    [Fact]
    public void UvAndLaserEffects_coexist_independently()
    {
        var effects = new EffectsProfile
        {
            Name = "laser",
            FrontLaser = new LaserBehavior
            {
                BankA = new LaserBankBehavior
                {
                    Mode = LaserContentMode.Clip, ClipName = "Winged Hearts", Playback = LaserClipPlayback.ForwardLoop,
                    FramesPerSecond = 8f, Color = LaserColorTreatment.Native,
                },
            },
        };
        var run = new Run(Stage(barLit: true), effects: effects);
        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        var after = run.Settle();

        after.Fixtures[Bar.Id].UV.Should().BeApproximately(0.5f, 1e-4f);
        Rig.Fixtures.Where(f => f.ProfileId == FixtureProfileStore.LaserProfileId)
            .Select(f => after.Fixtures[f.Id])
            .Should().Contain(fi => fi.Laser != null && fi.IsActive, "the laser keeps playing under the Pixel Bar UV");
    }

    [Fact]
    public void WhiteStrobe_stillReachesOnlyTheWashes_andLeavesAnAnimatedBarAlone()
    {
        var run = new Run(Stage(barLit: true));
        var before = run.Tick().Fixtures[Bar.Id];

        run.Director.TriggerEffect(new LiveEffectRequest
        {
            Effect = LiveEffectType.Strobe,
            StrobeProfile = new StrobeProfile { Speed = 200, Duration = 2f, Color = StrobeColorTreatment.White },
        });
        var during = run.Tick(3);

        var bar = during.Fixtures[Bar.Id];
        bar.Strobe.Should().Be(0, "the bar is not part of a white-strobe burst");
        bar.SegmentColors.Should().NotBeNull();
        bar.SegmentColors!.Should().Contain(c => c != RgbColor.Black && c != RgbColor.White, "its animation carries on");
        during.Fixtures[Wl.Id].Color.Should().Be(RgbColor.White, "the washes flash white as before");
        _ = before;
    }

    // ── Integration ──────────────────────────────────────────────────────

    [Fact]
    public void UvOnly_holdsThroughAVibeHandover_andAPaletteChange()
    {
        var run = new Run(Stage(barLit: true));
        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        run.Settle();

        foreach (var vibe in new[] { SunsetVibes.All[2], SunsetVibes.All[4] })
        {
            run.Director.SetVibeFromAnyPhase(vibe.Name);
            run.Director.ForceNextLook();   // a new palette
            for (int i = 0; i < 120; i++)
            {
                var bar = run.Tick().Fixtures[Bar.Id];
                AllBlack(bar).Should().BeTrue($"{vibe.Name}, tick {i}");
                bar.UV.Should().BeApproximately(0.5f, 1e-4f);
            }
        }
    }

    [Fact]
    public void UvOnly_isNotScaledDownByTheRoomBudget_becauseItsColourIsOff()
    {
        var budget = new RoomBrightnessBudget { Enabled = true, MaxBrightness = 0.5f };
        var run = new Run(Stage(barLit: true, budget));
        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        var bar = run.Settle().Fixtures[Bar.Id];

        bar.Dimmer.Should().BeApproximately(1f, 1e-3f, "no colour to budget, so the UV level is the profile's");
        bar.UV.Should().BeApproximately(0.5f, 1e-4f);
    }

    [Fact]
    public void AnUnlitBarsUv_isExemptFromTheBudget_likeAnyUvTheShowDidNotLight()
    {
        var budget = new RoomBrightnessBudget { Enabled = true, MaxBrightness = 0.05f };
        var run = new Run(Stage(barLit: false, budget));
        run.Director.SetUvProfile(UvProfiles.PixelBarUv);
        run.Settle().Fixtures[Bar.Id].UV.Should().BeApproximately(0.5f, 1e-4f);
    }

    // ── SegmentUv can never override Effects' UV ─────────────────────────

    private static readonly RigService Renderer = RigService.CreateDefault();
    private static readonly FixtureInstance RenderedBar = Renderer.CurrentRig.Fixtures.Single(f => f.Name == "Pixel Bar");

    private static PixelBarPayload Render(FixtureIntent intent) =>
        (PixelBarPayload)Renderer.Render(new RigIntent
        {
            Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
            Fixtures = new Dictionary<Guid, FixtureIntent> { [RenderedBar.Id] = intent },
        }).FixtureFrames.Single(f => f.FixtureId == RenderedBar.Id).Payload!;

    /// <summary>A bar intent as a Manual per-zone edit or a future producer could leave it: differing UV per zone, live colours.</summary>
    private static FixtureIntent BarWithZoneUv() => new()
    {
        IsActive = true, Dimmer = 0.3f, Color = new RgbColor(0.2f, 0.4f, 0.6f),
        SegmentColors = Enumerable.Range(0, 8).Select(i => new RgbColor(i / 7f, 1f - i / 7f, 0.5f)).ToArray(),
        UV = 0.1f,
        SegmentUv = [0.9f, 0.1f, 0.7f, 0.3f, 1f, 0f, 0.5f, 0.2f],
    };

    [Fact]
    public void UvOnly_overridesEveryPerZoneUv_andSilencesTheColour_inTheRenderedFrame()
    {
        // Sanity: left alone, the renderer does honour the per-zone values.
        Render(BarWithZoneUv()).Pixels.Select(p => p.UV).Should().Equal(0.9f, 0.1f, 0.7f, 0.3f, 1f, 0f, 0.5f, 0.2f);

        var effected = EffectsComposer.WithUv(BarWithZoneUv(), uvIntensity: 0.6f, uvOnlyAmount: 1f);

        effected.SegmentUv.Should().BeNull();
        effected.Dimmer.Should().Be(1f);
        var pixels = Render(effected).Pixels;
        pixels.Should().HaveCount(8);
        pixels.Should().OnlyContain(p => p.UV == 0.6f, "the profile's intensity, on all eight zones");
        pixels.Should().OnlyContain(p => p.R == 0f && p.G == 0f && p.B == 0f && p.White == 0f && p.Amber == 0f, "RGBWA is suppressed");
    }

    [Fact]
    public void UvWithColour_stillOwnsTheUvLevel_butKeepsTheZoneColours()
    {
        var effected = EffectsComposer.WithUv(BarWithZoneUv(), uvIntensity: 0.4f, uvOnlyAmount: 0f);
        var pixels = Render(effected).Pixels;

        pixels.Should().OnlyContain(p => p.UV == 0.4f);
        pixels.Should().Contain(p => p.R > 0f || p.G > 0f || p.B > 0f, "UV rides the colours when the fixture is not UV-only");
        effected.Dimmer.Should().Be(0.3f, "Stage's level stands");
    }

    [Fact]
    public void ABlackedOutBar_rendersZeroEverywhere_whateverUvOrZoneValuesItHeld()
    {
        var frame = Renderer.Render(new RigIntent
        {
            Sequence = 1, ProducedAt = DateTimeOffset.UtcNow,
            Fixtures = new Dictionary<Guid, FixtureIntent> { [RenderedBar.Id] = new FixtureIntent { IsActive = false } },
        }).FixtureFrames.Single(f => f.FixtureId == RenderedBar.Id);

        frame.Dimmer.Should().Be(0f);
        if (frame.Payload is PixelBarPayload dark)
            dark.Pixels.Should().OnlyContain(p => p.R == 0f && p.G == 0f && p.B == 0f && p.White == 0f && p.Amber == 0f && p.UV == 0f);
    }

    [Fact]
    public void RemovingTheUv_leavesTheUnderlyingIntentAsItWas()
    {
        var original = BarWithZoneUv();
        EffectsComposer.WithUv(original, 0.6f, 1f);   // a pure function: the source intent is untouched

        Render(original).Pixels.Select(p => p.UV).Should().Equal(0.9f, 0.1f, 0.7f, 0.3f, 1f, 0f, 0.5f, 0.2f);
        original.SegmentColors!.Should().Contain(c => c != RgbColor.Black);
    }

    [Fact]
    public void AMidFadeUvOnly_scalesColourAndRaisesTheDimmerTogether()
    {
        var half = EffectsComposer.WithUv(BarWithZoneUv(), 0.3f, uvOnlyAmount: 0.5f);

        half.Dimmer.Should().BeApproximately(0.65f, 1e-5f);
        half.SegmentColors![7].Should().Be(RgbColor.Lerp(new RgbColor(1f, 0f, 0.5f), RgbColor.Black, 0.5f));
        half.UV.Should().Be(0.3f);
    }

    // ── Studio's global UV Only ──────────────────────────────────────────

    [Fact]
    public void TheGlobalUvOnlyCheckbox_readsBackWhatACatalogProfileSays()
    {
        UvSelection.IsUvOnly(UvProfiles.PixelBarUv).Should().BeTrue();
        UvSelection.IsUvOnly(UvProfiles.FullRoom).Should().BeTrue();
        foreach (var additive in new[] { UvProfiles.BackdropGlow, UvProfiles.TBarGlow, UvProfiles.WashesGlow })
            UvSelection.IsUvOnly(additive).Should().BeFalse(additive.DisplayName);
        UvSelection.IsUvOnly(new UvProfile()).Should().BeFalse("nothing selected says nothing");
    }

    [Fact]
    public void ChangingUvOnly_neverChangesTheSelection_andSelectingNeverChangesUvOnly()
    {
        string[] selected = ["WL", "L2", "Pixel Bar"];

        UvSelection.UvOnlyNamesFor(selected, uvOnly: true).Should().Equal(selected);
        UvSelection.UvOnlyNamesFor(selected, uvOnly: false).Should().BeEmpty();

        // Build, as the tab does, then edit one side at a time.
        var on  = new UvProfile { FixtureNames = selected, UvOnlyNames = UvSelection.UvOnlyNamesFor(selected, true) };
        var off = on with { UvOnlyNames = UvSelection.UvOnlyNamesFor(on.FixtureNames, false) };
        off.FixtureNames.Should().Equal(selected, "UV Only off leaves the selection as it was");

        string[] fewer = ["WL", "Pixel Bar"];
        var narrowed = on with { FixtureNames = fewer, UvOnlyNames = UvSelection.UvOnlyNamesFor(fewer, UvSelection.IsUvOnly(on)) };
        UvSelection.IsUvOnly(narrowed).Should().BeTrue("deselecting a fixture keeps UV Only on");
        narrowed.UvOnlyNames.Should().Equal(fewer);
    }

    [Fact]
    public void ACatalogProfile_loadedAndRebuilt_matchesItselfForTunedDetection()
    {
        foreach (var p in UvProfiles.All)
        {
            var rebuilt = new UvProfile
            {
                FixtureNames = [.. p.FixtureNames], Intensity = p.Intensity, DarkenSpotAndSpiders = p.DarkenSpotAndSpiders,
                UvOnlyNames = UvSelection.UvOnlyNamesFor(p.FixtureNames, UvSelection.IsUvOnly(p)),
            };
            ProfileValues.SameSettings(p, rebuilt).Should().BeTrue($"{p.DisplayName} must read back unchanged, or it would show as tuned");
        }
    }

    // ── Plumbing ─────────────────────────────────────────────────────────

    [Fact]
    public void UvOnlyNames_areComparedAndEmitted_likeEveryOtherUvField()
    {
        ProfileValues.Equal(UvProfiles.PixelBarUv, UvProfiles.PixelBarUv with { UvOnlyNames = [] }).Should().BeFalse();
        ProfileValues.SameSettings(UvProfiles.PixelBarUv, UvProfiles.PixelBarUv with { Name = "x" }).Should().BeTrue();

        string emitted = ProfileSource.Emit(UvProfiles.PixelBarUv);
        emitted.Should().Contain("UvOnlyNames");
        emitted.Should().Contain("Pixel Bar");
    }
}
