namespace Aurora.Show.Tests;

/// <summary>
/// Catalog V1 (experimental): structure, safety and the defining behaviour of representative Vibes. It replaces
/// the vanilla-catalog identity tests (the vanilla names, Ids and bindings are preserved in
/// <c>Specs.Reference/Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md</c> and by the tag <c>aurora-pre-vibe-redesign</c>).
/// Everything here runs with no audio, so beat-timed behaviour is on its timer fallback.
/// </summary>
public sealed class CatalogV1Tests
{
    private static readonly string[] Sunset =
        ["ImmersiveGlow", "ColorContrast", "LivingGradient", "IslandsOfLight", "BreathingAtmosphere", "CurtainSerenity", "TheInvitation", "MusicalUndercurrent"];
    private static readonly string[] Moonlight =
        ["DiscoSpark", "DeepGroove", "RhythmExchange", "LiquidMotion", "FindingTheGroove", "FloatingBeams", "DiscoCelebration", "ImmersiveClub"];
    private static readonly string[] Starbound =
        ["RhythmMachine", "ChaseMania", "KineticEnergy", "ColorExplosion", "SpiderSymphony", "LaserDimension", "PixelMayhem", "ShadowStrike"];
    private static readonly string[] Afterglow =
        ["DarkEnergy", "FestiveDance", "MidnightDisco", "GentleLanding", "FadingRhythm", "AfterhoursDrift", "SoftConversation", "AllBlack"];

    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private const int TickMs = 33;

    private static IReadOnlyList<VibeDefinition> All =>
        [.. SunsetVibes.All, .. MoonlightVibes.All, .. StarboundVibes.All, .. AfterglowVibes.All];

    private static VibeDefinition Vibe(string name) => All.Single(v => v.Name == name);

    private static FixtureInstance Fx(string name) => Rig.Fixtures.Single(f => f.Name == name);

    private static ShowDirector Start(string vibe, int seed = 1)
    {
        var d = new ShowDirector(Rig, seed);
        d.SetVibeFromAnyPhase(vibe);
        return d;
    }

    /// <summary>Runs <paramref name="ticks"/> ticks from tick <paramref name="from"/>, handing each intent to <paramref name="each"/>.</summary>
    private static int Run(ShowDirector d, int from, int ticks, Action<RigIntent, int> each)
    {
        for (int i = from; i < from + ticks; i++)
            each(d.Tick(new ShowContext { Now = T0.AddMilliseconds(i * (long)TickMs) }), i);
        return from + ticks;
    }

    private const int Settle = 3000;   // ~100 s: past every blend in the catalog

    // ── Structure ────────────────────────────────────────────────────────────────

    [Fact]
    public void FourPhases_inOrder_eachWithTheDesignedEightVibes()
    {
        Phases.All.Select(p => p.Phase).Should().Equal(PartyPhase.Sunset, PartyPhase.Moonlight, PartyPhase.Starbound, PartyPhase.Afterglow);
        SunsetVibes.All.Select(v => v.Name).Should().Equal(Sunset);
        MoonlightVibes.All.Select(v => v.Name).Should().Equal(Moonlight);
        StarboundVibes.All.Select(v => v.Name).Should().Equal(Starbound);
        AfterglowVibes.All.Select(v => v.Name).Should().Equal(Afterglow);
        All.Should().HaveCount(32);
    }

    [Fact]
    public void IdsAndNames_areUnique_andDisplayNamesAreSet()
    {
        All.Select(v => v.Id).Should().OnlyHaveUniqueItems();
        All.Select(v => v.Name).Should().OnlyHaveUniqueItems();
        All.Select(v => v.DisplayName).Should().OnlyHaveUniqueItems().And.OnlyContain(n => !string.IsNullOrWhiteSpace(n));
    }

    [Fact]
    public void DisplayNames_matchTheApprovedCatalog()
    {
        All.Select(v => v.DisplayName).Should().Equal(
            "Immersive Glow", "Color Contrast", "Living Gradient", "Islands of Light", "Breathing Atmosphere", "Curtain Serenity", "The Invitation", "Musical Undercurrent",
            "Disco Spark", "Deep Groove", "Rhythm Exchange", "Liquid Motion", "Finding the Groove", "Floating Beams", "Disco Celebration", "Immersive Club",
            "Rhythm Machine", "Chase Mania", "Kinetic Energy", "Color Explosion", "Spider Symphony", "Laser Dimension", "Pixel Mayhem", "Shadow Strike",
            "Dark Energy", "Festive Dance", "Midnight Disco", "Gentle Landing", "Fading Rhythm", "Afterhours Drift", "Soft Conversation", "All Black");
    }

    [Fact]
    public void EveryDefaultVibe_existsInItsOwnPhase()
    {
        foreach (var phase in Phases.All)
        {
            phase.Vibes.Select(v => v.Name).Should().Contain(phase.DefaultVibeName);
            VibeCatalog.GetDefault(phase.Phase).Name.Should().Be(phase.DefaultVibeName);
        }
        Phases.All.Select(p => p.DefaultVibeName).Should().Equal("ImmersiveGlow", "DiscoSpark", "RhythmMachine", "FestiveDance");
    }

    [Fact]
    public void EveryProfileReference_isAMemberOfItsCatalogList()
    {
        foreach (var v in All)
        {
            ColorProfiles.All.Should().Contain(v.Color, v.Name);
            StageProfiles.All.Should().Contain(v.Stage, v.Name);
            MotionProfiles.All.Should().Contain(v.Motion, v.Name);
            TransitionProfiles.All.Should().Contain(v.Transition, v.Name);
            EffectsProfiles.All.Should().Contain(v.Effects, v.Name);
        }
    }

    [Fact]
    public void ProfileNames_areUniqueWithinEachCatalog()
    {
        ColorProfiles.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        StageProfiles.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        MotionProfiles.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        TransitionProfiles.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        EffectsProfiles.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void ProfilesTheCatalogReusesAreSharedByReference_notDuplicated()
    {
        // Reuse is genuine: far fewer distinct profiles than the 160 a per-Vibe catalog would hold.
        All.Select(v => v.Color).Distinct().Count().Should().BeLessThan(20);
        All.Select(v => v.Transition).Distinct().Count().Should().BeLessThan(20);
        All.Select(v => v.Stage).Distinct().Count().Should().Be(32 - All.Count(v => v.Stage == StageProfiles.BackdropOnly));
    }

    // ── Rig and safety ───────────────────────────────────────────────────────────

    [Fact]
    public void Stage_namesOnlyActiveRigLightingFixtures_neverSpiderCLasersOrHaze()
    {
        var allowed = new[] { "WL", "WR", "L1", "L2", "R1", "R2", "Spot", "Spider L", "Spider R", "Pixel Bar" };
        foreach (var v in All)
        {
            v.Stage.Fixtures.Keys.Should().OnlyContain(k => allowed.Contains(k), v.Name);
            v.Stage.Fixtures.Keys.Should().NotContain(["Spider C", "Laser F", "Laser B", "Haze"], v.Name);
        }
    }

    [Fact]
    public void Motion_namesOnlyRigFixtures_andNeverTheRetiredCurtainScope()
    {
        var names = Rig.Fixtures.Select(f => f.Name).ToHashSet();
        foreach (var v in All)
        {
            v.Motion.SpiderMovement?.Keys.Should().NotContain(FixtureGroup.Curtain, v.Name);
            v.Motion.SpiderLensAnimation?.Keys.Should().NotContain(FixtureGroup.Curtain, v.Name);
            if (v.Motion.WashChoreography is { } w) w.Fixtures.Should().OnlyContain(f => names.Contains(f), v.Name);
            foreach (var m in v.Motion.Modulation ?? []) m.FixtureNames.Should().OnlyContain(f => names.Contains(f), v.Name);
        }
        names.Should().NotContain("Spider C");
    }

    [Fact]
    public void NoVibe_authorsBaselineLaser_andTheLaserDimensionProfileUsesVerifiedShapes()
    {
        All.Where(v => v.Effects.FrontLaser != null || v.Effects.BackLaser != null).Should().BeEmpty();
        Vibe("LaserDimension").Effects.Should().BeSameAs(EffectsProfiles.Standard);
        EffectsProfiles.All.Should().Contain(EffectsProfiles.LaserDimension, "the operator still picks it from Live");

        var known = LaserContentCatalog.GeometryPatterns.Select(p => p.Name).ToHashSet();
        foreach (var laser in new[] { EffectsProfiles.LaserDimension.FrontLaser!, EffectsProfiles.LaserDimension.BackLaser! })
        {
            laser.BankA.Mode.Should().Be(LaserContentMode.GeometryShuffle);
            laser.BankB.Should().BeNull();
            laser.BankA.GeometryShuffle!.Shapes.Should().OnlyContain(s => known.Contains(s));
            laser.BankA.GeometryShuffle!.Shapes.Should().NotContain(["Circle Segmented", "Circle Quartered", "Circle Dotted", "Circle Fine", "Circle Solid",
                "Circle Bright", "Circle Bright Fine", "Circle Small", "Circle Sixths"], "unconfirmed shapes are not used");
            laser.BankA.Rotation.Should().NotBe(LaserMotion.Fast);
            laser.BankA.Drift.Should().NotBe(LaserMotion.Fast);
        }
    }

    [Fact]
    public void NoVibe_activatesUvStrobeHazeOrLasers()
    {
        foreach (var v in All)
        {
            var d = Start(v.Name);
            Run(d, 0, 1800, (intent, _) =>
            {
                foreach (var f in Rig.Fixtures)
                {
                    var fi = intent.Fixtures[f.Id];
                    fi.UV.Should().Be(0f, $"{v.Name}: {f.Name} UV");
                    fi.Strobe.Should().Be(0f, $"{v.Name}: {f.Name} strobe");
                    if (f.Name == "Haze") (fi.Atmosphere?.Pump ?? 0f).Should().Be(0f, $"{v.Name}: haze pump");
                    if (f.Name.StartsWith("Laser")) fi.Laser.Should().BeNull($"{v.Name}: {f.Name}");
                }
            });
        }
    }

    [Fact]
    public void FixturesStageDoesNotName_stayInactive_onceTheVibeHasSettled()
    {
        foreach (var v in All)
        {
            var d = Start(v.Name);
            int t = Run(d, 0, Settle, (_, _) => { });
            Run(d, t, 900, (intent, _) =>
            {
                foreach (var f in Rig.Fixtures.Where(f => f.Name is "WL" or "WR" or "L1" or "L2" or "R1" or "R2" or "Spot" or "Spider L" or "Spider R" or "Pixel Bar"))
                    if (!v.Stage.Fixtures.ContainsKey(f.Name))
                        intent.Fixtures[f.Id].IsActive.Should().BeFalse($"{v.Name}: {f.Name} is not in its Stage profile");
            });
        }
    }

    [Fact]
    public void EveryIntent_isInRange_andPixelBarIsAlwaysEightZones()
    {
        foreach (var v in All)
        {
            var d = Start(v.Name);
            Run(d, 0, 2400, (intent, i) =>
            {
                if (i == 600) d.ForceNextLook();
                foreach (var f in Rig.Fixtures)
                {
                    var fi = intent.Fixtures[f.Id];
                    string who = $"{v.Name}/{f.Name}@{i}";
                    fi.Dimmer.Should().BeInRange(0f, 1f, who);
                    float.IsNaN(fi.Dimmer).Should().BeFalse(who);
                    foreach (var c in new[] { fi.Color }.Concat(fi.SegmentColors ?? []))
                    {
                        c.R.Should().BeInRange(0f, 1f, who); c.G.Should().BeInRange(0f, 1f, who); c.B.Should().BeInRange(0f, 1f, who);
                    }
                    if (fi.SpiderMotion is { } m) { m.TiltA.Should().BeInRange(-1f, 1f, who); m.TiltB.Should().BeInRange(-1f, 1f, who); }
                    if (f.Name == "Pixel Bar" && fi.IsActive && v.Motion.PixelBar is not null)
                        fi.SegmentColors.Should().NotBeNull(who).And.HaveCount(8, who);
                }
            });
        }
    }

    [Fact]
    public void WorstCaseBrightness_risesThroughTheEvening_andPeaksInStarbound()
    {
        var budget = new RoomBrightnessBudget { Enabled = true };
        float total = RoomBrightnessModel.TotalWeight(Rig, budget);
        float Worst(VibeDefinition v) => v.Stage.Fixtures.Where(kv => kv.Value.Enabled)
            .Sum(kv => RoomBrightnessModel.WeightOf(Rig.Fixtures.First(f => f.Name == kv.Key), budget) * Math.Min(kv.Value.MaxIntensity, kv.Value.Ceiling)) / total;

        float sunset = SunsetVibes.All.Average(Worst), moonlight = MoonlightVibes.All.Average(Worst);
        float starbound = StarboundVibes.All.Average(Worst), afterglow = AfterglowVibes.All.Average(Worst);

        sunset.Should().BeLessThan(moonlight);
        moonlight.Should().BeLessThan(starbound);
        afterglow.Should().BeLessThan(starbound);
        Worst(Vibe("RhythmMachine")).Should().BeGreaterThan(Worst(Vibe("ImmersiveGlow")) * 2f, "Starbound peaks must be clearly above Sunset's glow");
    }

    // ── Defining behaviour of representative Vibes ───────────────────────────────

    [Fact]
    public void ImmersiveGlow_litsAllSixWashesAndTheBar_withSpidersAndSpotDark()
    {
        var d = Start("ImmersiveGlow");
        int t = Run(d, 0, Settle, (_, _) => { });
        Run(d, t, 300, (intent, _) =>
        {
            foreach (var n in new[] { "WL", "WR", "L1", "L2", "R1", "R2", "Pixel Bar" }) intent.Fixtures[Fx(n).Id].IsActive.Should().BeTrue(n);
            foreach (var n in new[] { "Spot", "Spider L", "Spider R" }) intent.Fixtures[Fx(n).Id].IsActive.Should().BeFalse(n);
        });
    }

    [Fact]
    public void CurtainSerenity_isCurtainOnly_withTheTBarsDark()
    {
        var d = Start("CurtainSerenity");
        int t = Run(d, 0, Settle, (_, _) => { });
        Run(d, t, 300, (intent, _) =>
        {
            foreach (var n in new[] { "WL", "WR", "Pixel Bar" }) intent.Fixtures[Fx(n).Id].IsActive.Should().BeTrue(n);
            foreach (var n in new[] { "L1", "L2", "R1", "R2", "Spot", "Spider L", "Spider R" }) intent.Fixtures[Fx(n).Id].IsActive.Should().BeFalse(n);
        });
    }

    [Fact]
    public void ColorContrast_dealsThreeRolesToThreeRegions()
    {
        var d = Start("ColorContrast");
        int t = Run(d, 0, Settle, (_, _) => { });
        Run(d, t, 5, (intent, _) =>
        {
            var palette = d.GetCurrentPalette()!.Value.Palette;
            intent.Fixtures[Fx("WL").Id].Color.Should().Be(palette.Primary);
            intent.Fixtures[Fx("L1").Id].Color.Should().Be(palette.Secondary);
            intent.Fixtures[Fx("R2").Id].Color.Should().Be(palette.Accent);
            new[] { palette.Primary, palette.Secondary, palette.Accent }.Distinct().Should().HaveCount(3);
        });
    }

    [Fact]
    public void IslandsOfLight_neverLightsMoreThanTwoWashesAtOnce_andMovesOn()
    {
        var d = Start("IslandsOfLight");
        int t = Run(d, 0, Settle, (_, _) => { });
        var seen = new HashSet<string>();
        Run(d, t, 3000, (intent, _) =>
        {
            var lit = new[] { "WL", "WR", "L1", "L2", "R1", "R2" }.Where(n => intent.Fixtures[Fx(n).Id].IsActive).ToList();
            lit.Count.Should().BeLessThanOrEqualTo(2);
            seen.Add(string.Join(",", lit));
        });
        seen.Count.Should().BeGreaterThanOrEqualTo(3, "the islands take turns (outer, backdrop, inner pairs)");
    }

    [Fact]
    public void BreathingAtmosphere_swingsLevelSmoothly_withBackdropAndTBarsInAntiphase()
    {
        var d = Start("BreathingAtmosphere");
        int t = Run(d, 0, Settle, (_, _) => { });
        var wl = new List<float>(); var l1 = new List<float>();
        Run(d, t, 600, (intent, _) => { wl.Add(intent.Fixtures[Fx("WL").Id].Dimmer); l1.Add(intent.Fixtures[Fx("L1").Id].Dimmer); });

        (wl.Max() - wl.Min()).Should().BeGreaterThan(0.1f, "the backdrop breathes");
        wl.Zip(wl.Skip(1), (a, b) => Math.Abs(a - b)).Max().Should().BeLessThan(0.02f, "continuous, never a step");
        Correlation(wl, l1).Should().BeLessThan(-0.5f, "T-bars breathe against the backdrop");
    }

    [Fact]
    public void LivingGradient_putsAMovingMultiColourFieldOnTheBar()
    {
        var d = Start("LivingGradient");
        int t = Run(d, 0, Settle, (_, _) => { });
        var snapshots = new List<string>();
        Run(d, t, 1500, (intent, i) =>
        {
            var seg = intent.Fixtures[Fx("Pixel Bar").Id].SegmentColors!;
            seg.Should().HaveCount(8);
            seg.Distinct().Count().Should().BeGreaterThan(3, "a gradient, not one colour");
            if (i % 300 == 0) snapshots.Add(string.Join("|", seg));
        });
        snapshots.Distinct().Count().Should().BeGreaterThan(1, "the gradient drifts");
    }

    [Fact]
    public void DiscoSpark_isTheSpotsRoom_withASparklingBar()
    {
        var d = Start("DiscoSpark");
        int t = Run(d, 0, Settle, (_, _) => { });
        var frames = new HashSet<string>();
        Run(d, t, 900, (intent, _) =>
        {
            var spot = intent.Fixtures[Fx("Spot").Id].Dimmer;
            foreach (var n in new[] { "WL", "WR", "L1", "R2" }) spot.Should().BeGreaterThan(intent.Fixtures[Fx(n).Id].Dimmer, n);
            frames.Add(string.Join("|", intent.Fixtures[Fx("Pixel Bar").Id].SegmentColors!));
        });
        frames.Count.Should().BeGreaterThan(5, "random zones sparkle");
    }

    [Fact]
    public void RhythmExchange_takesTurnsBetweenTheLeftAndRightWashes()
    {
        var d = Start("RhythmExchange");
        int t = Run(d, 0, Settle, (_, _) => { });
        bool leftOnly = false, rightOnly = false;
        Run(d, t, 1800, (intent, _) =>
        {
            bool left  = new[] { "WL", "L1", "L2" }.All(n => intent.Fixtures[Fx(n).Id].IsActive);
            bool right = new[] { "R1", "R2", "WR" }.All(n => intent.Fixtures[Fx(n).Id].IsActive);
            (left && right).Should().BeFalse("only one side at a time");
            leftOnly |= left; rightOnly |= right;
        });
        (leftOnly && rightOnly).Should().BeTrue();
    }

    [Fact]
    public void FloatingBeams_sweepsSlowly_andKineticEnergySweepsFarWiderAndFaster()
    {
        (float Span, float MaxStep) Sweep(string name)
        {
            var d = Start(name);
            int t = Run(d, 0, Settle, (_, _) => { });
            var tilt = new List<float>();
            Run(d, t, 900, (intent, _) => tilt.Add(intent.Fixtures[Fx("Spider L").Id].SpiderMotion!.Value.TiltA));
            return (tilt.Max() - tilt.Min(), tilt.Zip(tilt.Skip(1), (a, b) => Math.Abs(a - b)).Max());
        }

        var floating = Sweep("FloatingBeams"); var kinetic = Sweep("KineticEnergy");
        floating.Span.Should().BeGreaterThan(0.2f);
        kinetic.Span.Should().BeGreaterThan(floating.Span * 1.5f);
        kinetic.MaxStep.Should().BeGreaterThan(floating.MaxStep);
    }

    [Fact]
    public void SpiderSymphony_isTheOnlyGenerativeChoreography_andItKeepsChanging()
    {
        var d = Start("SpiderSymphony");
        int t = Run(d, 0, Settle, (_, _) => { });
        var frames = new HashSet<string>();
        Run(d, t, 3000, (intent, _) => frames.Add(string.Join("|", intent.Fixtures[Fx("Spider L").Id].SegmentColors ?? [])
                                                  + string.Join("|", intent.Fixtures[Fx("Spider R").Id].SegmentColors ?? [])));
        frames.Count.Should().BeGreaterThan(8, "generative choreography never settles to one picture");
    }

    [Fact]
    public void LaserDimension_isANearDarkRoomWithDarkLasers_untilTheOperatorPicksContent()
    {
        var d = Start("LaserDimension");
        int t = Run(d, 0, Settle, (_, _) => { });
        Run(d, t, 300, (intent, _) =>
        {
            intent.Fixtures[Fx("Laser F").Id].Laser.Should().BeNull();
            intent.Fixtures[Fx("Laser B").Id].Laser.Should().BeNull();
            foreach (var n in new[] { "L1", "L2", "R1", "R2", "Spot", "Spider L", "Spider R", "Pixel Bar" })
                intent.Fixtures[Fx(n).Id].IsActive.Should().BeFalse(n);
            intent.Fixtures[Fx("WL").Id].Dimmer.Should().BeLessThan(0.1f);
        });
    }

    [Fact]
    public void LaserDimension_projectsBothLasers_whenTheOperatorPicksItsContent()
    {
        var d = Start("LaserDimension");
        d.SetProfileOverrides(new ProfileOverrides { Effects = EffectsProfiles.LaserDimension });
        RigIntent last = null!;
        Run(d, 0, 300, (intent, _) => last = intent);

        foreach (var n in new[] { "Laser F", "Laser B" })
        {
            last.Fixtures[Fx(n).Id].Laser.Should().NotBeNull(n);
            last.Fixtures[Fx(n).Id].IsActive.Should().BeTrue(n);
        }
    }

    [Fact]
    public void PixelMayhem_animatesTheBarEveryFewTicks_whileTheWashesStayFaint()
    {
        var d = Start("PixelMayhem");
        int t = Run(d, 0, Settle, (_, _) => { });
        var frames = new List<string>();
        Run(d, t, 900, (intent, _) =>
        {
            frames.Add(string.Join("|", intent.Fixtures[Fx("Pixel Bar").Id].SegmentColors!));
            intent.Fixtures[Fx("WL").Id].Dimmer.Should().BeLessThan(0.2f);
        });
        frames.Distinct().Count().Should().BeGreaterThan(15);
    }

    [Fact]
    public void ShadowStrike_fallsToBlack_betweenHits()
    {
        var d = Start("ShadowStrike");
        int t = Run(d, 0, Settle, (_, _) => { });
        var dim = new List<float>();
        Run(d, t, 1800, (intent, _) => dim.Add(intent.Fixtures[Fx("L1").Id].Dimmer));
        dim.Min().Should().BeLessThan(0.05f, "darkness between hits");
        dim.Max().Should().BeGreaterThan(0.3f, "sharp accents");
    }

    [Fact]
    public void FestiveDance_hasNoDarkFloor_noStrobe_noLasers()
    {
        var d = Start("FestiveDance");
        int t = Run(d, 0, Settle, (_, _) => { });
        Run(d, t, 1800, (intent, _) =>
        {
            foreach (var n in new[] { "WL", "WR", "L1", "L2", "R1", "R2" })
            {
                intent.Fixtures[Fx(n).Id].IsActive.Should().BeTrue(n);
                intent.Fixtures[Fx(n).Id].Dimmer.Should().BeGreaterThan(0.2f, n);
            }
            intent.Fixtures[Fx("Laser F").Id].Laser.Should().BeNull();
            intent.Fixtures[Fx("Laser B").Id].Laser.Should().BeNull();
            intent.Fixtures[Fx("Pixel Bar").Id].Strobe.Should().Be(0f);
        });
    }

    [Fact]
    public void SoftConversation_holdsAStableLevel()
    {
        var d = Start("SoftConversation");
        int t = Run(d, 0, Settle, (_, _) => { });
        var l1 = new List<float>();
        Run(d, t, 1200, (intent, _) => l1.Add(intent.Fixtures[Fx("L1").Id].Dimmer));
        (l1.Max() - l1.Min()).Should().BeLessThan(0.02f);
    }

    // ── All Black ────────────────────────────────────────────────────────────────

    private static readonly string[] BlackFixtures = ["WL", "WR", "L1", "L2", "R1", "R2", "Pixel Bar"];

    private static ShowDirector SettledAllBlack(out int tick)
    {
        var d = Start("AllBlack");
        tick = Run(d, 0, Settle, (_, _) => { });
        return d;
    }

    [Fact]
    public void AllBlack_leavesWashesAndBarLitInBlack_withRoomForUvTakeover()
    {
        var d = SettledAllBlack(out int t);
        Run(d, t, 60, (intent, _) =>
        {
            foreach (var n in BlackFixtures)
            {
                var fi = intent.Fixtures[Fx(n).Id];
                fi.IsActive.Should().BeTrue(n);
                fi.Color.Should().Be(RgbColor.Black, n);
                (fi.SegmentColors ?? []).Should().OnlyContain(c => c == RgbColor.Black, n);
                fi.Dimmer.Should().BeGreaterThan(0f, n);
                fi.UV.Should().Be(0f, n);
            }
            foreach (var n in new[] { "Spot", "Spider L", "Spider R" }) intent.Fixtures[Fx(n).Id].IsActive.Should().BeFalse(n);
            intent.Fixtures[Fx("Laser F").Id].Laser.Should().BeNull();
            intent.Fixtures[Fx("Laser B").Id].Laser.Should().BeNull();
        });
        AllBlackVibe().Motion.Should().BeSameAs(MotionProfiles.AllOff);
    }

    private static VibeDefinition AllBlackVibe() => Vibe("AllBlack");

    [Fact]
    public void AllBlack_renders_zeroRgbla_throughTheRealWashRenderer()
    {
        var d = SettledAllBlack(out int t);
        RigIntent last = null!;
        Run(d, t, 5, (intent, _) => last = intent);

        var frame = RigService.CreateDefault().Render(last);
        foreach (var n in new[] { "WL", "WR", "L1", "L2", "R1", "R2" })
        {
            var p = (WashPayload)frame.FixtureFrames.First(f => f.FixtureId == Fx(n).Id).Payload!;
            (p.R, p.G, p.B, p.Lime, p.Amber, p.UV).Should().Be((0f, 0f, 0f, 0f, 0f, 0f), n);
        }
    }

    [Fact]
    public void AllBlack_isReachedByTheNormalSmoothBlend_notByBlackout()
    {
        AllBlackVibe().Transition.Should().BeSameAs(TransitionProfiles.BlackFade);
        TransitionProfiles.BlackFade.BlendDuration.Should().BeGreaterThan(0f);

        var d = Start("ColorContrast");
        int t = Run(d, 0, Settle, (_, _) => { });
        d.SetVibeFromAnyPhase("AllBlack");
        var dimmer = new List<float>();
        Run(d, t, 400, (intent, _) =>
        {
            var wl = intent.Fixtures[Fx("WL").Id];
            dimmer.Add(wl.Color.R + wl.Color.G + wl.Color.B);
        });
        dimmer.First().Should().BeGreaterThan(0.1f, "starts from the previous colour");
        dimmer.Last().Should().Be(0f);
        dimmer.Zip(dimmer.Skip(1), (a, b) => a - b).Min().Should().BeGreaterThan(-0.05f, "a fade, not a flicker");
        dimmer.Distinct().Count().Should().BeGreaterThan(10, "the blend passes through intermediate levels");
    }

    [Fact]
    public void AllBlack_allowsFullRoomUv_andManualLasers()
    {
        var d = SettledAllBlack(out int t);
        d.SetUvProfile(UvProfiles.FullRoom);
        d.SetProfileOverrides(new ProfileOverrides { Effects = EffectsProfiles.FrontLaserClipShuffle });
        RigIntent last = null!;
        Run(d, t, 90, (intent, _) => last = intent);

        foreach (var n in BlackFixtures)
            last.Fixtures[Fx(n).Id].UV.Should().BeGreaterThan(0f, n);
        last.Fixtures[Fx("Laser F").Id].Laser.Should().NotBeNull();
        last.Fixtures[Fx("Laser F").Id].IsActive.Should().BeTrue();
        last.Fixtures[Fx("WL").Id].Color.Should().Be(RgbColor.Black);
    }

    [Fact]
    public void LeavingAllBlack_restoresNormalLighting()
    {
        var d = SettledAllBlack(out int t);
        d.SetVibeFromAnyPhase("ImmersiveGlow");
        RigIntent last = null!;
        Run(d, t, Settle, (intent, _) => last = intent);
        var c = last.Fixtures[Fx("WL").Id].Color;
        (c.R + c.G + c.B).Should().BeGreaterThan(0.2f);
        last.Fixtures[Fx("WL").Id].Dimmer.Should().BeGreaterThan(0.1f);
    }

    // ── Determinism ──────────────────────────────────────────────────────────────

    [Fact]
    public void EveryVibe_isDeterministic_forAGivenSeed()
    {
        foreach (var v in All)
            GoldenRegressionTests.RunScript(0, v, All[(All.ToList().IndexOf(v) + 7) % 32], Rig, new ColorProfile { Name = "tuned" })
                .Should().Be(GoldenRegressionTests.RunScript(0, v, All[(All.ToList().IndexOf(v) + 7) % 32], Rig, new ColorProfile { Name = "tuned" }), v.Name);
    }

    private static float Correlation(IReadOnlyList<float> a, IReadOnlyList<float> b)
    {
        float ma = a.Average(), mb = b.Average(), num = 0, da = 0, db = 0;
        for (int i = 0; i < a.Count; i++) { num += (a[i] - ma) * (b[i] - mb); da += (a[i] - ma) * (a[i] - ma); db += (b[i] - mb) * (b[i] - mb); }
        return da == 0 || db == 0 ? 0f : num / MathF.Sqrt(da * db);
    }
}
