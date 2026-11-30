namespace Aurora.Show.Tests;

/// <summary>
/// M5 — the Spider choreography foundation: the unified 16-lens topology, relationship-derived and
/// global lens patterns feeding one output field, and beat-stepped arm movement. Patterns are pure
/// functions of phase, so these tests drive phase explicitly (a Timer cycle with a chosen delta) and
/// assert exact lit sets.
/// </summary>
public sealed class SpiderChoreographyTests
{
    private static readonly RigDefinition Rig = TestRigs.WithRetiredSpiderC();

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),   // red
        Secondary = new RgbColor(0f, 0f, 1f),   // blue
        Accent    = new RgbColor(0f, 1f, 0f),   // green
    };

    private static readonly RgbColor Red = new(1f, 0f, 0f), Blue = new(0f, 0f, 1f), Green = new(0f, 1f, 0f), Black = RgbColor.Black;

    private static Guid Id(string name) => Rig.Fixtures.First(f => f.Name == name).Id;

    private static Dictionary<Guid, FixtureIntent> Active(params string[] names) =>
        Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => names.Length == 0 || names.Contains(f.Name)
                ? new FixtureIntent { IsActive = true, Dimmer = 0.5f }
                : new FixtureIntent { IsActive = false });

    // ── Lens helpers ───────────────────────────────────────────────────────

    private static SpiderLensAnimationSettings Lens(SpiderLensAnimationSettings? s = null) =>
        (s ?? new SpiderLensAnimationSettings()) with
        {
            Timing      = MotionTimingMode.Timer,
            StepSeconds = 8f,                       // dt of 1 s = one eighth of a cycle = one lens step
            RunnerSize  = 1,
            Intensity   = SpiderLensIntensityMode.OnOff,
            Foreground  = SpiderLensColorSource.FromRole(PaletteRole.Primary),
            Background  = SpiderLensColorSource.Off,
        };

    private static MotionProfile LensProfile(SpiderLensAnimationSettings settings, string scope = FixtureGroup.Spiders) => new()
    {
        Name = "lens",
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings> { [scope] = settings },
    };

    private static Dictionary<Guid, FixtureIntent> Run(
        MotionEngine engine, MotionProfile profile, float dt, Dictionary<Guid, FixtureIntent>? intents = null, AudioSnapshot? audio = null)
    {
        intents ??= Active();
        engine.Evolve(profile, audio, dt, intents, Rig, Palette);
        return intents;
    }

    private static int[] LitCells(Dictionary<Guid, FixtureIntent> intents)
    {
        var lit = new List<int>();
        foreach (var (fixture, offset) in new[] { ("Spider L", 0), ("Spider R", 8) })
        {
            var colors = intents[Id(fixture)].SegmentColors;
            if (colors is null) continue;
            for (int i = 0; i < colors.Count; i++)
                if (!colors[i].Equals(Black)) lit.Add(offset + i);
        }
        return lit.ToArray();
    }

    private static RgbColor[] Segments(Dictionary<Guid, FixtureIntent> intents, string fixture) =>
        intents[Id(fixture)].SegmentColors!.ToArray();

    private static AudioSnapshot Locked(float phase, int bar = 0) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = 120f },
            Beat        = new BeatState { Phase = phase, BarIndex = bar },
        },
    };

    // ── Topology ───────────────────────────────────────────────────────────

    [Fact]
    public void Topology_hasSixteenCells_inTheDocumentedLogicalOrder()
    {
        var labels = Enumerable.Range(0, SpiderTopology.CellCount).Select(SpiderTopology.Label).ToArray();

        labels.Should().Equal(
            "L-A1", "L-A2", "L-A3", "L-A4", "L-B1", "L-B2", "L-B3", "L-B4",
            "R-A1", "R-A2", "R-A3", "R-A4", "R-B1", "R-B2", "R-B3", "R-B4");
    }

    [Fact]
    public void Topology_everyCellRoundTripsThroughItsCoordinates_andLabel()
    {
        for (int cell = 0; cell < SpiderTopology.CellCount; cell++)
        {
            var (fixture, arm, position) = SpiderTopology.Decompose(cell);
            SpiderTopology.CellOf(fixture, arm, position).Should().Be(cell);
            SpiderTopology.TryParseLabel(SpiderTopology.Label(cell), out int parsed).Should().BeTrue();
            parsed.Should().Be(cell);
        }
    }

    [Fact]
    public void Topology_aCellsLocalIndex_isTheRendererAndDmxLensOrder()
    {
        // Within one fixture the lens order is A1..A4, B1..B4 = SegmentColors[0..7] (SpiderRenderer,
        // SpiderDmxMapper). Splitting the 16 into two fixtures is therefore a plain slice.
        SpiderTopology.LocalIndex(SpiderTopology.CellOf(0, 0, 0)).Should().Be(0);   // L-A1
        SpiderTopology.LocalIndex(SpiderTopology.CellOf(0, 1, 0)).Should().Be(4);   // L-B1
        SpiderTopology.LocalIndex(SpiderTopology.CellOf(1, 0, 3)).Should().Be(3);   // R-A4
        SpiderTopology.LocalIndex(SpiderTopology.CellOf(1, 1, 3)).Should().Be(7);   // R-B4
        SpiderTopology.CellOf(1, 0, 0).Should().Be(8);
    }

    [Theory]
    [InlineData("L-A1", 0)] [InlineData("la1", 0)] [InlineData("LB4", 7)] [InlineData("r-a1", 8)] [InlineData("RB4", 15)]
    public void Topology_parsesLabelsLeniently(string text, int expected)
    {
        SpiderTopology.TryParseLabel(text, out int cell).Should().BeTrue();
        cell.Should().Be(expected);
    }

    [Theory]
    [InlineData("")] [InlineData("L-C1")] [InlineData("X-A1")] [InlineData("L-A5")] [InlineData("L-A0")] [InlineData("LA11")]
    public void Topology_rejectsMalformedLabels(string text) =>
        SpiderTopology.TryParseLabel(text, out _).Should().BeFalse();

    [Fact]
    public void Topology_mirrorIsAPointReflection_andAnInvolution()
    {
        SpiderTopology.MirrorLocal(0).Should().Be(7, "A1 ↔ B4");
        SpiderTopology.MirrorLocal(1).Should().Be(6, "A2 ↔ B3");
        for (int i = 0; i < 8; i++)
            SpiderTopology.MirrorLocal(SpiderTopology.MirrorLocal(i)).Should().Be(i);
    }

    [Fact]
    public void Topology_sanitizeDropsBadAndRepeatedCells_keepingRolesAligned()
    {
        var pattern = new GlobalLensPattern
        {
            Order = [3, 99, 3, -1, 8, 0],
            Roles = [LensRole.Accent, LensRole.Primary, LensRole.Secondary, LensRole.Primary, LensRole.Off, LensRole.Secondary],
        };

        var (cells, roles) = SpiderTopology.Sanitize(pattern);

        cells.Should().Equal(3, 8, 0);
        roles.Should().Equal(LensRole.Accent, LensRole.Off, LensRole.Secondary);
    }

    // ── Relationship transforms (pure) ─────────────────────────────────────

    private static readonly float[] BaseHeat = [0f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f];

    private static float[] Activate(LensRelationship r, float[]? offset = null, float[]? independent = null) =>
        SpiderLensRelationships.Activation(r, BaseHeat, () => offset ?? throw new InvalidOperationException("offset"), () => independent ?? throw new InvalidOperationException("independent"));

    [Fact]
    public void Activation_identical_copiesTheBase()
    {
        var derived = Activate(LensRelationship.Identical);

        derived.Should().Equal(BaseHeat);
        derived.Should().NotBeSameAs(BaseHeat, "the derived array is its own, so shaping one fixture cannot change the other");
    }

    [Fact]
    public void Activation_mirrored_reflectsEachLensToTheOppositeArmAndEnd() =>
        Activate(LensRelationship.Mirrored).Should().Equal(0.7f, 0.6f, 0.5f, 0.4f, 0.3f, 0.2f, 0.1f, 0f);

    [Fact]
    public void Activation_complementary_isLitWhereTheBaseIsDark() =>
        Activate(LensRelationship.Complementary).Should().Equal(
            BaseHeat.Select(h => 1f - h).ToArray());

    [Fact]
    public void Activation_offsetAndIndependent_takeTheirOwnPattern_andOnlyWhenAsked()
    {
        var shifted = new float[] { 1, 0, 0, 0, 0, 0, 0, 0 };
        var own     = new float[] { 0, 0, 0, 0, 1, 1, 1, 1 };

        Activate(LensRelationship.Offset, offset: shifted).Should().Equal(shifted);
        Activate(LensRelationship.Independent, independent: own).Should().Equal(own);

        // The other relationships must not evaluate them (the lambdas above throw if they do).
        Activate(LensRelationship.Mirrored).Should().HaveCount(8);
    }

    private static SpiderLensColorSource P(PaletteRole r) => SpiderLensColorSource.FromRole(r);

    [Fact]
    public void Colors_complementarySwapsRoles_andLeavesOffAndExplicitAlone()
    {
        SpiderLensRelationships.Complement(P(PaletteRole.Primary)).Role.Should().Be(PaletteRole.Secondary);
        SpiderLensRelationships.Complement(P(PaletteRole.Secondary)).Role.Should().Be(PaletteRole.Primary);
        SpiderLensRelationships.Complement(P(PaletteRole.Accent)).Role.Should().Be(PaletteRole.Primary);
        SpiderLensRelationships.Complement(SpiderLensColorSource.Off).Kind.Should().Be(SpiderLensColorSourceKind.Off);

        var explicitColor = SpiderLensColorSource.FromColor(new RgbColor(0.2f, 0.4f, 0.6f));
        SpiderLensRelationships.Complement(explicitColor).Should().Be(explicitColor);
    }

    [Theory]
    [InlineData(PaletteRole.Primary,   1, PaletteRole.Secondary)]
    [InlineData(PaletteRole.Secondary, 1, PaletteRole.Accent)]
    [InlineData(PaletteRole.Accent,    1, PaletteRole.Primary)]
    [InlineData(PaletteRole.Primary,   2, PaletteRole.Accent)]
    [InlineData(PaletteRole.Primary,   3, PaletteRole.Primary)]
    [InlineData(PaletteRole.Primary,  -1, PaletteRole.Accent)]
    public void Colors_offsetAdvancesRolesAroundThePalette(PaletteRole from, int steps, PaletteRole expected) =>
        SpiderLensRelationships.Rotate(P(from), steps).Role.Should().Be(expected);

    [Fact]
    public void Colors_mirroredFollowsTheSameReflectionAsActivation()
    {
        var armA = P(PaletteRole.Primary); var armB = P(PaletteRole.Accent);
        var @base = new[] { armA, armA, armA, armA, armB, armB, armB, armB };

        var mirrored = SpiderLensRelationships.Colors(LensRelationship.Mirrored, @base, 1, @base);

        mirrored.Take(4).Should().OnlyContain(s => s.Role == PaletteRole.Accent, "arm A takes arm B's colour");
        mirrored.Skip(4).Should().OnlyContain(s => s.Role == PaletteRole.Primary);
    }

    // ── Relationship-derived patterns through the engine ───────────────────

    [Fact]
    public void Default_isIdenticalOnBothFixtures_exactlyAsBeforeM5()
    {
        var intents = Run(new MotionEngine(), LensProfile(Lens()), 0f);

        LitCells(intents).Should().Equal(0, 8);
        Segments(intents, "Spider L").Should().Equal(Segments(intents, "Spider R"));
        Segments(intents, "Spider L")[0].Should().Be(Red);
    }

    [Fact]
    public void Activation_throughTheEngine_eachRelationshipReadsCorrectly()
    {
        // Chase, runner 1, phase 0: the base lights only A1 (local 0).
        int[] Lit(LensRelationship r, Action<SpiderLensAnimationSettings>? _ = null, SpiderLensAnimationSettings? extra = null) =>
            LitCells(Run(new MotionEngine(), LensProfile(Lens(extra) with { ActivationRelationship = r }), 0f));

        Lit(LensRelationship.Identical).Should().Equal(0, 8);
        Lit(LensRelationship.Mirrored).Should().Equal(new[] { 0, 15 }, "L-A1 against R-B4");
        Lit(LensRelationship.Complementary).Should().Equal(new[] { 0, 9, 10, 11, 12, 13, 14, 15 }, "L-A1 on L; R is lit wherever L is dark: everything but R-A1");

        Lit(LensRelationship.Offset, extra: new SpiderLensAnimationSettings { RelationshipOffset = 0.25f })
            .Should().Equal(new[] { 0, 10 }, "a quarter cycle on the serpentine path is two lenses further along: A3");

        Lit(LensRelationship.Independent, extra: new SpiderLensAnimationSettings { IndependentPattern = MotionPatternKind.Alternating })
            .Should().Equal(new[] { 0, 8, 9, 10, 11 }, "R runs Alternating on its own: all of arm A");
    }

    [Fact]
    public void Activation_complementary_lightsExactlyTheLensesLeftDark()
    {
        var intents = Run(new MotionEngine(), LensProfile(Lens() with { ActivationRelationship = LensRelationship.Complementary }), 0f);

        var l = Segments(intents, "Spider L").Select(c => !c.Equals(Black)).ToArray();
        var r = Segments(intents, "Spider R").Select(c => !c.Equals(Black)).ToArray();
        for (int i = 0; i < 8; i++) (l[i] ^ r[i]).Should().BeTrue($"lens {i}: exactly one of the pair is lit");
    }

    [Fact]
    public void Activation_andColor_areIndependentRelationships()
    {
        // Activation identical, colour complementary: the same lenses are lit, in different colours.
        var intents = Run(new MotionEngine(), LensProfile(Lens() with { ColorRelationship = LensRelationship.Complementary }), 0f);

        LitCells(intents).Should().Equal(0, 8);
        Segments(intents, "Spider L")[0].Should().Be(Red);
        Segments(intents, "Spider R")[0].Should().Be(Blue);

        // And the reverse: activation mirrored, colour left identical.
        intents = Run(new MotionEngine(), LensProfile(Lens() with { ActivationRelationship = LensRelationship.Mirrored }), 0f);
        Segments(intents, "Spider L")[0].Should().Be(Red);
        Segments(intents, "Spider R")[7].Should().Be(Red);
    }

    // Everything lit, so colour assignment is visible on every lens: CenterOut at 0.99 of a cycle.
    private static Dictionary<Guid, FixtureIntent> AllLitWith(SpiderLensAnimationSettings s) =>
        Run(new MotionEngine(), LensProfile(Lens(s) with { Pattern = MotionPatternKind.CenterOut, StepSeconds = 100f }), 99f);

    [Fact]
    public void Color_perArm_andEachRelationship()
    {
        var withArmB = new SpiderLensAnimationSettings { ArmBForeground = P(PaletteRole.Accent) };

        var identical = AllLitWith(withArmB);
        LitCells(identical).Should().HaveCount(16, "all sixteen lit at once");
        Segments(identical, "Spider L").Take(4).Should().OnlyContain(c => c.Equals(Red));
        Segments(identical, "Spider L").Skip(4).Should().OnlyContain(c => c.Equals(Green), "Arm B takes ArmBForeground");
        Segments(identical, "Spider R").Should().Equal(Segments(identical, "Spider L"));

        var mirrored = AllLitWith(withArmB with { ColorRelationship = LensRelationship.Mirrored });
        Segments(mirrored, "Spider R").Take(4).Should().OnlyContain(c => c.Equals(Green), "R-A takes L-B's colour");
        Segments(mirrored, "Spider R").Skip(4).Should().OnlyContain(c => c.Equals(Red));

        var complementary = AllLitWith(withArmB with { ColorRelationship = LensRelationship.Complementary });
        Segments(complementary, "Spider R").Take(4).Should().OnlyContain(c => c.Equals(Blue), "Primary → Secondary");
        Segments(complementary, "Spider R").Skip(4).Should().OnlyContain(c => c.Equals(Red), "Accent → Primary");

        var offset = AllLitWith(withArmB with { ColorRelationship = LensRelationship.Offset, ColorOffsetSteps = 1 });
        Segments(offset, "Spider R").Take(4).Should().OnlyContain(c => c.Equals(Blue), "Primary → Secondary");
        Segments(offset, "Spider R").Skip(4).Should().OnlyContain(c => c.Equals(Red), "Accent → Primary");

        var independent = AllLitWith(withArmB with { ColorRelationship = LensRelationship.Independent, IndependentForeground = P(PaletteRole.Secondary) });
        Segments(independent, "Spider R").Should().OnlyContain(c => c.Equals(Blue));
        Segments(independent, "Spider L").Take(4).Should().OnlyContain(c => c.Equals(Red), "L is untouched by R's independent colour");
    }

    // ── Global choreography ────────────────────────────────────────────────

    private static SpiderLensAnimationSettings Global(int[] order, LensRole[]? roles = null, int runner = 1) =>
        Lens() with { RunnerSize = runner, Global = new GlobalLensPattern { Order = order, Roles = roles } };

    [Theory]
    [MemberData(nameof(AllCells))]
    public void EveryCell_isIndividuallyAddressable_andLightsOnlyItself(int cell)
    {
        var intents = Run(new MotionEngine(), LensProfile(Global([cell])), 0f);

        LitCells(intents).Should().Equal(cell);
        var lit = Segments(intents, cell < 8 ? "Spider L" : "Spider R");
        lit[SpiderTopology.LocalIndex(cell)].Should().Be(Red);
    }

    public static TheoryData<int> AllCells() => new(Enumerable.Range(0, SpiderTopology.CellCount));

    [Fact]
    public void ZeroLenses_isAValidState_everySegmentDark()
    {
        var intents = Run(new MotionEngine(), LensProfile(Global([])), 0f);

        LitCells(intents).Should().BeEmpty();
        Segments(intents, "Spider L").Should().OnlyContain(c => c.Equals(Black));
        Segments(intents, "Spider R").Should().OnlyContain(c => c.Equals(Black));
    }

    [Fact]
    public void AllSixteenLenses_canBeLitAtOnce()
    {
        var intents = Run(new MotionEngine(), LensProfile(Global(Enumerable.Range(0, 16).ToArray(), runner: 16)), 0f);

        LitCells(intents).Should().Equal(Enumerable.Range(0, 16));
    }

    [Fact]
    public void ArbitraryOrder_acrossAllFourArms_isFollowedExactly()
    {
        // The requirements' worked example: one corresponding lens stepping L-A → L-B → R-A → R-B.
        int[] order = [SpiderTopology.CellOf(0, 0, 1), SpiderTopology.CellOf(0, 1, 1), SpiderTopology.CellOf(1, 0, 1), SpiderTopology.CellOf(1, 1, 1)];
        var engine  = new MotionEngine();
        var profile = LensProfile(Lens() with { StepSeconds = 4f, Global = new GlobalLensPattern { Order = order } });

        var steps = new List<int[]> { LitCells(Run(engine, profile, 0f)) };
        for (int i = 0; i < 4; i++) steps.Add(LitCells(Run(engine, profile, 1f)));   // 1 s of a 4 s cycle = one entry

        steps[0].Should().Equal(1);      // L-A2
        steps[1].Should().Equal(5);      // L-B2
        steps[2].Should().Equal(9);      // R-A2
        steps[3].Should().Equal(13);     // R-B2
        steps[4].Should().Equal(new[] { 1 }, "and it loops back to the first");
    }

    [Fact]
    public void GlobalSplit_givesEachFixtureItsOwnEightCells()
    {
        var intents = Run(new MotionEngine(), LensProfile(Global([2, 11])), 0f);

        // Phase 0, runner 1 → entry 0 only: cell 2 is Spider L's local lens 2; Spider R is wholly dark.
        Segments(intents, "Spider L")[2].Should().Be(Red);
        Segments(intents, "Spider R").Should().OnlyContain(c => c.Equals(Black));
    }

    [Fact]
    public void GlobalSequencing_stepsOnTheSharedMusicalClock()
    {
        var engine  = new MotionEngine();
        var profile = LensProfile(Lens() with
        {
            Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
            Global = new GlobalLensPattern { Order = [0, 8, 4, 12] },
        });

        int[] At(float phase) => LitCells(Run(engine, profile, 0.05f, audio: Locked(phase)));

        At(0.9f).Should().Equal(0);
        At(0.95f).Should().Equal(new[] { 0 }, "no beat yet");
        At(0.05f).Should().Equal(new[] { 8 }, "the wrap is the beat: on to R-A1");
        At(0.5f).Should().Equal(8);
        At(0.05f).Should().Equal(new[] { 4 }, "and the next beat: L-B1");
    }

    [Fact]
    public void EachLens_isAssignableToPrimarySecondaryAccentOrOff()
    {
        var settings = Global([0, 1, 2, 3, 8, 12], [LensRole.Primary, LensRole.Secondary, LensRole.Accent, LensRole.Off, LensRole.Accent, LensRole.Secondary], runner: 16);

        var intents = Run(new MotionEngine(), LensProfile(settings), 0f);

        var l = Segments(intents, "Spider L");
        l[0].Should().Be(Red); l[1].Should().Be(Blue); l[2].Should().Be(Green);
        l[3].Should().Be(Black, "Off stays dark even inside the runner");
        Segments(intents, "Spider R")[0].Should().Be(Green);
        Segments(intents, "Spider R")[4].Should().Be(Blue);
        LitCells(intents).Should().Equal(0, 1, 2, 8, 12);
    }

    [Fact]
    public void AnEntryWithNoRole_takesTheProfilesForeground()
    {
        var settings = Global([5]) with { Foreground = P(PaletteRole.Secondary) };

        Segments(Run(new MotionEngine(), LensProfile(settings), 0f), "Spider L")[5].Should().Be(Blue);
    }

    [Fact]
    public void Global_ignoresTheRelationshipFields()
    {
        var plain = Run(new MotionEngine(), LensProfile(Global([0, 9])), 0f);
        var noisy = Run(new MotionEngine(), LensProfile(Global([0, 9]) with
        {
            ActivationRelationship = LensRelationship.Mirrored, ColorRelationship = LensRelationship.Complementary,
        }), 0f);

        LitCells(noisy).Should().Equal(LitCells(plain));
        Segments(noisy, "Spider L").Should().Equal(Segments(plain, "Spider L"));
    }

    [Fact]
    public void ABackFixtureStageLeftOff_isNeverReactivated_andTheOtherStillGetsItsHalf()
    {
        var intents = Active("Spider L");     // Spider R inactive

        Run(new MotionEngine(), LensProfile(Global([0, 9], runner: 16)), 0f, intents);

        intents[Id("Spider R")].IsActive.Should().BeFalse();
        intents[Id("Spider R")].SegmentColors.Should().BeNull();
        Segments(intents, "Spider L")[0].Should().Be(Red);
    }

    // ── Spider C isolation ─────────────────────────────────────────────────

    [Fact]
    public void SpiderC_takesNoPairSettings_itsOwnEightLensAreUnchanged()
    {
        var baseline = Lens() with { Pattern = MotionPatternKind.Alternating };
        var withPairSettings = baseline with
        {
            ActivationRelationship = LensRelationship.Mirrored,
            ColorRelationship      = LensRelationship.Complementary,
            IndependentPattern     = MotionPatternKind.Mirror,
            IndependentForeground  = P(PaletteRole.Accent),
            Global                 = new GlobalLensPattern { Order = [3, 12] },
        };

        var plain = Run(new MotionEngine(), LensProfile(baseline, FixtureGroup.Curtain), 0f);
        var other = Run(new MotionEngine(), LensProfile(withPairSettings, FixtureGroup.Curtain), 0f);

        Segments(other, "Spider C").Should().Equal(Segments(plain, "Spider C"));
        Segments(plain, "Spider C").Count(c => !c.Equals(Black)).Should().Be(4, "Alternating at phase 0 lights Arm A's four lenses");
    }


    [Fact]
    public void SpiderC_isNotTouchedByTheSpidersScope()
    {
        var intents = Run(new MotionEngine(), LensProfile(Global(Enumerable.Range(0, 16).ToArray(), runner: 16)), 0f);

        intents[Id("Spider C")].SegmentColors.Should().BeNull("the Spiders scope is Spider L and R only");
    }

    [Fact]
    public void SpiderC_aGlobalPatternAuthoredForTheCurtainScope_isIgnored()
    {
        var intents = Run(new MotionEngine(), LensProfile(Global([15]), FixtureGroup.Curtain), 0f);

        // Falls back to the ordinary eight-lens pattern: a runner at A1, not the (out-of-range) cell 15.
        Segments(intents, "Spider C")[0].Should().Be(Red);
        Segments(intents, "Spider C").Count(c => !c.Equals(Black)).Should().Be(1);
    }

    // ── Beat-stepped arm movement ──────────────────────────────────────────

    private static SpiderMovementSettings Stepped(SpiderMovementSettings? s = null) =>
        (s ?? new SpiderMovementSettings()) with { Mode = SpiderMovementMode.BeatStepped };

    private static MotionProfile MoveProfile(SpiderMovementSettings settings, string scope = FixtureGroup.Spiders) => new()
    {
        Name = "move",
        SpiderMovement = new Dictionary<string, SpiderMovementSettings> { [scope] = settings },
    };

    private static (float LA, float LB, float RA, float RB) Tilts(Dictionary<Guid, FixtureIntent> intents)
    {
        var l = intents[Id("Spider L")].SpiderMotion!.Value;
        var r = intents[Id("Spider R")].SpiderMotion!.Value;
        return (l.TiltA, l.TiltB, r.TiltA, r.TiltB);
    }

    /// <summary>One beat: a phase wrap on a locked clock (a high phase, then a low one).</summary>
    private static void Beat(MotionEngine engine, MotionProfile profile, Dictionary<Guid, FixtureIntent>? intents = null)
    {
        engine.Evolve(profile, Locked(0.9f), 0.01f, intents ?? Active(), Rig, Palette);
        engine.Evolve(profile, Locked(0.05f), 0.01f, intents ?? Active(), Rig, Palette);
    }

    private static Dictionary<Guid, FixtureIntent> Tick(MotionEngine engine, MotionProfile profile, float dt = 0.01f, AudioSnapshot? audio = null)
    {
        var intents = Active();
        engine.Evolve(profile, audio, dt, intents, Rig, Palette);
        return intents;
    }

    [Fact]
    public void Stepped_movesOnBeats_andHoldsBetweenThem()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped());

        Tick(engine, profile, audio: Locked(0.9f));                       // first locked frame: nothing to step on
        Tilts(Tick(engine, profile, audio: Locked(0.95f))).LA.Should().BeApproximately(0f, 1e-5f, "starts at the middle of the band");

        Tilts(Tick(engine, profile, audio: Locked(0.05f))).LA.Should().BeApproximately(0.1f, 1e-5f, "the beat: one step");
        Tilts(Tick(engine, profile, audio: Locked(0.5f))).LA.Should().BeApproximately(0.1f, 1e-5f, "held between beats");
        Tilts(Tick(engine, profile, audio: Locked(0.05f))).LA.Should().BeApproximately(0.2f, 1e-5f);
    }

    [Fact]
    public void Stepped_everyTwoBeats_whenAsked()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings { StepBeats = ChaseStepBeats.Two }));

        Tick(engine, profile, audio: Locked(0.9f));
        Tilts(Tick(engine, profile, audio: Locked(0.05f))).LA.Should().BeApproximately(0f, 1e-5f, "one beat of two");
        Tick(engine, profile, audio: Locked(0.9f));
        Tilts(Tick(engine, profile, audio: Locked(0.05f))).LA.Should().BeApproximately(0.1f, 1e-5f);
    }

    [Fact]
    public void Stepped_fallsBackToATimer_whenThereIsNoMusic()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped());

        Tilts(Tick(engine, profile, 0.3f)).LA.Should().BeApproximately(0f, 1e-5f, "0.3 s < the 0.5 s default beat");
        Tilts(Tick(engine, profile, 0.3f)).LA.Should().BeApproximately(0.1f, 1e-5f, "0.6 s ≥ 0.5 s: stepped");
    }

    [Fact]
    public void Stepped_bouncesAtTheEndsOfItsBand_withoutJumping()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings { StepSize = 0.1f, StepMin = -0.5f, StepMax = 0.5f }));
        Tick(engine, profile, audio: Locked(0.9f));

        var positions = new List<float>();
        for (int i = 0; i < 14; i++)
        {
            Tick(engine, profile, audio: Locked(0.9f));
            positions.Add(Tilts(Tick(engine, profile, audio: Locked(0.05f))).LA);
        }

        positions.Take(5).Should().BeEquivalentTo(new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f }, o => o.WithStrictOrdering().Using<float>(c => c.Subject.Should().BeApproximately(c.Expectation, 1e-4f)).WhenTypeIs<float>());
        positions[5].Should().BeApproximately(0.4f, 1e-4f, "reflected at the top, not clamped");
        positions.Max().Should().BeLessThanOrEqualTo(0.5f + 1e-4f);
        positions.Min().Should().BeGreaterThanOrEqualTo(-0.5f - 1e-4f);
        for (int i = 1; i < positions.Count; i++)
            Math.Abs(positions[i] - positions[i - 1]).Should().BeLessThanOrEqualTo(0.1f + 1e-4f, "never more than one step at a time");
    }

    [Fact]
    public void Stepped_aStationaryPeriod_isValid()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings { StepSize = 0f }));
        Tick(engine, profile, audio: Locked(0.9f));

        for (int i = 0; i < 6; i++)
        {
            Tick(engine, profile, audio: Locked(0.9f));
            Tilts(Tick(engine, profile, audio: Locked(0.05f))).LA.Should().BeApproximately(0f, 1e-5f);
        }
    }

    // Each case: grouping, relationship, then the expected tilts of L-A, L-B, R-A, R-B after one step
    // from a [-0.2, 0.6] band (start 0.2 → 0.3; the band's middle is 0.2, so Opposing gives 0.4 - 0.3 + ... = 0.1).
    [Theory]
    [InlineData(ArmGrouping.AllFour,   ArmRelationship.Identical, 0.3f,  0.3f,  0.3f,  0.3f)]
    [InlineData(ArmGrouping.AllFour,   ArmRelationship.Mirrored,  0.3f,  0.3f,  0.3f,  0.3f)]   // one group: nothing to mirror against
    [InlineData(ArmGrouping.ByFixture, ArmRelationship.Identical, 0.3f,  0.3f,  0.3f,  0.3f)]
    [InlineData(ArmGrouping.ByFixture, ArmRelationship.Mirrored,  0.3f,  0.3f, -0.3f, -0.3f)]
    [InlineData(ArmGrouping.ByFixture, ArmRelationship.Opposing,  0.3f,  0.3f,  0.1f,  0.1f)]
    [InlineData(ArmGrouping.ByArm,     ArmRelationship.Mirrored,  0.3f, -0.3f,  0.3f, -0.3f)]
    [InlineData(ArmGrouping.ByArm,     ArmRelationship.Opposing,  0.3f,  0.1f,  0.3f,  0.1f)]
    [InlineData(ArmGrouping.Crossed,   ArmRelationship.Mirrored,  0.3f, -0.3f, -0.3f,  0.3f)]
    [InlineData(ArmGrouping.Crossed,   ArmRelationship.Opposing,  0.3f,  0.1f,  0.1f,  0.3f)]
    public void Stepped_coordinatesFourArmsOrTwoPlusTwo(
        ArmGrouping grouping, ArmRelationship relationship, float la, float lb, float ra, float rb)
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings
        {
            StepSize = 0.1f, StepMin = -0.2f, StepMax = 0.6f, Grouping = grouping, Relationship = relationship,
        }));

        Tick(engine, profile, audio: Locked(0.9f));
        var (a, b, c, d) = Tilts(Tick(engine, profile, audio: Locked(0.05f)));

        a.Should().BeApproximately(la, 1e-4f, "L-A");
        b.Should().BeApproximately(lb, 1e-4f, "L-B");
        c.Should().BeApproximately(ra, 1e-4f, "R-A");
        d.Should().BeApproximately(rb, 1e-4f, "R-B");
    }

    [Fact]
    public void Stepped_neverExceedsTheMechanicalRange_whateverItIsAskedFor()
    {
        var engine = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings
        {
            StepSize = 0.7f, StepMin = -3f, StepMax = 3f, Grouping = ArmGrouping.Crossed, Relationship = ArmRelationship.Opposing,
        }));
        Tick(engine, profile, audio: Locked(0.9f));

        float lo = 0f, hi = 0f;
        for (int i = 0; i < 100; i++)
        {
            Tick(engine, profile, audio: Locked(0.9f));
            var (a, b, c, d) = Tilts(Tick(engine, profile, audio: Locked(0.05f)));
            foreach (var t in new[] { a, b, c, d })
            {
                t.Should().BeInRange(-1f, 1f);
                lo = Math.Min(lo, t); hi = Math.Max(hi, t);
            }
        }

        hi.Should().BeGreaterThan(0.9f, "it does use the range it is allowed");
        lo.Should().BeLessThan(-0.9f);
    }

    [Fact]
    public void Stepped_aBandAuthoredBackwards_isOrdered()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings { StepMin = 0.5f, StepMax = -0.5f }));

        Tilts(Tick(engine, profile)).LA.Should().BeApproximately(0f, 1e-5f);
    }

    [Fact]
    public void Stepped_neverActivatesOrMovesAnInactiveFixture()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped());
        var intents = Active("Spider L");

        Beat(engine, profile, intents);

        intents[Id("Spider R")].IsActive.Should().BeFalse();
        intents[Id("Spider R")].SpiderMotion.Should().BeNull();
        intents[Id("Spider L")].SpiderMotion.Should().NotBeNull();
    }

    [Fact]
    public void Stepped_onSpiderC_neverMoves_itFallsBackToItsFixedPosition()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped(new SpiderMovementSettings { FixedTiltA = 0f, FixedTiltB = -6f / 45f, StepSize = 0.5f }), FixtureGroup.Curtain);
        Tick(engine, profile, audio: Locked(0.9f));

        for (int i = 0; i < 20; i++)
        {
            Tick(engine, profile, audio: Locked(0.9f));
            var motion = Tick(engine, profile, audio: Locked(0.05f))[Id("Spider C")].SpiderMotion!.Value;

            motion.TiltA.Should().Be(0f, "Spider C's Arm A is damaged and must never move");
            motion.TiltB.Should().BeApproximately(-6f / 45f, 1e-5f);
        }
    }

    [Fact]
    public void Stepped_onTheSpidersScope_leavesSpiderCAlone()
    {
        var engine = new MotionEngine();
        var intents = Active();
        engine.Evolve(MoveProfile(Stepped()), Locked(0.9f), 0.01f, intents, Rig, Palette);
        engine.Evolve(MoveProfile(Stepped()), Locked(0.05f), 0.01f, intents, Rig, Palette);

        intents[Id("Spider C")].SpiderMotion.Should().BeNull();
    }

    // ── M0 freeze / release across forced handovers ────────────────────────

    [Fact]
    public void Stepped_holdsItsArmsAcrossAForcedHandover_andEasesOut()
    {
        var engine  = new MotionEngine();
        var profile = MoveProfile(Stepped());
        Tick(engine, profile, audio: Locked(0.9f));
        Tick(engine, profile, audio: Locked(0.05f));
        var held = Tilts(Tick(engine, profile, audio: Locked(0.5f)));
        held.LA.Should().BeApproximately(0.1f, 1e-5f);

        engine.FreezeSpiderMotion();                // what SetVibe / SetProfileOverrides do

        for (int i = 0; i < 6; i++)
        {
            Tick(engine, profile, audio: Locked(0.9f));
            Tilts(Tick(engine, profile, audio: Locked(0.05f))).Should().Be(held, "beats keep arriving, but the arms must not move mid-handover");
        }

        engine.UnfreezeSpiderMotion();
        Tick(engine, profile, audio: Locked(0.9f));
        var after = Tilts(Tick(engine, profile, 0.1f, Locked(0.5f)));

        Math.Abs(after.LA - held.LA).Should().BeLessThanOrEqualTo(0.1f + 1e-4f, "released: no jump larger than one step");
    }

    [Fact]
    public void Stepped_aNewlyFrozenProfile_holdsEvenWhenTheIncomingOneAuthorsDifferentMovement()
    {
        var engine = new MotionEngine();
        var first  = MoveProfile(Stepped(new SpiderMovementSettings { StepSize = 0.2f }));
        Tick(engine, first, audio: Locked(0.9f));
        Tick(engine, first, audio: Locked(0.05f));
        var held = Tilts(Tick(engine, first, audio: Locked(0.5f)));

        engine.FreezeSpiderMotion();
        var incoming = MoveProfile(new SpiderMovementSettings { Mode = SpiderMovementMode.Fixed, FixedTiltA = -0.9f, FixedTiltB = -0.9f });

        Tilts(Tick(engine, incoming)).Should().Be(held);
    }

    // ── One shared clock ───────────────────────────────────────────────────

    [Fact]
    public void ArmMovement_andLensChoreography_stepOnTheSameBeat()
    {
        var engine = new MotionEngine();
        var profile = new MotionProfile
        {
            Name = "both",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings> { [FixtureGroup.Spiders] = Stepped() },
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Spiders] = Lens() with
                {
                    Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One,
                    Global = new GlobalLensPattern { Order = [0, 4, 8, 12] },
                },
            },
        };

        (float Tilt, int[] Lit) At(float phase)
        {
            var intents = Active();
            engine.Evolve(profile, Locked(phase), 0.05f, intents, Rig, Palette);
            return (Tilts(intents).LA, LitCells(intents));
        }

        At(0.9f);
        var between = At(0.95f);
        var beat    = At(0.05f);

        beat.Tilt.Should().NotBe(between.Tilt, "the arms stepped on the beat");
        beat.Lit.Should().NotEqual(between.Lit, "and the lenses stepped on the same one");
    }

    // ── Authoring output ───────────────────────────────────────────────────

    [Fact]
    public void ProfileSource_emitsGlobalPatternsAndSteppedMovement_soTheyCanBePromoted()
    {
        var profile = new MotionProfile
        {
            Name = "x",
            SpiderMovement = new Dictionary<string, SpiderMovementSettings>
            {
                [FixtureGroup.Spiders] = Stepped(new SpiderMovementSettings { Grouping = ArmGrouping.Crossed, Relationship = ArmRelationship.Opposing }),
            },
            SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
            {
                [FixtureGroup.Spiders] = Lens() with
                {
                    ActivationRelationship = LensRelationship.Mirrored,
                    Global = new GlobalLensPattern { Order = [0, 4, 8, 12], Roles = [LensRole.Primary, LensRole.Off, LensRole.Accent, LensRole.Secondary] },
                },
            },
        };

        string emitted   = ProfileSource.Emit(profile);
        string collapsed = string.Join(' ', emitted.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        collapsed.Should().Contain("Mode = SpiderMovementMode.BeatStepped")
                 .And.Contain("Grouping = ArmGrouping.Crossed")
                 .And.Contain("Relationship = ArmRelationship.Opposing")
                 .And.Contain("ActivationRelationship = LensRelationship.Mirrored")
                 .And.Contain("Order = [0, 4, 8, 12]")
                 .And.Contain("Roles = [LensRole.Primary, LensRole.Off, LensRole.Accent, LensRole.Secondary]");
        emitted.Should().Contain("beat-stepped arms").And.Contain("global lens choreography over 4 lens(es)");
    }

    // ── The engines stay in their lanes ────────────────────────────────────

    [Theory]
    [InlineData("StageEngine.cs")]
    [InlineData("TransitionEngine.cs")]
    [InlineData("ColorEngine.cs")]
    public void NoOtherEngine_knowsTheSpiderTopology(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "Aurora.Show", "Engines", file));

        text.Should().NotContain("SpiderTopology").And.NotContain("SpiderLensField").And.NotContain("BeatStepped");
    }
}
