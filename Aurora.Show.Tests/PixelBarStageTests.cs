namespace Aurora.Show.Tests;

/// <summary>
/// M1 — Stage support for the Pixel Bar: it is one fixture to Stage (participation, envelope, ceiling, one
/// palette role), Motion's intensity modulation reaches it by name with no special case, and what its eight
/// zones show is a solid colour until Motion is given something to say about it.
/// </summary>
public sealed class PixelBarStageTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.Name == "Pixel Bar");
    private const float Tol = 0.002f;

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    private static StageProfile Stage(StageFixtureRules rules) => new()
    {
        Name     = "bar",
        Fixtures = new Dictionary<string, StageFixtureRules> { ["Pixel Bar"] = rules },
    };

    private static StageFixtureState StateOf(StageFixtureRules rules, int seed = 1) =>
        new StageEngine(new Random(seed)).Plan(Stage(rules), Rig).Fixtures[Bar.Id];

    // ── Stage: one fixture ─────────────────────────────────────────────────

    [Fact]
    public void AnEnabledBar_isActive_atItsFixedBaseline()
    {
        var state = StateOf(new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.8f, Baseline = 0.6f });

        state.IsActive.Should().BeTrue();
        state.Intensity.Should().BeApproximately(0.6f, Tol);
    }

    [Fact]
    public void ADisabledOrUnlistedBar_isInactive()
    {
        StateOf(new() { Enabled = false, MinIntensity = 1f, MaxIntensity = 1f }).IsActive.Should().BeFalse();

        new StageEngine(new Random(1)).Plan(new StageProfile { Name = "none" }, Rig)
            .Fixtures[Bar.Id].IsActive.Should().BeFalse("no entry means dark - no implicit participation");
    }

    [Fact]
    public void Random_staysInsideMinMax_andTheCeilingClampsDown()
    {
        var rules = new StageFixtureRules
        {
            Enabled = true, MinIntensity = 0.3f, MaxIntensity = 0.9f, Ceiling = 0.5f, Behavior = StageIntensityBehavior.Random,
        };

        for (int seed = 0; seed < 200; seed++)
            StateOf(rules, seed).Intensity.Should().BeInRange(0.3f, 0.5f + Tol, $"seed {seed}");
    }

    [Fact]
    public void ACeilingBelowTheBaseline_winsOverIt()
    {
        StateOf(new() { Enabled = true, MinIntensity = 0f, MaxIntensity = 1f, Baseline = 0.9f, Ceiling = 0.4f })
            .Intensity.Should().BeApproximately(0.4f, Tol);
    }

    [Theory]
    [InlineData(1f, 0f, 0f, PaletteRole.Primary)]
    [InlineData(0f, 1f, 0f, PaletteRole.Secondary)]
    [InlineData(0f, 0f, 1f, PaletteRole.Accent)]
    public void ColourWeights_chooseThePaletteRole_theBarWears(float p, float s, float a, PaletteRole expected)
    {
        var engine = new StageEngine(new Random(1));
        var composition = engine.Plan(Stage(new()
        {
            Enabled = true, MinIntensity = 1f, MaxIntensity = 1f,
            ColorWeights = new ColorWeights { Primary = p, Secondary = s, Accent = a },
        }), Rig);

        var (colors, _, _, segments) = engine.BuildColorMap(composition, Palette, Rig);

        colors[Bar.Id].Should().Be(StageEngine.ResolveRole(expected, Palette));
        segments.Should().NotContainKey(Bar.Id, "Stage gives the bar one colour; zone colour is Motion's");
    }

    [Fact]
    public void StageNeverGivesTheBar_perLensRoles()
    {
        // Studio hides the Spider-only Lens Roles section for the bar, and a profile that names it carries none.
        StateOf(new() { Enabled = true, MinIntensity = 1f, MaxIntensity = 1f }).LensRoles.Should().BeNull();
    }

    // ── Show + Rig: a solid colour across all eight zones ──────────────────

    [Fact]
    public void EnablingTheBar_throughShowAndRig_lightsAllEightZonesWithOneColour()
    {
        var director = new ShowDirector(Rig, 1);
        director.SetVibeFromAnyPhase(SunsetVibes.All[0].Name);
        director.SetProfileOverrides(new ProfileOverrides
        {
            Stage = Stage(new()
            {
                Enabled = true, MinIntensity = 0.8f, MaxIntensity = 0.8f,
                ColorWeights = new ColorWeights { Primary = 0f, Secondary = 1f, Accent = 0f },
            }),
        });

        RigIntent intent = null!;
        var t0 = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < 60; i++) intent = director.Tick(new ShowContext { Now = t0.AddMilliseconds(i * 33L) });

        var fi = intent.Fixtures[Bar.Id];
        fi.IsActive.Should().BeTrue();
        fi.Dimmer.Should().BeApproximately(0.8f, Tol);
        fi.SegmentColors.Should().BeNull("Stage writes one colour");
        fi.Color.Should().NotBe(RgbColor.Black);

        var frame = RigService.CreateDefault().Render(intent).FixtureFrames.Single(f => f.FixtureId == Bar.Id);
        var pixels = ((PixelBarPayload)frame.Payload!).Pixels;
        pixels.Should().HaveCount(8);
        pixels.Distinct().Should().HaveCount(1, "all eight zones carry the same colour");
        (pixels[0].R + pixels[0].G + pixels[0].B + pixels[0].White + pixels[0].Amber).Should().BeGreaterThan(0f);
        frame.Dimmer.Should().BeApproximately(0.8f, Tol);
    }

    // ── Motion: intensity modulation reaches the bar by name ───────────────

    private static Dictionary<Guid, FixtureIntent> LitBar(float level) =>
        Rig.Fixtures.ToDictionary(f => f.Id, f => f.Id == Bar.Id
            ? new FixtureIntent { IsActive = true, Dimmer = level, Color = Palette.Primary }
            : new FixtureIntent { IsActive = false });

    private static StageProfile BarBand(float min, float max, float ceiling = 1f) =>
        Stage(new() { Enabled = true, MinIntensity = min, MaxIntensity = max, Ceiling = ceiling });

    private static FixtureIntent Modulate(IntensityModulation rule, float level, float dt, StageProfile stage, AudioSnapshot? audio = null)
    {
        var intents = LitBar(level);
        new MotionEngine().Evolve(new MotionProfile { Name = "m", Modulation = [rule] }, audio, dt, intents, Rig, Palette, stage);
        return intents[Bar.Id];
    }

    [Theory]
    [InlineData(1f, 0.5f)]    // quarter cycle: sin = +1, depth 0.5 of a ±0.2 swing
    [InlineData(2f, 0.4f)]    // half cycle: back on the baseline
    [InlineData(3f, 0.3f)]    // three quarters: sin = −1
    public void Oscillate_swingsTheBarsMasterAroundItsBaseline(float dt, float expected)
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 0.5f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["Pixel Bar"],
        };

        Modulate(rule, 0.4f, dt, BarBand(0.2f, 0.6f)).Dimmer.Should().BeApproximately(expected, Tol);
    }

    [Fact]
    public void ModulationNamingOnlyTheWashes_leavesTheBarAlone()
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["WL"],
        };

        Modulate(rule, 0.4f, 1f, BarBand(0.2f, 0.6f)).Dimmer.Should().BeApproximately(0.4f, Tol);
    }

    [Theory]
    [InlineData(0f, 0.2f)]
    [InlineData(0.5f, 0.4f)]
    [InlineData(1f, 0.6f)]
    public void MusicReactive_followsLoudness_insideTheBand(float overall, float expected)
    {
        var rule  = new IntensityModulation { Kind = ModulationKind.MusicReactive, Depth = 1f, FixtureNames = ["Pixel Bar"] };
        var audio = new AudioSnapshot { Energy = new EnergyState { Overall = overall } };

        Modulate(rule, 0.4f, 0.03f, BarBand(0.2f, 0.6f), audio).Dimmer.Should().BeApproximately(expected, Tol);
    }

    [Fact]
    public void Modulation_neverLeavesStagesBand_orItsCeiling()
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["Pixel Bar"],
        };
        var stage   = BarBand(0.2f, 0.8f, ceiling: 0.5f);
        var engine  = new MotionEngine();
        var profile = new MotionProfile { Name = "m", Modulation = [rule] };

        for (int i = 0; i < 400; i++)
        {
            var intents = LitBar(0.4f);
            engine.Evolve(profile, null, 0.05f, intents, Rig, Palette, stage);
            intents[Bar.Id].Dimmer.Should().BeInRange(0.2f - Tol, 0.5f + Tol, $"tick {i}");
        }
    }

    [Fact]
    public void Suppression_takesTheWholeBarDark_withoutTouchingItsColour()
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Suppression, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, DarkFraction = 1f, FixtureNames = ["Pixel Bar"],
        };

        var fi = Modulate(rule, 0.5f, 0.5f, BarBand(0.2f, 0.8f));

        fi.IsActive.Should().BeFalse("a fixture with no mechanics to lose is simply switched off");
        fi.Dimmer.Should().Be(0f);
    }

    [Fact]
    public void Modulation_neverLightsABarStageLeftOff()
    {
        var rule = new IntensityModulation
        {
            Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["Pixel Bar"],
        };
        var intents = Rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = false });

        new MotionEngine().Evolve(new MotionProfile { Name = "m", Modulation = [rule] }, null, 1f, intents, Rig, Palette, BarBand(0.2f, 0.6f));

        intents[Bar.Id].IsActive.Should().BeFalse();
    }
}
