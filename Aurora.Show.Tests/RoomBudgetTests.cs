namespace Aurora.Show.Tests;

/// <summary>
/// M8 — the combined room-brightness budget. The estimate is a weighted approximation (not a sum of dimmer
/// percentages); the enforcer only ever scales master dimmers down, all by one factor, on the final output.
/// These tests cover the mechanism with synthetic profiles. They say nothing about calibration: every weight
/// here is provisional and the real room has not been measured.
/// </summary>
public sealed class RoomBudgetTests
{
    private static readonly RigDefinition Rig = TestRigs.WithRetiredSpiderC();
    private static readonly string[] Washes = ["WL", "WR", "L1", "L2", "R1", "R2"];

    private static FixtureInstance Fx(string name) => Rig.Fixtures.First(f => f.Name == name);
    private static Guid Id(string name) => Fx(name).Id;

    private static RoomBrightnessBudget Budget(float max = 0.3f, float release = 0f) =>
        new() { Enabled = true, MaxBrightness = max, ReleaseSeconds = release };

    private static RgbColor Grey(float v) => new(v, v, v);

    private static FixtureIntent Wash(float dimmer, RgbColor? color = null) =>
        new() { IsActive = true, Dimmer = dimmer, Color = color ?? RgbColor.White };

    private static FixtureIntent Spider(float dimmer, params RgbColor[] lenses) =>
        new() { IsActive = true, Dimmer = dimmer, SegmentColors = lenses, Color = RgbColor.White, SpiderMotion = new SpiderMotionIntent { TiltA = 0.3f, TiltB = -0.2f } };

    private static RigIntent Intent(params (string Name, FixtureIntent Intent)[] lit) => new()
    {
        Sequence = 1,
        Fixtures = Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => lit.Any(l => l.Name == f.Name) ? lit.First(l => l.Name == f.Name).Intent : new FixtureIntent { IsActive = false }),
    };

    private static float Estimate(RigIntent i, RoomBrightnessBudget? b = null, IReadOnlySet<Guid>? exempt = null) =>
        RoomBrightnessModel.Estimate(i.Fixtures, Rig, b ?? Budget(), exempt);

    private static readonly IReadOnlySet<Guid> None = new HashSet<Guid>();

    private static RgbColor[] Lenses(int lit) =>
        Enumerable.Range(0, 8).Select(i => i < lit ? RgbColor.White : RgbColor.Black).ToArray();

    // ── The estimate ───────────────────────────────────────────────────────

    [Fact]
    public void ColorsCarryDifferentAmountsOfLight()
    {
        RoomBrightnessModel.Luma(RgbColor.White).Should().BeApproximately(1f, 1e-5f);
        RoomBrightnessModel.Luma(RgbColor.Black).Should().Be(0f);
        RoomBrightnessModel.Luma(new RgbColor(0, 1, 0)).Should().BeApproximately(0.7152f, 1e-5f);
        RoomBrightnessModel.Luma(new RgbColor(1, 0, 0)).Should().BeApproximately(0.2126f, 1e-5f);
        RoomBrightnessModel.Luma(new RgbColor(0, 0, 1)).Should().BeApproximately(0.0722f, 1e-5f);

        // The same wash at the same dimmer counts for far less in blue than in white or green.
        float white = Estimate(Intent(("WL", Wash(1f))));
        float green = Estimate(Intent(("WL", Wash(1f, new RgbColor(0, 1, 0)))));
        float blue  = Estimate(Intent(("WL", Wash(1f, new RgbColor(0, 0, 1)))));
        (white > green && green > blue).Should().BeTrue();
        (blue / white).Should().BeApproximately(0.0722f, 1e-4f);
    }

    [Fact]
    public void TheEstimate_isNotTheSumOfDimmerPercentages()
    {
        // Two washes at 100% and two at 50% sum to 300% of dimmer, but the room sees what their colours carry.
        var raw = Intent(("WL", Wash(1f, new RgbColor(0, 0, 1))), ("WR", Wash(1f, new RgbColor(0, 0, 1))),
                         ("L1", Wash(0.5f, new RgbColor(1, 0, 0))), ("L2", Wash(0.5f, new RgbColor(1, 0, 0))));

        Estimate(raw).Should().BeLessThan(0.1f);
    }

    [Fact]
    public void AWholeRigAtFullWhite_isExactlyOne()
    {
        var rig = Intent(
            ("WL", Wash(1f)), ("WR", Wash(1f)), ("L1", Wash(1f)), ("L2", Wash(1f)), ("R1", Wash(1f)), ("R2", Wash(1f)),
            ("Spot", Wash(1f)),
            ("Spider L", Spider(1f, Lenses(8))), ("Spider R", Spider(1f, Lenses(8))), ("Spider C", Spider(1f, Lenses(8))),
            ("Pixel Bar", Wash(1f)));   // the bar is governed too, so "the whole rig" includes it

        Estimate(rig).Should().BeApproximately(1f, 1e-5f);
    }

    [Fact]
    public void WashSpotAndSpider_contributeInProportionToTheirWeights()
    {
        float wash   = Estimate(Intent(("WL", Wash(1f))));
        float spot   = Estimate(Intent(("Spot", Wash(1f))));
        float spider = Estimate(Intent(("Spider L", Spider(1f, Lenses(8)))));

        (spot / wash).Should().BeApproximately(0.6f, 1e-4f);
        (spider / wash).Should().BeApproximately(1.2f, 1e-4f);
    }

    [Fact]
    public void FixturesThatEmitNoLight_contributeExactlyZero()
    {
        Estimate(Intent(("WL", new FixtureIntent { IsActive = false, Dimmer = 1f, Color = RgbColor.White }))).Should().Be(0f, "inactive");
        Estimate(Intent(("WL", Wash(0f)))).Should().Be(0f, "dimmer at zero");
        Estimate(Intent(("WL", Wash(1f, RgbColor.Black)))).Should().Be(0f, "active but black");
        Estimate(Intent(("Spider L", Spider(1f, Lenses(0))))).Should().Be(0f, "every lens dark, arms or no arms");
    }

    [Fact]
    public void ASpiderWithAllLensesDark_isZero_evenWhileItsArmsMove()
    {
        var dark = Spider(1f, Lenses(0)) with { SpiderMotion = new SpiderMotionIntent { TiltA = 0.9f, TiltB = -0.9f } };

        Estimate(Intent(("Spider L", dark), ("Spider R", dark), ("Spider C", dark))).Should().Be(0f);
    }

    [Fact]
    public void PartialLensActivation_contributesInProportion()
    {
        float full = Estimate(Intent(("Spider L", Spider(1f, Lenses(8)))));

        for (int lit = 0; lit <= 8; lit++)
            Estimate(Intent(("Spider L", Spider(1f, Lenses(lit))))).Should().BeApproximately(full * lit / 8f, 1e-5f, $"{lit} of 8 lenses");
    }

    [Fact]
    public void ASpiderWithoutPerLensColours_countsItsOneColourOnEveryLens()
    {
        var uniform = new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White };

        Estimate(Intent(("Spider L", uniform))).Should().BeApproximately(Estimate(Intent(("Spider L", Spider(1f, Lenses(8))))), 1e-6f);
    }

    [Fact]
    public void UV_addsALittleVisibleLight_andRidesTheMasterDimmer()
    {
        float uvOnly = Estimate(Intent(("WL", Wash(1f, RgbColor.Black) with { UV = 1f })));
        float wash   = Estimate(Intent(("WL", Wash(1f))));

        (uvOnly / wash).Should().BeApproximately(0.15f, 1e-4f, "blacklight carries a fraction of a wash's light");
        Estimate(Intent(("WL", Wash(0f, RgbColor.Black) with { UV = 1f }))).Should().Be(0f);
    }

    [Fact]
    public void LasersAndHaze_areOutsideTheModel()
    {
        var laser = new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White };
        var haze  = new FixtureIntent { IsActive = true, Dimmer = 1f, Atmosphere = new AtmosphereIntent { Pump = 1f, Fan = 1f } };

        Estimate(Intent(("Laser F", laser), ("Laser B", laser), ("Haze", haze))).Should().Be(0f);
    }

    [Fact]
    public void Weights_areConfigurable_perFamilyAndPerFixture()
    {
        var heavy  = new RoomBrightnessBudget { Enabled = true, WashWeight = 2f };
        var single = new RoomBrightnessBudget { Enabled = true, FixtureWeights = new Dictionary<string, float> { ["L1"] = 3f, ["R2"] = -5f } };

        RoomBrightnessModel.WeightOf(Fx("WL"), heavy).Should().Be(2f);
        RoomBrightnessModel.WeightOf(Fx("L1"), single).Should().Be(3f, "a per-fixture weight overrides the family's");
        RoomBrightnessModel.WeightOf(Fx("R2"), single).Should().Be(0f, "a negative weight is a zero weight");
        RoomBrightnessModel.WeightOf(Fx("L2"), single).Should().Be(1f);
        RoomBrightnessModel.WeightOf(Fx("Laser F"), single).Should().Be(0f);
        RoomBrightnessModel.TotalWeight(Rig, new RoomBrightnessBudget()).Should().BeApproximately(6f + 0.6f + 3 * 1.2f + 2.0f, 1e-5f,
            "six washes, the spot, three spiders (this test rig keeps Spider C) and the Pixel Bar at its provisional 2.0");
    }

    [Fact]
    public void ARigWithNoWeightsAtAll_estimatesZero_ratherThanDividingByIt()
    {
        var none = new RoomBrightnessBudget { Enabled = true, WashWeight = 0f, SpotWeight = 0f, SpiderWeight = 0f };

        Estimate(Intent(("WL", Wash(1f))), none).Should().Be(0f);
    }

    // ── Enforcement ────────────────────────────────────────────────────────

    private static RigIntent Apply(RigIntent intent, RoomBrightnessBudget? budget, IReadOnlySet<Guid>? exempt = null, float dt = 0.033f, RoomBudgetEnforcer? enforcer = null) =>
        (enforcer ?? new RoomBudgetEnforcer()).Apply(intent, Rig, budget, exempt ?? None, dt);

    private static RigIntent SixWashes(float dimmer, RgbColor? color = null) =>
        Intent(Washes.Select(n => (n, Wash(dimmer, color))).ToArray());

    [Fact]
    public void UnderBudget_isReturnedUntouched()
    {
        var input = SixWashes(0.2f);

        var output = Apply(input, Budget(max: 0.9f));

        output.Should().BeSameAs(input, "not even copied");
    }

    [Fact]
    public void ADisabledBudget_changesNothing()
    {
        var input = SixWashes(1f);

        Apply(input, new RoomBrightnessBudget { Enabled = false, MaxBrightness = 0.001f }).Should().BeSameAs(input);
        Apply(input, null).Should().BeSameAs(input);
    }

    [Fact]
    public void OverBudget_isReducedExactlyToTheBudget()
    {
        var input  = SixWashes(1f);                 // 6 of 10.2 weight at full white: 0.588
        var budget = Budget(max: 0.3f);

        var output = Apply(input, budget);

        Estimate(output, budget).Should().BeApproximately(0.3f, 1e-4f);
        Estimate(input, budget).Should().BeGreaterThan(0.3f);
    }

    [Fact]
    public void Reduction_keepsEveryFixturesRelativeLevelColourAndPattern()
    {
        var input = Intent(("WL", Wash(1f, new RgbColor(1, 0, 0))), ("WR", Wash(0.5f, new RgbColor(0, 1, 0))), ("L1", Wash(0.25f)),
                           ("Spider L", Spider(0.8f, Lenses(5))));

        var output = Apply(input, Budget(max: 0.05f));

        float scale = output.Fixtures[Id("WL")].Dimmer / input.Fixtures[Id("WL")].Dimmer;
        scale.Should().BeLessThan(1f);

        foreach (var name in new[] { "WL", "WR", "L1", "Spider L" })
        {
            var before = input.Fixtures[Id(name)];
            var after  = output.Fixtures[Id(name)];
            (after.Dimmer / before.Dimmer).Should().BeApproximately(scale, 1e-5f, $"{name}: one factor for everyone");
            after.Color.Should().Be(before.Color);
            after.SegmentColors.Should().Equal(before.SegmentColors);
            after.SpiderMotion.Should().Be(before.SpiderMotion, "arms are untouched");
            after.IsActive.Should().Be(before.IsActive);
        }
    }

    [Fact]
    public void NothingIsEverRaised_andNoFixtureEverExceedsItsOwnComposedLevel()
    {
        var rng = new Random(77);

        for (int trial = 0; trial < 300; trial++)
        {
            var lit = Washes.Concat(["Spot", "Spider L", "Spider R", "Spider C"])
                .Where(_ => rng.Next(3) > 0)
                .Select(n => (n, n.StartsWith("Spider")
                    ? Spider(rng.NextSingle(), Enumerable.Range(0, 8).Select(_ => new RgbColor(rng.NextSingle(), rng.NextSingle(), rng.NextSingle())).ToArray())
                    : Wash(rng.NextSingle(), new RgbColor(rng.NextSingle(), rng.NextSingle(), rng.NextSingle()))))
                .ToArray();
            var input = Intent(lit);
            var budget = Budget(max: rng.NextSingle() * 0.5f);

            var enforcer = new RoomBudgetEnforcer();
            var output = Apply(input, budget, enforcer: enforcer);

            enforcer.Scale.Should().BeInRange(0f, 1f);
            foreach (var fixture in Rig.Fixtures)
                output.Fixtures[fixture.Id].Dimmer.Should().BeLessThanOrEqualTo(input.Fixtures[fixture.Id].Dimmer + 1e-6f, fixture.Name);
            Estimate(output, budget).Should().BeLessThanOrEqualTo(Math.Max(budget.MaxBrightness, 0f) + 1e-4f);
        }
    }

    [Fact]
    public void FewerLitFixtures_neverMakeTheRestBrighter()
    {
        var budget = Budget(max: 0.2f);

        var many = Apply(SixWashes(0.5f), budget);                                    // 6 × 0.5: over → scaled
        var few  = Apply(Intent(("WL", Wash(0.5f)), ("WR", Wash(0.5f))), budget);      // 2 × 0.5: under → untouched

        few.Fixtures[Id("WL")].Dimmer.Should().Be(0.5f, "not raised to use the budget it has spare");
        many.Fixtures[Id("WL")].Dimmer.Should().BeLessThan(0.5f);
    }

    [Fact]
    public void IndividualCeilings_areNeverExceeded_orHandedToAnotherFixture()
    {
        // A fixture Stage capped at 0.3 stays at or below 0.3 whatever the others do.
        var input  = Intent(("WL", Wash(0.3f)), ("WR", Wash(1f)), ("L1", Wash(1f)), ("L2", Wash(1f)), ("R1", Wash(1f)));
        var output = Apply(input, Budget(max: 0.2f));

        output.Fixtures[Id("WL")].Dimmer.Should().BeLessThanOrEqualTo(0.3f);
        foreach (var n in new[] { "WR", "L1", "L2", "R1" })
            output.Fixtures[Id(n)].Dimmer.Should().BeLessThan(1f, "the saved budget is not redistributed");
    }

    [Fact]
    public void ZeroOutputFixtures_areLeftExactlyAsTheyWere()
    {
        var dark = Spider(0.9f, Lenses(0));
        var input = Intent(("WL", Wash(1f)), ("WR", Wash(1f)), ("L1", Wash(1f)), ("L2", Wash(1f)), ("R1", Wash(1f)), ("R2", Wash(1f)),
                           ("Spider L", dark), ("Spot", Wash(1f, RgbColor.Black)));

        var output = Apply(input, Budget(max: 0.1f));

        output.Fixtures[Id("Spider L")].SegmentColors.Should().Equal(dark.SegmentColors);
        output.Fixtures[Id("Spider L")].SpiderMotion.Should().Be(dark.SpiderMotion);
        output.Fixtures[Id("Spot")].Color.Should().Be(RgbColor.Black);
        output.Fixtures[Id("Laser F")].IsActive.Should().BeFalse();
    }

    [Fact]
    public void StageDisabledFixtures_staysDisabled_andMotionSuppressionIsPreserved()
    {
        // WR was disabled by Stage (inactive); L1 was suppressed by Motion (inactive, zero); a suppressed Spider is active but dark.
        var suppressedSpider = Spider(0f, Lenses(0));
        var input = Intent(("WL", Wash(1f)), ("L1", new FixtureIntent { IsActive = false, Dimmer = 0f }), ("Spider L", suppressedSpider),
                           ("L2", Wash(1f)), ("R1", Wash(1f)), ("R2", Wash(1f)));

        var output = Apply(input, Budget(max: 0.05f));

        output.Fixtures[Id("WR")].IsActive.Should().BeFalse();
        output.Fixtures[Id("L1")].IsActive.Should().BeFalse();
        output.Fixtures[Id("L1")].Dimmer.Should().Be(0f);
        output.Fixtures[Id("Spider L")].IsActive.Should().BeTrue("dark repositioning keeps the fixture active so its arms stay under Motion");
        output.Fixtures[Id("Spider L")].SpiderMotion.Should().Be(suppressedSpider.SpiderMotion);
        output.Fixtures[Id("Spider L")].SegmentColors.Should().Equal(suppressedSpider.SegmentColors);
    }

    // ── Exemptions ─────────────────────────────────────────────────────────

    [Fact]
    public void ExemptFixtures_areNeitherCountedNorScaled()
    {
        var input = Intent(("WL", Wash(1f)), ("WR", Wash(1f)), ("L1", Wash(1f)), ("L2", Wash(1f)), ("R1", Wash(1f)), ("R2", Wash(1f)));
        var exempt = new HashSet<Guid> { Id("WL"), Id("WR") };
        var budget = Budget(max: 0.2f);

        var output = Apply(input, budget, exempt);

        output.Fixtures[Id("WL")].Dimmer.Should().Be(1f);
        output.Fixtures[Id("WR")].Dimmer.Should().Be(1f);
        Estimate(output, budget, exempt).Should().BeApproximately(0.2f, 1e-4f, "the rest is held to the budget on its own");
        output.Fixtures[Id("L1")].Dimmer.Should().BeLessThan(1f);
    }

    [Fact]
    public void RawChannelOverrides_areLeftAlone()
    {
        var raw = Wash(1f) with { RawChannels = new byte[10] };
        var input = Intent(("WL", raw), ("WR", Wash(1f)), ("L1", Wash(1f)), ("L2", Wash(1f)), ("R1", Wash(1f)), ("R2", Wash(1f)));

        var output = Apply(input, Budget(max: 0.1f));

        output.Fixtures[Id("WL")].Dimmer.Should().Be(1f, "the renderer ignores the dimmer for a raw override, so scaling it would do nothing but mislead");
    }

    // ── Over time ──────────────────────────────────────────────────────────

    [Fact]
    public void Release_easesBackUp_butNeverExceedsTheBudgetWhileEasing()
    {
        var budget   = Budget(max: 0.3f, release: 0.5f);
        var enforcer = new RoomBudgetEnforcer();

        Apply(SixWashes(1f), budget, enforcer: enforcer);
        float clamped = enforcer.Scale;
        // Exactly what the budget asks for: the limit over the estimate. (This used to be pinned as "below 0.6", a bound
        // that held only while the rig's total weight was 10.2; the Pixel Bar's weight makes it 12.2 and the same six
        // washes a smaller share of it, so they need a gentler clamp - the behaviour under test is the release, not the number.)
        clamped.Should().BeApproximately(0.3f / Estimate(SixWashes(1f), budget), 1e-4f);
        clamped.Should().BeLessThan(1f);

        // The load disappears. The scale climbs at most dt/release per frame back to 1.
        var quiet = Intent(("WL", Wash(0.1f)));
        float previous = clamped;
        for (int i = 0; i < 30; i++)
        {
            var output = Apply(quiet, budget, dt: 0.05f, enforcer: enforcer);
            (enforcer.Scale - previous).Should().BeLessThanOrEqualTo(0.05f / 0.5f + 1e-6f);
            enforcer.Scale.Should().BeLessThanOrEqualTo(1f);
            Estimate(output, budget).Should().BeLessThanOrEqualTo(0.3f);
            previous = enforcer.Scale;
        }

        enforcer.Scale.Should().Be(1f, "fully released after a second at a 0.5 s release");
        Apply(quiet, budget, enforcer: enforcer).Should().BeSameAs(quiet, "and then the output is exactly what was composed");
    }

    [Fact]
    public void Reduction_isImmediate_evenWithASlowRelease()
    {
        var budget   = Budget(max: 0.3f, release: 10f);
        var enforcer = new RoomBudgetEnforcer();

        Apply(Intent(("WL", Wash(0.1f))), budget, enforcer: enforcer);
        var burst = Apply(SixWashes(1f), budget, enforcer: enforcer);

        Estimate(burst, budget).Should().BeApproximately(0.3f, 1e-4f, "the very frame the load arrives");
    }

    [Fact]
    public void RapidChangesInTheLitCount_neverBreakTheBudget_andAreDeterministic()
    {
        var budget = Budget(max: 0.25f, release: 0.2f);

        float[] Run()
        {
            var enforcer = new RoomBudgetEnforcer();
            var scales = new List<float>();
            for (int frame = 0; frame < 400; frame++)
            {
                int lit = 1 + (frame * 7) % 6;                               // 1..6 washes, jumping every frame
                var input = Intent(Washes.Take(lit).Select(n => (n, Wash(1f))).ToArray());
                var output = Apply(input, budget, dt: 0.033f, enforcer: enforcer);

                Estimate(output, budget).Should().BeLessThanOrEqualTo(0.25f + 1e-4f, $"frame {frame}");
                enforcer.Scale.Should().BeInRange(0f, 1f);
                scales.Add(enforcer.Scale);
            }
            return scales.ToArray();
        }

        Run().Should().Equal(Run());
    }

    [Fact]
    public void TurningTheBudgetOff_resetsItInstantly()
    {
        var enforcer = new RoomBudgetEnforcer();
        Apply(SixWashes(1f), Budget(max: 0.1f, release: 5f), enforcer: enforcer);
        enforcer.Scale.Should().BeLessThan(1f);

        Apply(SixWashes(1f), new RoomBrightnessBudget { Enabled = false }, enforcer: enforcer);

        enforcer.Scale.Should().Be(1f);
        enforcer.Estimate.Should().Be(0f);
    }

    // ── With Motion's output ───────────────────────────────────────────────

    private static ColorPalette Palette => new()
    {
        Primary = new RgbColor(1f, 0f, 0f), Secondary = new RgbColor(0f, 0f, 1f), Accent = new RgbColor(0f, 1f, 0f),
    };

    [Fact]
    public void DarkRepositioning_staysDark_andItsArmsStayUnderMotion_whenEverythingElseIsClamped()
    {
        var engine = new MotionEngine(new Random(4));
        var profile = new MotionProfile
        {
            Name = "c",
            SpiderChoreography = new SpiderChoreographySettings
            {
                Timing = MotionTimingMode.Timer, StepSeconds = 1f, Families = [ChoreographyFamily.ArmToArm], DensityMin = 4, DensityMax = 4,
                RepositionProbability = 1f, StepSize = 0.005f, MoveProbability = 1f, HoldStepsMax = 0, MoveStepsMin = 2, MoveStepsMax = 2, LifetimeMin = 2, LifetimeMax = 2,
            },
        };
        var intents = Rig.Fixtures.ToDictionary(f => f.Id, f => Washes.Contains(f.Name) || f.Name.StartsWith("Spider L") || f.Name == "Spider R"
            ? new FixtureIntent { IsActive = true, Dimmer = 1f, Color = RgbColor.White } : new FixtureIntent { IsActive = false });
        engine.Evolve(profile, null, 1f, intents, Rig, Palette, null);
        engine.Choreography.Stage.Should().Be(ChoreographyStage.Reposition);
        var composed = new RigIntent { Sequence = 1, Fixtures = intents };
        var motionTilt = intents[Id("Spider L")].SpiderMotion;

        var budget = Budget(max: 0.1f);
        var output = Apply(composed, budget);

        Estimate(composed, budget).Should().BeGreaterThan(0.1f, "the washes alone are over budget");
        output.Fixtures[Id("Spider L")].IsActive.Should().BeTrue();
        output.Fixtures[Id("Spider L")].SegmentColors.Should().OnlyContain(c => c.Equals(RgbColor.Black));
        output.Fixtures[Id("Spider L")].SpiderMotion.Should().Be(motionTilt, "the budget never touches mechanics");
        RoomBrightnessModel.Contribution(Fx("Spider L"), output.Fixtures[Id("Spider L")], budget).Should().Be(0f);
    }

    [Fact]
    public void MotionSuppression_isPreservedThroughTheBudget()
    {
        var engine = new MotionEngine();
        var profile = new MotionProfile
        {
            Name = "s",
            Modulation = [new IntensityModulation { Kind = ModulationKind.Suppression, DarkFraction = 1f, FixtureNames = ["WL", "Spider L"] }],
        };
        var intents = Rig.Fixtures.ToDictionary(f => f.Id, f => Washes.Contains(f.Name) || f.Name == "Spider L"
            ? new FixtureIntent { IsActive = true, Dimmer = 0.8f, Color = RgbColor.White, SegmentColors = Lenses(8) } : new FixtureIntent { IsActive = false });
        var stage = new StageProfile { Name = "x", Fixtures = Washes.Append("Spider L").ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.9f }) };
        engine.Evolve(profile, null, 0.1f, intents, Rig, Palette, stage);

        var output = Apply(new RigIntent { Sequence = 1, Fixtures = intents }, Budget(max: 0.1f));

        output.Fixtures[Id("WL")].IsActive.Should().BeFalse("Motion suppressed it");
        output.Fixtures[Id("Spider L")].IsActive.Should().BeTrue();
        output.Fixtures[Id("Spider L")].Dimmer.Should().Be(0f);
    }

    // ── Through the whole Show pipeline ────────────────────────────────────

    private static ShowContext Ctx(DateTimeOffset t) => new() { Now = t, Audio = null };

    private static StageProfile Lit(float level, RoomBrightnessBudget? budget, params string[] names) => new()
    {
        Name     = "lit",
        Fixtures = names.ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = level, MaxIntensity = level }),
        Budget   = budget,
    };

    private static TransitionProfile Manual => new() { Mode = TransitionTriggerMode.Manual, BlendDuration = 0.05f };

    private static (ShowService Svc, DateTimeOffset T) Started(ProfileOverrides overrides)
    {
        var svc = ShowService.Create(Rig);
        svc.SetProfileOverrides(overrides with { Transition = Manual });
        var t = DateTimeOffset.UtcNow;
        svc.Tick(Ctx(t));
        return (svc, t);
    }

    private static RigIntent Settle(ShowService svc, ref DateTimeOffset t, int ticks = 30)
    {
        RigIntent last = default!;
        for (int i = 0; i < ticks; i++) { t = t.AddMilliseconds(100); last = svc.Tick(Ctx(t)); }
        return last;
    }

    [Fact]
    public void ThroughTheShow_overBudgetIsReduced_underBudgetIsExactlyUnchanged()
    {
        var all = Washes;

        var (off, tOff) = Started(new ProfileOverrides { Stage = Lit(0.9f, null, all) });
        var baseline    = Settle(off, ref tOff);

        var (loose, tLoose) = Started(new ProfileOverrides { Stage = Lit(0.9f, Budget(max: 1f), all) });
        var roomy           = Settle(loose, ref tLoose);

        var (tight, tTight) = Started(new ProfileOverrides { Stage = Lit(0.9f, Budget(max: 0.02f), all) });
        var clamped         = Settle(tight, ref tTight);

        foreach (var name in all)
        {
            roomy.Fixtures[Id(name)].Dimmer.Should().Be(baseline.Fixtures[Id(name)].Dimmer, $"{name}: a budget that is not reached changes nothing");
            clamped.Fixtures[Id(name)].Dimmer.Should().BeLessThan(baseline.Fixtures[Id(name)].Dimmer, $"{name}: scaled down");
            clamped.Fixtures[Id(name)].Dimmer.Should().BeLessThanOrEqualTo(0.9f);
        }
        Estimate(clamped, Budget(max: 0.02f)).Should().BeLessThanOrEqualTo(0.02f + 1e-4f);
        tight.Status.BudgetScale.Should().BeLessThan(1f);
        tight.Status.RoomBrightness.Should().BeGreaterThan(0.02f, "the status reports the estimate before the budget acted");
        loose.Status.BudgetScale.Should().Be(1f);
    }

    [Fact]
    public void TheBudget_isEvaluatedAfterMotion_notAfterStage()
    {
        // Stage composes all six washes lit — over budget. Motion then darkens all but one. The budget must
        // see what Motion left, so a budget between "one wash" and "six washes" must not clamp the one.
        var onlyOne = new MotionProfile { Name = "chase", WashChoreography = new WashChoreographySettings { Fixtures = Washes, Timing = MotionTimingMode.Timer, StepSeconds = 100f } };
        var budget  = Budget(max: 0.2f);
        var (svc, t) = Started(new ProfileOverrides { Stage = Lit(0.9f, budget, Washes), Motion = onlyOne });

        var settled = Settle(svc, ref t);

        settled.Fixtures.Count(f => f.Value.IsActive && Washes.Contains(Rig.Fixtures.First(x => x.Id == f.Key).Name)).Should().Be(1);
        svc.Status.BudgetScale.Should().Be(1f, "one wash is well under 0.2");
        settled.Fixtures[Id("WL")].Dimmer.Should().Be(0.9f);
    }

    [Fact]
    public void ChangingTheBudget_doesNotRegenerateTheLookOrForceABlend()
    {
        var stage = Lit(0.5f, null, Washes);
        var (svc, t) = Started(new ProfileOverrides { Stage = stage });
        Settle(svc, ref t);
        svc.Status.IsTransitioning.Should().BeFalse();
        var seed = svc.GetCurrentPalette()!.Value.SeedHue;

        // Same Fixtures, new budget — exactly what a slider drag in Studio sends.
        svc.SetProfileOverrides(new ProfileOverrides { Stage = stage with { Budget = Budget(max: 0.05f) }, Transition = Manual });

        svc.Status.IsTransitioning.Should().BeFalse("tuning the budget is not a new look");
        var after = Settle(svc, ref t, 3);
        svc.GetCurrentPalette()!.Value.SeedHue.Should().Be(seed);
        svc.Status.BudgetScale.Should().BeLessThan(1f, "but it takes effect on the very next frame");
    }

    [Fact]
    public void AcrossVibeHandoversAndOverlappingTransitions_theBudgetHoldsOnEveryFrame()
    {
        var budget = Budget(max: 0.04f, release: 0.3f);
        var svc    = ShowService.Create(Rig);
        svc.SetProfileOverrides(new ProfileOverrides { Stage = Lit(0.9f, budget, Washes.Append("Spot").ToArray()) });
        var t = DateTimeOffset.UtcNow;

        foreach (var phase in new[] { PartyPhase.Sunset, PartyPhase.Moonlight, PartyPhase.Starbound, PartyPhase.Afterglow, PartyPhase.Sunset })
        {
            svc.SetPhase(phase);
            for (int i = 0; i < 25; i++)
            {
                t = t.AddMilliseconds(33);
                var frame = svc.Tick(Ctx(t));
                Estimate(frame, budget).Should().BeLessThanOrEqualTo(0.04f + 1e-4f, $"{phase}, frame {i}");

                if (i == 5) svc.ForceNextLook();      // overlap a transition with the handover
            }
        }
    }

    // ── Effects and precedence ─────────────────────────────────────────────

    [Fact]
    public void Blackout_stillWins_everythingDark()
    {
        var (svc, t) = Started(new ProfileOverrides { Stage = Lit(0.9f, Budget(max: 0.5f), Washes) });
        Settle(svc, ref t, 5);
        svc.TriggerEffect(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        t = t.AddMilliseconds(33);

        var frame = svc.Tick(Ctx(t));

        frame.Fixtures.Values.Should().OnlyContain(f => !f.IsActive);
    }

    [Fact]
    public void AWhiteStrobeBurst_bypassesTheBudget_byDesign_whileTheShowStillObeysIt()
    {
        // Documented exception: a white burst forces the washes to full, and that is the operator's light, not
        // the show's. The show's own Spiders are still held to the budget while it runs.
        var budget = Budget(max: 0.001f);
        var stage  = new StageProfile
        {
            Name     = "spiders",
            Fixtures = new Dictionary<string, StageFixtureRules>
            {
                ["Spider L"] = new() { Enabled = true, MinIntensity = 0.8f, MaxIntensity = 0.8f },
                ["Spider R"] = new() { Enabled = true, MinIntensity = 0.8f, MaxIntensity = 0.8f },
            },
            Budget = budget,
        };
        var (svc, t) = Started(new ProfileOverrides { Stage = stage });
        Settle(svc, ref t, 5);

        svc.TriggerEffect(new LiveEffectRequest
        {
            Effect = LiveEffectType.Strobe, StrobeProfile = new StrobeProfile { Speed = 0.8f, Duration = 2f, Color = StrobeColorTreatment.White },
        });
        t = t.AddMilliseconds(33);
        var frame = svc.Tick(Ctx(t));

        foreach (var name in Washes)
        {
            frame.Fixtures[Id(name)].Dimmer.Should().Be(1f, $"{name}: the burst wins outright and is not budgeted");
            frame.Fixtures[Id(name)].Color.Should().Be(RgbColor.White);
        }
        frame.Fixtures[Id("Spider L")].Dimmer.Should().BeLessThan(0.8f, "the show's own light is still held to the budget");
    }

    [Fact]
    public void ACurrentColourStrobe_isBudgetedLikeTheShow_andItsSpeedIsUntouched()
    {
        var budget = Budget(max: 0.001f);
        var (svc, t) = Started(new ProfileOverrides { Stage = Lit(0.9f, budget, Washes) });
        Settle(svc, ref t, 5);

        svc.TriggerEffect(new LiveEffectRequest
        {
            Effect = LiveEffectType.Strobe, StrobeProfile = new StrobeProfile { Speed = 0.8f, Duration = 2f, Color = StrobeColorTreatment.CurrentColor },
        });
        t = t.AddMilliseconds(33);
        var frame = svc.Tick(Ctx(t));

        frame.Fixtures[Id("WL")].Strobe.Should().Be(0.8f);
        frame.Fixtures[Id("WL")].Dimmer.Should().BeLessThan(0.9f);
    }

    [Fact]
    public void UV_onADarkWash_isTheOperatorsLight_exemptFromTheBudget()
    {
        var budget = Budget(max: 0.001f);
        var (svc, t) = Started(new ProfileOverrides { Stage = Lit(0.9f, budget, "L1", "L2", "R1", "R2") });
        svc.SetUvProfile(new UvProfile { FixtureNames = ["WL", "WR"], Intensity = 0.8f });
        var frame = Settle(svc, ref t, 30);

        frame.Fixtures[Id("WL")].IsActive.Should().BeTrue("UV lights a wash Stage left dark");
        frame.Fixtures[Id("WL")].Dimmer.Should().Be(1f, "and is not scaled");
        frame.Fixtures[Id("WL")].UV.Should().BeApproximately(0.8f, 1e-3f);
        frame.Fixtures[Id("L1")].Dimmer.Should().BeLessThan(0.9f, "the show's own washes are budgeted");
    }

    [Fact]
    public void UV_ridingAWashTheShowLit_sharesItsMasterDimmer_andIsReducedWithIt()
    {
        var budget = Budget(max: 0.001f);
        var (svc, t) = Started(new ProfileOverrides { Stage = Lit(0.9f, budget, "WL", "WR", "L1") });
        svc.SetUvProfile(new UvProfile { FixtureNames = ["WL"], Intensity = 0.8f });
        var frame = Settle(svc, ref t, 30);

        frame.Fixtures[Id("WL")].UV.Should().BeApproximately(0.8f, 1e-3f, "the UV channel is not rewritten");
        frame.Fixtures[Id("WL")].Dimmer.Should().BeLessThan(0.9f, "but the master it shares with the show is scaled down");
    }

    [Fact]
    public void HazeAndLasers_areNeverTouchedByTheBudget()
    {
        Atmosphere(budget: null).Should().Be(Atmosphere(budget: Budget(max: 0.0001f)));

        static (float Pump, float Fan) Atmosphere(RoomBrightnessBudget? budget)
        {
            var (svc, t) = Started(new ProfileOverrides { Stage = Lit(0.9f, budget, Washes) });
            svc.SetAtmosphereProfile("atmosphere.high");
            var frame = Settle(svc, ref t, 3);
            var haze  = frame.Fixtures[Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.AtmosphereProfileId).Id];
            return (haze.Atmosphere!.Value.Pump, haze.Atmosphere!.Value.Fan);
        }
    }

    // ── The existing catalog ───────────────────────────────────────────────

    [Fact]
    public void NoVanillaVibe_isClampedByTheDefaultBudget_evenInTheWorstCase()
    {
        var budget = new RoomBrightnessBudget { Enabled = true };      // the shipped default ceiling
        float total = RoomBrightnessModel.TotalWeight(Rig, budget);
        var vibes = SunsetVibes.All.Concat(MoonlightVibes.All).Concat(StarboundVibes.All).Concat(AfterglowVibes.All).ToList();
        vibes.Should().HaveCount(32);

        foreach (var vibe in vibes)
        {
            // Worst case: every enabled fixture at the top of its band, in pure white with every lens lit.
            float worst = vibe.Stage.Fixtures
                .Where(kv => kv.Value.Enabled)
                .Sum(kv => RoomBrightnessModel.WeightOf(Rig.Fixtures.First(f => f.Name == kv.Key), budget) * Math.Min(kv.Value.MaxIntensity, kv.Value.Ceiling)) / total;

            worst.Should().BeLessThan(budget.MaxBrightness, $"{vibe.Name}: the placeholder ceiling must not dim the regression baseline");
        }
    }

    [Fact]
    public void TheCatalog_shipsWithNoBudget_soNothingChangesUntilItIsEnabled()
    {
        StageProfiles.All.Should().OnlyContain(p => p.Budget == null);
        new RoomBrightnessBudget().Enabled.Should().BeFalse();
    }

    [Fact]
    public void ProfileSource_emitsABudget_soATunedOneCanBePromoted()
    {
        var profile = new StageProfile
        {
            Name = "x",
            Budget = new RoomBrightnessBudget { Enabled = true, MaxBrightness = 0.4f, SpiderWeight = 2f, FixtureWeights = new Dictionary<string, float> { ["L1"] = 1.5f } },
        };

        string emitted   = ProfileSource.Emit(profile);
        string collapsed = string.Join(' ', emitted.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        collapsed.Should().Contain("Budget = new RoomBrightnessBudget")
                 .And.Contain("Enabled = true")
                 .And.Contain("MaxBrightness = 0.4f")
                 .And.Contain("SpiderWeight = 2.0f")
                 .And.Contain("[\"L1\"] = 1.5f");
    }

    // ── Ownership ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("StageEngine.cs")]
    [InlineData("MotionEngine.cs")]
    [InlineData("TransitionEngine.cs")]
    [InlineData("ColorEngine.cs")]
    public void NoEngineEnforcesOrCompensatesForTheBudget(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "Aurora.Show", "Engines", file));

        text.Should().NotContain("RoomBrightness").And.NotContain("RoomBudget", "the budget is enforced once, in ShowDirector, after the engines");
    }
}
