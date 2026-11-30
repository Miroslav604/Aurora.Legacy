namespace Aurora.Show.Tests;

/// <summary>
/// Validates the M2 per-fixture Stage architecture directly against <see cref="StageEngine"/> —
/// no legacy group concept exists anywhere in this model, so there is nothing to compare against
/// an oracle; these tests pin the new architecture's own behavior. See
/// Specs.Reference/Planning/Aurora-Engine-Implementation-Plan.md, M2.
/// </summary>
public sealed class StageEngineTests
{
    private static RigDefinition Rig => TestRigs.WithRetiredSpiderC();

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 1f, 0f),
        Accent    = new RgbColor(0f, 0f, 1f),
    };

    private static Guid IdOf(RigDefinition rig, string name) => rig.Fixtures.Single(f => f.Name == name).Id;

    // ── Per-fixture participation ──────────────────────────────────────────

    [Fact]
    public void DisabledFixture_staysDark_regardlessOfOtherFixtures()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "OneOnOneOff",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true,  MinIntensity = 1f, MaxIntensity = 1f },
                ["WR"] = new() { Enabled = false },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);

        comp.Fixtures[IdOf(rig, "WL")].IsActive.Should().BeTrue();
        comp.Fixtures[IdOf(rig, "WR")].IsActive.Should().BeFalse();
    }

    [Fact]
    public void FixtureAbsentFromDictionary_isDark_noImplicitParticipation()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "WLOnly",
            Fixtures = new Dictionary<string, StageFixtureRules> { ["WL"] = new() { Enabled = true } },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);

        foreach (var fixture in rig.Fixtures.Where(f => f.Name != "WL"))
            comp.Fixtures[fixture.Id].IsActive.Should().BeFalse($"{fixture.Name} was never authored and must not light by default");
    }

    [Fact]
    public void EditingOneFixture_neverAffectsAnother_noSharedGroupState()
    {
        // The defining property of "individual fixtures are the primary configuration unit": two
        // fixtures with wildly different envelopes must not interact at all.
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "Independent",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.10f, MaxIntensity = 0.10f },
                ["WR"] = new() { Enabled = true, MinIntensity = 0.90f, MaxIntensity = 0.90f },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);

        comp.Fixtures[IdOf(rig, "WL")].Intensity.Should().Be(0.10f);
        comp.Fixtures[IdOf(rig, "WR")].Intensity.Should().Be(0.90f);
    }

    // ── No group-overlap ambiguity — there is no group concept left to overlap ──

    [Fact]
    public void NoGroupConceptExists_FixtureNamesAreTheOnlyKey()
    {
        // Two fixtures that happened to share a legacy group in the retired model (e.g. L1 and R2
        // both lived in "TBarOutsidePair") are now configured by name alone, with no shared state
        // or precedence between them whatsoever.
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "L1DifferentFromR2",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["L1"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.2f, ColorWeights = new ColorWeights { Primary = 1f } },
                ["R2"] = new() { Enabled = true, MinIntensity = 0.8f, MaxIntensity = 0.8f, ColorWeights = new ColorWeights { Secondary = 1f } },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        var map  = new StageEngine(new Random(1)).BuildColorMap(comp, Palette, rig);
        // (fresh engine for BuildColorMap so its own ColorWeights roll doesn't consume the same
        // Random instance Plan() already advanced — irrelevant to what this test checks.)

        comp.Fixtures[IdOf(rig, "L1")].Intensity.Should().Be(0.2f);
        comp.Fixtures[IdOf(rig, "R2")].Intensity.Should().Be(0.8f);
    }

    // ── Fixed / Random baseline behavior ──────────────────────────────────

    [Fact]
    public void Fixed_withExplicitBaseline_usesItExactly_everyLook()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "FixedExplicit",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.8f, Baseline = 0.55f, Behavior = StageIntensityBehavior.Fixed },
            },
        };
        var wl = IdOf(rig, "WL");

        for (int seed = 0; seed < 10; seed++)
        {
            var comp = new StageEngine(new Random(seed)).Plan(profile, rig);
            comp.Fixtures[wl].Intensity.Should().Be(0.55f, $"seed {seed}: Fixed must never vary, and must never consume randomness");
        }
    }

    [Fact]
    public void Fixed_withoutExplicitBaseline_defaultsToTheEnvelopeMidpoint()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "FixedDefault",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.8f, Behavior = StageIntensityBehavior.Fixed },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        comp.Fixtures[IdOf(rig, "WL")].Intensity.Should().Be(0.5f, "midpoint of 0.2 and 0.8");
    }

    [Fact]
    public void Random_samplesWithinTheEnvelope_andVariesAcrossLooks()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "RandomBand",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.3f, MaxIntensity = 0.6f, Behavior = StageIntensityBehavior.Random },
            },
        };
        var wl = IdOf(rig, "WL");

        var values = Enumerable.Range(0, 30)
            .Select(seed => new StageEngine(new Random(seed)).Plan(profile, rig).Fixtures[wl].Intensity)
            .ToList();

        values.Should().OnlyContain(v => v >= 0.3f && v <= 0.6f, "every sample must fall within the authored envelope");
        values.Distinct().Should().HaveCountGreaterThan(1, "Random must actually vary across looks, unlike Fixed");
    }

    [Fact]
    public void Ceiling_clampsTheSampledValue_neverBoosts()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "CeilingClamps",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.9f, MaxIntensity = 0.9f, Ceiling = 0.4f },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        comp.Fixtures[IdOf(rig, "WL")].Intensity.Should().Be(0.4f, "the ceiling clamps the sampled 0.9 down to 0.4");
    }

    [Fact]
    public void Ceiling_neverRaisesAValueAlreadyBelowIt()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "CeilingNoOp",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.2f, Ceiling = 0.9f },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        comp.Fixtures[IdOf(rig, "WL")].Intensity.Should().Be(0.2f, "a ceiling above the sampled value must never boost it");
    }

    // ── Coordination ───────────────────────────────────────────────────────

    [Fact]
    public void Synchronized_matchesPartnersFraction_evenAcrossDifferentEnvelopes()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "Sync",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0f,   MaxIntensity = 1f,   Baseline = 0.75f }, // fraction 0.75
                ["WR"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.4f, Coordination = StageCoordination.Synchronized, CoordinatesWith = "WL" },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);

        comp.Fixtures[IdOf(rig, "WR")].Intensity.Should().BeApproximately(0.35f, 0.0001f,
            "WR's own envelope [0.2,0.4] at WL's 0.75 fraction = 0.2 + 0.75*0.2 = 0.35");
    }

    [Fact]
    public void Opposing_invertsPartnersFraction()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "Oppose",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0f, MaxIntensity = 1f, Baseline = 0.75f }, // fraction 0.75
                ["WR"] = new() { Enabled = true, MinIntensity = 0f, MaxIntensity = 1f, Coordination = StageCoordination.Opposing, CoordinatesWith = "WL" },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);

        comp.Fixtures[IdOf(rig, "WR")].Intensity.Should().BeApproximately(0.25f, 0.0001f, "1 - 0.75 = 0.25");
    }

    [Fact]
    public void Coordination_withDanglingPartnerReference_fallsBackToIndependent()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "DanglingPartner",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.44f, MaxIntensity = 0.44f, Coordination = StageCoordination.Synchronized, CoordinatesWith = "Does Not Exist" },
            },
        };

        var act = () => new StageEngine(new Random(1)).Plan(profile, rig);
        act.Should().NotThrow("a dangling coordination reference must degrade gracefully, not throw");

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        comp.Fixtures[IdOf(rig, "WL")].Intensity.Should().Be(0.44f, "falls back to the independently-sampled value");
    }

    [Fact]
    public void Coordination_withDisabledPartner_fallsBackToIndependent()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "PartnerDisabled",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = false },
                ["WR"] = new() { Enabled = true, MinIntensity = 0.33f, MaxIntensity = 0.33f, Coordination = StageCoordination.Synchronized, CoordinatesWith = "WL" },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        comp.Fixtures[IdOf(rig, "WR")].Intensity.Should().Be(0.33f, "a disabled partner has no fraction to coordinate with, so WR keeps its own value");
    }

    [Fact]
    public void Independent_neverConsultsAnyOtherFixture_evenIfCoordinatesWithIsSet()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "IndependentIgnoresPartner",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.9f, MaxIntensity = 0.9f },
                ["WR"] = new() { Enabled = true, MinIntensity = 0.1f, MaxIntensity = 0.1f, Coordination = StageCoordination.Independent, CoordinatesWith = "WL" },
            },
        };

        var comp = new StageEngine(new Random(1)).Plan(profile, rig);
        comp.Fixtures[IdOf(rig, "WR")].Intensity.Should().Be(0.1f, "Independent must ignore CoordinatesWith entirely");
    }

    // ── Independent color-role assignment ─────────────────────────────────

    [Fact]
    public void ColorWeights_deterministicWeight_alwaysPicksThatRole_independentlyPerFixture()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "IndependentColors",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, ColorWeights = new ColorWeights { Primary = 0f, Secondary = 0f, Accent = 1f } },
                ["WR"] = new() { Enabled = true, ColorWeights = new ColorWeights { Primary = 0f, Secondary = 1f, Accent = 0f } },
            },
        };

        var engine = new StageEngine(new Random(1));
        var comp   = engine.Plan(profile, rig);
        var map    = engine.BuildColorMap(comp, Palette, rig);

        map.Colors[IdOf(rig, "WL")].Should().Be(Palette.Accent);
        map.Colors[IdOf(rig, "WR")].Should().Be(Palette.Secondary);
    }

    [Fact]
    public void ColorWeights_defaultsToPrimary_whenNotAuthored()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "DefaultColor",
            Fixtures = new Dictionary<string, StageFixtureRules> { ["WL"] = new() { Enabled = true } },
        };

        var engine = new StageEngine(new Random(1));
        var comp   = engine.Plan(profile, rig);
        var map    = engine.BuildColorMap(comp, Palette, rig);

        map.Colors[IdOf(rig, "WL")].Should().Be(Palette.Primary);
    }

    // ── Spider lens-role preservation ──────────────────────────────────────

    [Fact]
    public void LensRoles_takesPriorityOverColorWeights_perFixture()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "CurtainForArms",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Spider C"] = new()
                {
                    Enabled      = true,
                    ColorWeights = new ColorWeights { Primary = 1f }, // present, but LensRoles must win
                    LensRoles    = LensRoles.ForArms(PaletteRole.Secondary, PaletteRole.Accent),
                },
            },
        };

        var engine  = new StageEngine(new Random(1));
        var comp    = engine.Plan(profile, rig);
        var map     = engine.BuildColorMap(comp, Palette, rig);
        var spiderC = IdOf(rig, "Spider C");

        map.SegmentColors[spiderC].Should().HaveCount(8);
        map.SegmentColors[spiderC].Take(4).Should().AllSatisfy(c => c.Should().Be(Palette.Secondary), "Arm A");
        map.SegmentColors[spiderC].Skip(4).Take(4).Should().AllSatisfy(c => c.Should().Be(Palette.Accent), "Arm B");
        map.Colors[spiderC].Should().Be(Palette.Secondary, "representative single-color entry is the first lens");
    }

    [Fact]
    public void LensRoles_uniform_assignsAllEightLensesTheSameRole()
    {
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "CurtainUniform",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Spider C"] = new() { Enabled = true, LensRoles = LensRoles.Uniform(PaletteRole.Accent) },
            },
        };

        var engine  = new StageEngine(new Random(1));
        var comp    = engine.Plan(profile, rig);
        var map     = engine.BuildColorMap(comp, Palette, rig);
        var spiderC = IdOf(rig, "Spider C");

        map.SegmentColors[spiderC].Should().AllSatisfy(c => c.Should().Be(Palette.Accent));
    }

    [Fact]
    public void LensRoles_withoutColorWeightsAuthored_stillWorks()
    {
        // Confirms LensRoles does not require ColorWeights to be set at all (the earlier,
        // retired architecture had a Studio bug exactly here — see BACKLOG.md,
        // "LoadCurtainGroup silently drops LensRoles" — the new per-fixture model has no
        // equivalent code path for this to happen in: LensRoles lives directly on the same
        // record as ColorWeights, with nothing to desynchronize).
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "CurtainLensOnly",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Spider C"] = new() { Enabled = true, LensRoles = LensRoles.ForArms(PaletteRole.Primary, PaletteRole.Secondary) },
            },
        };

        var engine  = new StageEngine(new Random(1));
        var comp    = engine.Plan(profile, rig);
        var map     = engine.BuildColorMap(comp, Palette, rig);
        var spiderC = IdOf(rig, "Spider C");

        map.SegmentColors[spiderC].Take(4).Should().AllSatisfy(c => c.Should().Be(Palette.Primary));
        map.SegmentColors[spiderC].Skip(4).Take(4).Should().AllSatisfy(c => c.Should().Be(Palette.Secondary));
    }

    // ── Stage/Motion responsibility boundary ───────────────────────────────

    [Fact]
    public void Plan_hasNoTimeVaryingBehavior_FixedOutputIsIdenticalAcrossRepeatedCalls()
    {
        // The dividing line the operator approved: Stage owns the static envelope/baseline/
        // ceiling; Motion owns everything that varies over time. Observably, calling Plan()
        // repeatedly with Fixed behavior must never drift — there is no clock, no phase, no
        // modulation state anywhere in StageEngine.
        var rig     = Rig;
        var profile = new StageProfile
        {
            Name     = "NoDrift",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["WL"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.8f, Baseline = 0.6f },
            },
        };
        var engine = new StageEngine(new Random(1));
        var wl     = IdOf(rig, "WL");

        var first  = engine.Plan(profile, rig).Fixtures[wl].Intensity;
        for (int i = 0; i < 20; i++)
            engine.Plan(profile, rig).Fixtures[wl].Intensity.Should().Be(first, "Fixed must never drift tick to tick — Stage has no concept of time");
    }

    [Fact]
    public void StageFixtureRules_hasNoMusicReactiveOrOscillateOrRiseAndHoldConcept()
    {
        // Structural confirmation that Stage's own behavior enum is limited to Fixed/Random —
        // Rise & Hold, Oscillate and Music Reactive belong exclusively to Motion (Decision 1).
        Enum.GetValues<StageIntensityBehavior>().Should().BeEquivalentTo(
            [StageIntensityBehavior.Fixed, StageIntensityBehavior.Random],
            "Stage must not grow a competing time-varying or music-reactive behavior");
    }
}
