namespace Aurora.Show.Tests;

/// <summary>
/// M1.5 — what Studio's Spatial Path editor stands on: presets and Custom matching, edits that never touch a catalog
/// instance, a preset that changes only the path, ProfileSource export of the whole edited profile, valid ranges, and the
/// diagnostics the live strip draws being the engine's own output. (The editor's view logic — target switching, the ownership
/// notices — needs the WinUI runtime and is checked in the running app; see the plan's §0.6.)
/// </summary>
public sealed class PathStudioTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static FixtureInstance Fx(string n) => Rig.Fixtures.First(f => f.Name == n);
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

    private static ColorPalette Palette => new()
    {
        Primary = new RgbColor(1f, 0f, 0f), Secondary = new RgbColor(0f, 0f, 1f), Accent = new RgbColor(0f, 1f, 0f),
    };

    private static Dictionary<Guid, FixtureIntent> Intents(bool wl = true, bool wr = true, bool bar = true) =>
        Rig.Fixtures.ToDictionary(f => f.Id, f => (f.Name switch { "WL" => wl, "WR" => wr, "Pixel Bar" => bar, _ => false })
            ? new FixtureIntent { IsActive = true, Dimmer = 0.6f, Color = new RgbColor(0.5f, 0.5f, 0.5f) }
            : new FixtureIntent { IsActive = false });

    private static StageProfile Stage() => new()
    {
        Name     = "s",
        Fixtures = new[] { "WL", "WR", "Pixel Bar" }.ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = 0f, MaxIntensity = 0.8f }),
    };

    // ── Presets ──────────────────────────────────────────────────────────

    [Fact]
    public void ThePresetsAndTheCatalogProfiles_areOneDefinition()
    {
        PathPresets.Waves.Select(w => w.Name).Take(3).Should().Equal("Curtain Wave — Forward", "Curtain Wave — Ping-Pong", "Curtain Wave — Rhythmic");
        PathPresets.Waves.Select(w => w.Name).Skip(3).Should().Equal("Converge", "Diverge", "Call & Response — Sequential", "Call & Response — Alternating");

        MotionProfiles.CurtainWaveForward.PathChoreography.Should().BeSameAs(PathPresets.CurtainForward.Settings);
        MotionProfiles.CurtainWavePingPong.PathChoreography.Should().BeSameAs(PathPresets.CurtainPingPong.Settings);
        MotionProfiles.CurtainWaveRhythmic.PathChoreography.Should().BeSameAs(PathPresets.CurtainRhythmic.Settings);
    }

    [Fact]
    public void EveryPreset_isMatchedByItself_andIsValidAsAuthored()
    {
        foreach (var preset in PathPresets.Waves)
        {
            PathPresets.MatchingWave(preset.Settings).Should().BeSameAs(preset);
            PathPatterns.Normalize(preset.Settings).Should().Be(preset.Settings, $"{preset.Name} needs no clamping");
            ProfileValues.Equal(PathPatterns.Normalize(preset.Settings), preset.Settings).Should().BeTrue();
        }
        PathPresets.Waves.Select(w => w.Settings).Distinct().Should().HaveCount(PathPresets.Waves.Count, "each preset is a different gesture");
    }

    [Fact]
    public void EditingAPreset_makesItCustom_andEditingItBackRestoresTheName()
    {
        var preset = PathPresets.CurtainForward;
        var edited = preset.Settings with { Width = preset.Settings.Width + 1 };

        PathPresets.MatchingWave(edited).Should().BeNull("a changed parameter is a Custom wave");
        PathPresets.MatchingWave(edited with { Width = preset.Settings.Width }).Should().BeSameAs(preset);

        // A float that round-trips a slider is not a change.
        PathPresets.MatchingWave(preset.Settings with { StepSeconds = preset.Settings.StepSeconds + 0.0001f }).Should().BeSameAs(preset);
    }

    [Fact]
    public void EditingNeverTouchesTheCatalogInstance()
    {
        var before  = MotionProfiles.CurtainWaveForward.PathChoreography!;
        var snapshot = before with { };                                    // a value copy to compare against

        var edited = before with { Width = 7, Tail = 1, Direction = ProgressionMode.Reverse, Path = PathPresets.ExtendedCurtain.BarFlipped() };
        edited.Should().NotBeSameAs(before);

        ProfileValues.Equal(MotionProfiles.CurtainWaveForward.PathChoreography, snapshot).Should().BeTrue();
        MotionProfiles.CurtainWaveForward.PathChoreography!.Width.Should().Be(2);
        PathPresets.ExtendedCurtain.Nodes.Skip(1).Take(8).Select(n => n.Zone).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
    }

    [Fact]
    public void LoadingAPreset_changesOnlyThePath_andKeepsTheOperatorsRoute()
    {
        // What Studio does on a preset change: the preset's behaviour, the route already chosen, nothing else in the profile.
        var profile = new MotionProfile
        {
            Name = "mine",
            SpiderChoreography = new SpiderChoreographySettings { DensityMax = 5 },
            WashChoreography   = new WashChoreographySettings { Fixtures = ["L1", "L2"], Size = 2 },
            PixelBar           = new PixelBarSettings { Base = new PixelBarBase { Level = 0.3f } },
            Modulation         = [new IntensityModulation { Kind = ModulationKind.Oscillate }],
            PathChoreography   = PathPresets.CurtainForward.Settings with { Path = PathPresets.ExtendedCurtain.BarFlipped() },
        };

        var preset  = PathPresets.CurtainRhythmic;
        var changed = profile with { PathChoreography = preset.Settings with { Path = profile.PathChoreography!.Path } };

        changed.PathChoreography!.Path.Should().BeSameAs(profile.PathChoreography!.Path);
        changed.PathChoreography.Timing.Should().Be(MotionTimingMode.Beat);
        PathPresets.MatchingWave(changed.PathChoreography).Should().BeSameAs(preset, "matching ignores the route");

        changed.SpiderChoreography.Should().BeSameAs(profile.SpiderChoreography);
        changed.WashChoreography.Should().BeSameAs(profile.WashChoreography);
        changed.PixelBar.Should().BeSameAs(profile.PixelBar);
        changed.Modulation.Should().BeSameAs(profile.Modulation);
    }

    [Fact]
    public void SwitchingTheSpiderAndPathSettings_neverLosesEither()
    {
        // The editor holds both and writes each back with `with`; switching the visible target writes neither.
        var spiders = new SpiderChoreographySettings { DensityMin = 2, DensityMax = 6, LensMotion = true };
        var path    = PathPresets.CurtainPingPong.Settings with { Width = 4 };

        var both   = new MotionProfile { Name = "x", SpiderChoreography = spiders, PathChoreography = path };
        var spider = both with { SpiderChoreography = spiders with { DensityMax = 9 } };
        var wave   = spider with { PathChoreography = path with { Tail = 5 } };

        wave.SpiderChoreography!.DensityMax.Should().Be(9);
        wave.SpiderChoreography.LensMotion.Should().BeTrue();
        wave.PathChoreography!.Tail.Should().Be(5);
        wave.PathChoreography.Width.Should().Be(4);

        // Switching the path off keeps its settings in the editor and removes only the profile field.
        (wave with { PathChoreography = null }).SpiderChoreography.Should().BeSameAs(wave.SpiderChoreography);
    }

    // ── Ranges ───────────────────────────────────────────────────────────

    [Fact]
    public void EveryEditorValue_isEitherValid_orNormalisedByTheEngineTheSameWay()
    {
        int nodes = PathPresets.ExtendedCurtain.Nodes.Count;            // the sliders run 1..nodes (Width) and 0..nodes (Tail)
        for (int w = 1; w <= nodes; w++)
        for (int t = 0; t <= nodes; t++)
        foreach (var d in Enum.GetValues<ProgressionMode>())
        foreach (var wrap in new[] { false, true })
        {
            var s = PathPatterns.Normalize(new PathChoreographySettings { Width = w, Tail = t, Direction = d, Wrap = wrap });
            s.Width.Should().Be(w);
            s.Tail.Should().Be(t);
            s.Wrap.Should().Be(wrap && d != ProgressionMode.PingPong, "a ping-pong turns; it never wraps");
        }
    }

    [Fact]
    public void TimingSliders_areInTheRangeTheEngineHonours()
    {
        // 0.25 s .. 4 s per node and 1..8 bars: nothing the editor offers is below the engine's own floor (0.05 s).
        var s = PathPresets.CurtainForward.Settings;
        (s with { StepSeconds = 0.25f }).StepSeconds.Should().BeGreaterThan(0.05f);
        Enum.GetValues<ChaseStepBeats>().Should().Equal(ChaseStepBeats.One, ChaseStepBeats.Two, ChaseStepBeats.Four);
    }

    // ── ProfileSource ────────────────────────────────────────────────────

    [Fact]
    public void ProfileSource_exportsTheWholeEditedProfile_pathAndEverythingElse()
    {
        var edited = new MotionProfile
        {
            Name = "tuned",
            SpiderChoreography = new SpiderChoreographySettings { DensityMax = 5 },
            PixelBar           = new PixelBarSettings { Base = new PixelBarBase { Level = 0.3f } },
            PathChoreography   = PathPresets.ExtendedCurtain.BarFlipped().Let(g => PathPresets.CurtainPingPong.Settings with { Path = g, Width = 3, ColourRate = -1f, Wrap = true }),
        };

        // Collapsed, because alignment padding puts a variable number of spaces before each '='.
        string source = System.Text.RegularExpressions.Regex.Replace(ProfileSource.Emit(edited), @"\s+", " ");

        foreach (var expected in new[]
        {
            "SpiderChoreography", "DensityMax", "PixelBar", "Level", "PathChoreography", "Path =", "Nodes =",
            "Direction = ProgressionMode.PingPong", "Width = 3", "ColourRate = -1.0f", "Background", "Dark", "Timing", "Timer",
        })
            source.Should().Contain(expected);

        source.Should().Contain("new PathNode").And.Contain("Zone");
        source.Count(c => c == '{').Should().Be(source.Count(c => c == '}'), "the emitted C# is balanced");
        source.Should().Contain("Label");
    }

    // ── The strip draws the engine's own output ──────────────────────────

    private static readonly PathChoreographySettings Hop = new()
    {
        Timing = MotionTimingMode.Timer, StepSeconds = 1f, Motion = PixelBarMotion.Stepped, Width = 2, Tail = 2,
        Background = PathBackground.Dark, ColourMode = PathColourMode.Gradient, ColourRate = 1f,
        ColourA = PaletteRole.Primary, ColourB = PaletteRole.Secondary, ColourBlend = PixelBarBlend.Rgb,
    };

    [Fact]
    public void Diagnostics_areNullWhenNoPathPlays_andAppearAndClearWithTheProfile()
    {
        var engine = new MotionEngine();
        engine.PathDiagnostics.Should().BeNull();

        engine.Evolve(new MotionProfile { Name = "p", PathChoreography = Hop }, null, 1f, Intents(), Rig, Palette, Stage());
        engine.PathDiagnostics.Should().NotBeNull();

        engine.Evolve(new MotionProfile { Name = "none" }, null, 1f, Intents(), Rig, Palette, Stage());
        engine.PathDiagnostics.Should().BeNull();

        engine.Evolve(new MotionProfile { Name = "p", PathChoreography = Hop }, null, 1f, Intents(), Rig, Palette, Stage());
        engine.Evolve(null, null, 1f, Intents(), Rig, Palette, Stage());
        engine.PathDiagnostics.Should().BeNull();
    }

    [Fact]
    public void Diagnostics_matchWhatTheEngineActuallyWrote_everyTick()
    {
        var engine  = new MotionEngine();
        var profile = new MotionProfile { Name = "p", PathChoreography = Hop with { Motion = PixelBarMotion.Smooth } };

        for (int i = 0; i < 80; i++)
        {
            var intents = Intents();
            engine.Evolve(profile, null, 0.2f, intents, Rig, Palette, Stage());
            var d = engine.PathDiagnostics!;

            d.Nodes.Should().HaveCount(10);
            d.Heat.Should().HaveCount(10).And.OnlyContain(h => h >= 0f && h <= 1f);

            // The bar: each zone is exactly the wave colour at the heat the strip is told (Dark rests on black).
            var zones = intents[Bar.Id].SegmentColors!;
            for (int z = 0; z < 8; z++)
            {
                var expected = RgbColor.Lerp(RgbColor.Black, d.Colour[1 + z], d.Heat[1 + z]);
                zones[z].R.Should().BeApproximately(expected.R, 1e-4f);
                zones[z].G.Should().BeApproximately(expected.G, 1e-4f);
                zones[z].B.Should().BeApproximately(expected.B, 1e-4f);
            }

            // The washes: lit at heat × what Stage composed (Min 0), colour exactly what the strip shows, off at zero heat.
            foreach (var (name, node) in new[] { ("WL", 0), ("WR", 9) })
            {
                var fi = intents[Fx(name).Id];
                fi.IsActive.Should().Be(d.Heat[node] > 0f);
                if (fi.IsActive)
                {
                    fi.Dimmer.Should().BeApproximately(d.Heat[node] * 0.6f, 1e-4f);
                    fi.Color.Should().Be(d.Colour[node]);
                }
            }

            d.HeadNode.Should().BeInRange(0, 9);
            d.Heat[d.HeadNode].Should().BeGreaterThan(0f, "the head is on a lit node");
        }
    }

    [Fact]
    public void Diagnostics_reportTravelDirection_andAbsentNodes()
    {
        var engine  = new MotionEngine();
        var profile = new MotionProfile { Name = "p", PathChoreography = Hop with { Direction = ProgressionMode.PingPong, Width = 1, Tail = 0 } };

        var travel = new List<int>();
        PathDiagnostics last = null!;
        for (int i = 0; i < 20; i++)
        {
            engine.Evolve(profile, null, 1f, Intents(wl: false), Rig, Palette, Stage());
            last = engine.PathDiagnostics!;
            travel.Add(last.Travel);
        }
        travel.Distinct().Should().BeEquivalentTo(new[] { 1, -1 }, "a ping-pong runs one way and then the other");

        last.Present[0].Should().BeFalse("WL was not lit by Stage");
        last.Heat[0].Should().Be(0f);
        last.Present.Skip(1).Should().OnlyContain(p => p);
        last.HeadNode.Should().NotBe(0, "an absent node is never the head");
    }

    [Fact]
    public void Diagnostics_reachTheOperatorThroughShowStatus()
    {
        var director = new ShowDirector(Rig, seed: 2);
        var t0 = new DateTimeOffset(2026, 11, 1, 20, 0, 0, TimeSpan.Zero);
        director.BuildStatus().Path.Should().BeNull();

        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = MotionProfiles.CurtainWaveForward });
        for (int i = 0; i < 30; i++) director.Tick(new ShowContext { Now = t0.AddMilliseconds(33 * i) });

        var status = director.BuildStatus();
        status.Path.Should().NotBeNull();
        status.Path!.Present.Should().HaveCount(10);

        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = MotionProfiles.AllOff });
        director.Tick(new ShowContext { Now = t0.AddMilliseconds(33 * 31) });
        director.BuildStatus().Path.Should().BeNull();
    }

    // ── Ownership ────────────────────────────────────────────────────────

    [Fact]
    public void APathNamingOnlySomeZones_ownsThoseZones_andLeavesTheOthersOnTheirBase()
    {
        var middle = new PathGeometry { Label = "middle", Nodes = [.. Enumerable.Range(2, 4).Select(z => new PathNode { Fixture = "Pixel Bar", Zone = z })] };
        var profile = new MotionProfile
        {
            Name = "p",
            PixelBar = new PixelBarSettings
            {
                Base      = new PixelBarBase { Source = PixelBarBaseSource.Solid, RoleA = PaletteRole.Secondary, Level = 0.5f },
                Animation = new PixelBarAnimation { Width = 8, Colour = PixelBarColour.Accent, Timing = MotionTimingMode.Timer, StepSeconds = 1f },
            },
            PathChoreography = Hop with { Path = middle, Width = 1, Tail = 0, ColourMode = PathColourMode.Fixed, ColourA = PaletteRole.Primary },
        };

        var engine = new MotionEngine();
        for (int i = 0; i < 8; i++)
        {
            var intents = Intents();
            engine.Evolve(profile, null, 1f, intents, Rig, Palette, Stage());
            var zones = intents[Bar.Id].SegmentColors!;

            foreach (int z in new[] { 0, 1, 6, 7 })
            {
                zones[z].B.Should().BeApproximately(0.5f, 1e-3f, $"zone {z} is not on the path: the Base shows");
                zones[z].G.Should().Be(0f, "and the bar's Accent animation does not run anywhere");
            }
            zones.Should().OnlyContain(c => c.G < 1e-3f);
        }
    }
}
