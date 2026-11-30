namespace Aurora.Show.Tests;

/// <summary>
/// M2 — Motion's Pixel Bar: a base with at most one animation over it, as pure geometry
/// (<see cref="PixelBarPatterns"/>), as a stateful runner, and through <see cref="MotionEngine"/>.
/// Synthetic profiles only; no catalog Vibe uses the bar yet.
/// </summary>
public sealed class PixelBarMotionTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

    private static readonly RgbColor Red   = new(1f, 0f, 0f);
    private static readonly RgbColor Blue  = new(0f, 0f, 1f);
    private static readonly RgbColor Green = new(0f, 1f, 0f);
    private static readonly RgbColor StageColor = new(0.2f, 0.4f, 0.6f);

    private static ColorPalette Palette => new() { Primary = Red, Secondary = Blue, Accent = Green };

    private const float Tol = 1e-3f;

    private static void Near(RgbColor actual, RgbColor expected, string because = "")
    {
        actual.R.Should().BeApproximately(expected.R, Tol, because);
        actual.G.Should().BeApproximately(expected.G, Tol, because);
        actual.B.Should().BeApproximately(expected.B, Tol, because);
    }

    // ── Harness ──────────────────────────────────────────────────────────

    private static Dictionary<Guid, FixtureIntent> Intents(bool barActive = true)
    {
        var intents = Rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = true, Dimmer = 0.6f, Color = StageColor });
        intents[Bar.Id] = intents[Bar.Id] with { IsActive = barActive };
        return intents;
    }

    private static RgbColor[] Tick(MotionEngine engine, MotionProfile profile, float dt = 1f, AudioSnapshot? audio = null,
        ColorPalette? palette = null)
    {
        var intents = Intents();
        engine.Evolve(profile, audio, dt, intents, Rig, palette ?? Palette);
        return intents[Bar.Id].SegmentColors!.ToArray();
    }

    private static MotionProfile Profile(PixelBarBase? b = null, PixelBarAnimation? a = null) =>
        new() { Name = "bar", PixelBar = new PixelBarSettings { Base = b ?? new PixelBarBase(), Animation = a } };

    /// <summary>One animation step per one-second tick: Timer, exact seconds, no music.</summary>
    private static PixelBarAnimation Stepper(PixelBarAnimation a) =>
        a with { Timing = MotionTimingMode.Timer, StepSeconds = 1f, Colour = PixelBarColour.Primary, Strength = 1f };

    private static readonly PixelBarBase Dark = new() { Source = PixelBarBaseSource.Off };

    private static int[] Lit(float[] set) => Enumerable.Range(0, set.Length).Where(z => set[z] > 0.5f).ToArray();
    private static int[] Lit(RgbColor[] colors) => Enumerable.Range(0, colors.Length).Where(z => colors[z].R > 0.5f).ToArray();

    private static PixelBarAnimation Norm(PixelBarAnimation a) => PixelBarPatterns.Normalize(a);

    private static AudioSnapshot Locked(float phase, int bar = 0, float bpm = 120f) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = bpm },
            Beat        = new BeatState { Phase = phase, BarIndex = bar },
        },
    };

    // ── 1. Invariants ────────────────────────────────────────────────────

    [Fact]
    public void ANullPixelBar_changesNothing()
    {
        var before  = Intents();
        var after   = Intents();
        new MotionEngine().Evolve(new MotionProfile { Name = "x" }, null, 1f, after, Rig, Palette);

        after.Should().BeEquivalentTo(before);
        after[Bar.Id].SegmentColors.Should().BeNull("Motion says nothing, so Stage's solid colour stands");
    }

    [Fact]
    public void EveryPreset_underEveryTiming_producesExactlyEightColours_inRange()
    {
        foreach (var preset in PixelBarPresets.All)
        foreach (var motion in Enum.GetValues<PixelBarMotion>())
        foreach (var timing in Enum.GetValues<MotionTimingMode>())
        foreach (var mirror in new[] { false, true })
        {
            var engine = new MotionEngine(new Random(7));
            var profile = Profile(
                new PixelBarBase { Source = PixelBarBaseSource.Gradient, RoleC = PaletteRole.Accent, DriftSeconds = 3f, Level = 0.4f },
                preset.Animation with { Motion = motion, Timing = timing, Mirror = mirror, StepSeconds = 0.3f });

            for (int i = 0; i < 120; i++)
            {
                var audio = i % 40 < 20 ? Locked((i % 7) / 7f, i / 8) : null;
                var colors = Tick(engine, profile, 0.05f, audio);

                colors.Should().HaveCount(8, $"{preset.Name} {motion} {timing} mirror={mirror}");
                foreach (var c in colors)
                    new[] { c.R, c.G, c.B }.Should().OnlyContain(v => v >= 0f && v <= 1f && !float.IsNaN(v));
            }
        }
    }

    [Fact]
    public void AStageDisabledBar_isNeverActivated_andNeverGivenZones()
    {
        var intents = Intents(barActive: false);
        new MotionEngine().Evolve(Profile(a: Stepper(PixelBarPresets.Chase.Animation)), null, 1f, intents, Rig, Palette);

        intents[Bar.Id].IsActive.Should().BeFalse();
        intents[Bar.Id].SegmentColors.Should().BeNull();
    }

    [Fact]
    public void OnlyTheBarIsWritten()
    {
        var before = Intents();
        var after  = Intents();
        new MotionEngine().Evolve(Profile(a: Stepper(PixelBarPresets.Chase.Animation)), null, 1f, after, Rig, Palette);

        foreach (var f in Rig.Fixtures.Where(f => f.Id != Bar.Id))
            after[f.Id].Should().Be(before[f.Id], f.Name);
    }

    [Fact]
    public void MotionDoesNotAuthorUv_orTouchTheMasterDimmer()
    {
        var intents = Intents();
        new MotionEngine().Evolve(Profile(a: Stepper(PixelBarPresets.Chase.Animation)), null, 1f, intents, Rig, Palette);

        intents[Bar.Id].UV.Should().Be(0f);
        intents[Bar.Id].SegmentUv.Should().BeNull();
        intents[Bar.Id].Dimmer.Should().Be(0.6f, "Stage's level stands; Motion only decides what the zones show");
    }

    // ── 2. Base ──────────────────────────────────────────────────────────

    [Fact]
    public void Solid_usesRoleA_orStagesColourWhenUnset()
    {
        var withRole = PixelBarPatterns.BaseColors(new PixelBarBase { RoleA = PaletteRole.Accent }, Palette, StageColor, 0f);
        withRole.Should().OnlyContain(c => c == Green);

        var stage = PixelBarPatterns.BaseColors(new PixelBarBase(), Palette, StageColor, 0f);
        stage.Should().OnlyContain(c => c == StageColor, "an unset first anchor means the colour Stage rolled for this look");
    }

    [Fact]
    public void Off_isBlack()
    {
        PixelBarPatterns.BaseColors(Dark, Palette, StageColor, 0f).Should().OnlyContain(c => c == RgbColor.Black);
    }

    [Theory]
    [InlineData(PixelBarBlend.Hsv)]
    [InlineData(PixelBarBlend.Rgb)]
    public void TwoColourGradient_runsAtoB_acrossTheBar(PixelBarBlend blend)
    {
        var colors = PixelBarPatterns.BaseColors(
            new PixelBarBase { Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, Blend = blend },
            Palette, StageColor, 0f);

        Near(colors[0], Red);
        Near(colors[7], Blue);
        var expected = blend == PixelBarBlend.Hsv ? RgbColor.LerpHsv(Red, Blue, 3f / 7f) : RgbColor.Lerp(Red, Blue, 3f / 7f);
        Near(colors[3], expected, "zone 3 of 7 is three sevenths of the way");
    }

    [Fact]
    public void ThreeColourGradient_passesThroughTheMiddleAnchor()
    {
        var colors = PixelBarPatterns.BaseColors(
            new PixelBarBase
            {
                Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Accent, RoleC = PaletteRole.Secondary,
                Blend = PixelBarBlend.Rgb,
            },
            Palette, StageColor, 0f);

        Near(colors[0], Red);
        Near(colors[7], Blue);
        // Zones 0..7 sample positions 0, 2/7, 4/7, 6/7 ... of the two segments: zone 7/2 is the anchor, so zones 3 and 4 straddle it.
        Near(colors[3], RgbColor.Lerp(Red, Green, 6f / 7f));
        Near(colors[4], RgbColor.Lerp(Green, Blue, 1f / 7f));
    }

    [Fact]
    public void HsvKeepsASaturatedBlendVivid_whereRgbGoesGrey()
    {
        var hsv = PixelBarPatterns.BaseColors(
            new PixelBarBase { Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary }, Palette, StageColor, 0f);
        var rgb = PixelBarPatterns.BaseColors(
            new PixelBarBase { Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, Blend = PixelBarBlend.Rgb },
            Palette, StageColor, 0f);

        float Min(RgbColor c) => Math.Min(c.R, Math.Min(c.G, c.B));
        // Red to blue through HSV passes magenta (full red + blue); through RGB it dips to a dim purple.
        Min(hsv[3]).Should().BeLessThan(0.01f);
        Math.Max(hsv[3].R, Math.Max(hsv[3].G, hsv[3].B)).Should().BeApproximately(1f, Tol);
        Math.Max(rgb[3].R, Math.Max(rgb[3].G, rgb[3].B)).Should().BeLessThan(0.6f);
    }

    [Fact]
    public void Level_scalesTowardBlack_keepingHue()
    {
        var full = PixelBarPatterns.BaseColors(new PixelBarBase { RoleA = PaletteRole.Primary }, Palette, StageColor, 0f);
        var half = PixelBarPatterns.BaseColors(new PixelBarBase { RoleA = PaletteRole.Primary, Level = 0.5f }, Palette, StageColor, 0f);

        Near(half[0], new RgbColor(0.5f, 0f, 0f));
        full[0].Should().Be(Red);
    }

    [Fact]
    public void Drift_returnsToTheSameColoursAfterExactlyOneCycle()
    {
        var b = new PixelBarBase
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Accent, RoleC = PaletteRole.Secondary, DriftSeconds = 4f,
        };

        float phase = 0f;
        var start = PixelBarPatterns.BaseColors(b, Palette, StageColor, phase);
        for (int i = 0; i < 40; i++) phase = PixelBarPatterns.AdvancePhase(phase, b.DriftSeconds, 0.1f);

        var end = PixelBarPatterns.BaseColors(b, Palette, StageColor, phase);
        for (int z = 0; z < 8; z++) Near(end[z], start[z], $"zone {z}");
    }

    [Fact]
    public void Drift_isSeamlessAcrossTheWrap()
    {
        var b = new PixelBarBase
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, DriftSeconds = 10f,
        };

        var before = PixelBarPatterns.BaseColors(b, Palette, StageColor, 0.9999f);
        var after  = PixelBarPatterns.BaseColors(b, Palette, StageColor, 0f);
        for (int z = 0; z < 8; z++) Near(before[z], after[z], $"zone {z}: no jump when the phase wraps");
    }

    [Fact]
    public void Drift_forwardAndReverseMoveOppositeWays_andPingPongTurns()
    {
        PixelBarBase G(ProgressionMode d) => new()
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, DriftSeconds = 8f, DriftDirection = d,
        };

        var start = PixelBarPatterns.BaseColors(G(ProgressionMode.Forward), Palette, StageColor, 0f);
        var fwd   = PixelBarPatterns.BaseColors(G(ProgressionMode.Forward), Palette, StageColor, 1f / 8f);
        var rev   = PixelBarPatterns.BaseColors(G(ProgressionMode.Reverse), Palette, StageColor, 1f / 8f);

        for (int z = 0; z < 7; z++)
        {
            Near(fwd[z + 1], start[z], "forward: each colour moves one zone toward higher zones");
            Near(rev[z], start[z + 1], "reverse: each colour moves one zone toward lower zones");
        }

        // Ping-pong sweeps out and back: a quarter and three quarters of the cycle are the same place.
        var pp = G(ProgressionMode.PingPong);
        var outward = PixelBarPatterns.BaseColors(pp, Palette, StageColor, 0.25f);
        var back    = PixelBarPatterns.BaseColors(pp, Palette, StageColor, 0.75f);
        for (int z = 0; z < 8; z++) Near(outward[z], back[z]);
    }

    [Fact]
    public void ZeroSpread_isOneColourAtAnyInstant_andDriftCyclesIt()
    {
        var b = new PixelBarBase
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, SpreadZones = 0f, DriftSeconds = 4f,
        };

        var a = PixelBarPatterns.BaseColors(b, Palette, StageColor, 0.25f);
        a.Should().OnlyContain(c => c == a[0], "uniform at any instant");

        var later = PixelBarPatterns.BaseColors(b, Palette, StageColor, 0.5f);
        later[0].Should().NotBe(a[0], "but it cycles");
    }

    // ── 3. Runner geometry ───────────────────────────────────────────────

    private static int[][] Steps(PixelBarAnimation a, int n) =>
        Enumerable.Range(0, n).Select(s => Lit(PixelBarPatterns.HeadSet(Norm(a), s))).ToArray();

    [Fact]
    public void Forward_Reverse_PingPong_headPositions()
    {
        Steps(new PixelBarAnimation(), 10).Select(s => s.Single()).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 0, 1);
        Steps(new PixelBarAnimation { Direction = ProgressionMode.Reverse }, 5).Select(s => s.Single()).Should().Equal(0, 7, 6, 5, 4);
        Steps(new PixelBarAnimation { Direction = ProgressionMode.PingPong }, 16).Select(s => s.Single())
            .Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 6, 5, 4, 3, 2, 1, 0, 1);
    }

    [Fact]
    public void Mirror_isSymmetricAtEveryStep_andForwardRunsOutsideIn()
    {
        var steps = Steps(new PixelBarAnimation { Mirror = true, Heads = 2, Width = 2, Decay = 0f }, 12);
        foreach (var s in steps)
            s.Should().Equal(s.Select(z => 7 - z).OrderBy(z => z), "zone i and zone 7 − i are one position");

        Steps(new PixelBarAnimation { Mirror = true }, 5).Should().BeEquivalentTo(new[] {
            new[] { 0, 7 }, new[] { 1, 6 }, new[] { 2, 5 }, new[] { 3, 4 }, new[] { 0, 7 } }, o => o.WithStrictOrdering());

        Steps(new PixelBarAnimation { Mirror = true, Direction = ProgressionMode.Reverse }, 5).Skip(1).Should().BeEquivalentTo(new[] {
            new[] { 3, 4 }, new[] { 2, 5 }, new[] { 1, 6 }, new[] { 0, 7 } }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Opposed_twoHeadsStartAtOppositeEndsAndCross()
    {
        var steps = Steps(new PixelBarAnimation { Heads = 2, Opposed = true }, 6);

        steps[0].Should().Equal(0, 7);
        steps[1].Should().Equal(1, 6);
        steps[3].Should().Equal(new[] { 3, 4 }, "adjacent in the middle");
        steps[4].Should().Equal(new[] { 3, 4 }, "and past each other: head 0 on 4, head 1 on 3");
        steps[5].Should().Equal(2, 5);
    }

    [Fact]
    public void FourHeads_giveOddEvenAlternating()
    {
        var steps = Steps(new PixelBarAnimation { Heads = 4 }, 4);
        steps[0].Should().Equal(0, 2, 4, 6);
        steps[1].Should().Equal(1, 3, 5, 7);
        steps[2].Should().Equal(0, 2, 4, 6);
    }

    [Fact]
    public void AlternatingEnds_isTheNamedSequence_andNotPingPongOrOpposed()
    {
        var ends = Steps(new PixelBarAnimation { Order = PixelBarOrder.AlternatingEnds }, 8).Select(s => s.Single() + 1).ToArray();
        ends.Should().Equal(1, 8, 2, 7, 3, 6, 4, 5);

        var pingPong = Steps(new PixelBarAnimation { Direction = ProgressionMode.PingPong }, 8).Select(s => s.Single() + 1).ToArray();
        var opposed  = Steps(new PixelBarAnimation { Heads = 2, Opposed = true }, 8);

        ends.Should().NotEqual(pingPong);
        ends.Should().NotEqual(opposed.Select(s => s[0] + 1), "Opposed runs two heads along the same line; Alternating Ends is one head hopping");
        PixelBarPatterns.Sequence(PixelBarOrder.AlternatingEnds, 4).Should().Equal(new[] { 0, 3, 1, 2 }, "mirrored: the two outer pairs first");
    }

    [Fact]
    public void Width_wrapsAroundTheEnd()
    {
        Steps(new PixelBarAnimation { Width = 3 }, 7)[6].Should().Equal(0, 6, 7);
    }

    [Fact]
    public void Width_alongAlternatingEnds_followsTheSequence()
    {
        Steps(new PixelBarAnimation { Order = PixelBarOrder.AlternatingEnds, Width = 2 }, 1)[0].Should().Equal(0, 7);
    }

    private static float[][] RunHeat(PixelBarAnimation a, int ticks, float dt = 1f)
    {
        var engine = new MotionEngine(new Random(3));
        var profile = Profile(Dark, Stepper(a));
        var result = new List<float[]>();
        for (int i = 0; i < ticks; i++)
            result.Add(Tick(engine, profile, dt).Select(c => c.R).ToArray());
        return [.. result];
    }

    [Fact]
    public void Decay_fadesLinearlyOverTheStatedNumberOfSteps()
    {
        // Timer, one step per one-second tick. The first tick shows step 0; each later tick lands on the next step.
        var heat = RunHeat(new PixelBarAnimation { Decay = 2f }, 4);

        heat[2][2].Should().BeApproximately(1f, Tol, "the head");
        heat[2][1].Should().BeApproximately(0.5f, Tol, "one step behind");
        heat[2][0].Should().BeApproximately(0f, Tol, "two steps behind has fully faded");
    }

    [Fact]
    public void Decay_underOneStep_letsAPulseBreatheInsideTheStep()
    {
        var engine = new MotionEngine();
        var profile = Profile(Dark, Stepper(PixelBarPresets.Pulse.Animation));

        var onBoundary = Tick(engine, profile, 0.05f);          // first tick: step 0
        float lit  = onBoundary[0].R;
        float last = lit;
        for (int i = 0; i < 18; i++) last = Tick(engine, profile, 0.05f)[0].R;

        lit.Should().BeGreaterThan(0.9f);
        last.Should().BeLessThan(0.1f, "it has faded out before the next step re-fires it");
    }

    [Fact]
    public void Build_climbsFromDarkToFull_thenStartsOver()
    {
        var counts = Enumerable.Range(0, 20)
            .Select(s => Lit(PixelBarPatterns.BuildSet(Norm(new PixelBarAnimation { Occupancy = PixelBarOccupancy.Build }), s,
                PixelBarPatterns.Sequence(PixelBarOrder.Sequential, 8))).Length)
            .ToArray();

        counts.Take(10).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 0);
    }

    [Fact]
    public void BuildRelease_fillsThenEmptiesInTheSameOrder_endingDark()
    {
        var a = Norm(new PixelBarAnimation { Occupancy = PixelBarOccupancy.BuildRelease });
        var order = PixelBarPatterns.Sequence(PixelBarOrder.Sequential, 8);
        var sets = Enumerable.Range(0, 17).Select(s => Lit(PixelBarPatterns.BuildSet(a, s, order))).ToArray();

        sets.Take(16).Select(s => s.Length).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 7, 6, 5, 4, 3, 2, 1, 0);
        sets[8].Should().Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, "released from the first zone claimed");
        sets[15].Should().BeEmpty("ends in darkness");
        sets[16].Should().Equal(new[] { 0 }, "and the next cycle starts again");
    }

    [Fact]
    public void Build_withWidth_claimsInChunks()
    {
        var a = Norm(new PixelBarAnimation { Occupancy = PixelBarOccupancy.Build, Width = 4 });
        var order = PixelBarPatterns.Sequence(PixelBarOrder.Sequential, 8);
        Enumerable.Range(0, 4).Select(s => Lit(PixelBarPatterns.BuildSet(a, s, order)).Length).Should().Equal(0, 4, 8, 0);
    }

    [Fact]
    public void Build_isNormalised_awayFromRandomHeadsAndOpposition()
    {
        var n = Norm(new PixelBarAnimation { Occupancy = PixelBarOccupancy.Build, Order = PixelBarOrder.Random, Heads = 3, Opposed = true,
                                             Direction = ProgressionMode.PingPong });
        n.Order.Should().Be(PixelBarOrder.Sequential);
        n.Heads.Should().Be(1);
        n.Opposed.Should().BeFalse();
        n.Direction.Should().Be(ProgressionMode.Forward);

        Norm(new PixelBarAnimation { Opposed = true, Heads = 1 }).Opposed.Should().BeFalse("nothing to oppose");
    }

    // ── 4. Stochastic order ──────────────────────────────────────────────

    private static int[] LitZones(PixelBarAnimation a, int ticks, int seed)
    {
        var engine = new MotionEngine(new Random(seed));
        var profile = Profile(Dark, Stepper(a));
        return Enumerable.Range(0, ticks).Select(_ => Lit(Tick(engine, profile)).Single()).ToArray();
    }

    [Fact]
    public void Random_neverRepeatsAZoneTwiceRunning()
    {
        var zones = LitZones(new PixelBarAnimation { Order = PixelBarOrder.Random }, 300, seed: 11);
        for (int i = 1; i < zones.Length; i++) zones[i].Should().NotBe(zones[i - 1], $"step {i}");
        zones.Distinct().Should().HaveCount(8);
    }

    [Fact]
    public void RandomWalk_movesOneZone_andStaysInRange()
    {
        var zones = LitZones(new PixelBarAnimation { Order = PixelBarOrder.RandomWalk }, 300, seed: 5);
        for (int i = 1; i < zones.Length; i++) Math.Abs(zones[i] - zones[i - 1]).Should().Be(1, $"step {i}");
        zones.Should().OnlyContain(z => z >= 0 && z <= 7);
        zones.Min().Should().Be(0);
        zones.Max().Should().Be(7, "it bounces at the ends rather than leaving");
    }

    [Fact]
    public void Shuffle_visitsEveryZoneOncePerEightSteps_thenReshuffles()
    {
        var zones = LitZones(new PixelBarAnimation { Order = PixelBarOrder.Shuffle }, 48, seed: 9);

        for (int block = 0; block < 6; block++)
            zones.Skip(block * 8).Take(8).OrderBy(z => z).Should().Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, $"block {block}");

        zones.Take(8).Should().NotEqual(zones.Skip(8).Take(8), "a fresh permutation each time");
    }

    [Fact]
    public void ShuffleFill_claimsInRandomOrder_andEveryCycleIsAPermutation()
    {
        var engine = new MotionEngine(new Random(2));
        var profile = Profile(Dark, Stepper(PixelBarPresets.ShuffleFill.Animation));
        var sets = Enumerable.Range(0, 32).Select(_ => Lit(Tick(engine, profile))).ToArray();

        sets.Take(16).Select(s => s.Length).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 7, 6, 5, 4, 3, 2, 1, 0);
        sets[7].Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
        // Release removes in the order claimed: what was claimed first is gone first.
        var claimedFirst = sets[0].Single();
        sets[8].Should().NotContain(claimedFirst);
    }

    [Fact]
    public void StochasticChoices_areSeeded()
    {
        var a = new PixelBarAnimation { Order = PixelBarOrder.Random, Heads = 2, Width = 2 };
        var one   = LitZonesMany(a, 7);
        var again = LitZonesMany(a, 7);
        var other = LitZonesMany(a, 8);

        one.Should().Equal(again);
        one.Should().NotEqual(other);
    }

    private static int[] LitZonesMany(PixelBarAnimation a, int seed)
    {
        var engine = new MotionEngine(new Random(seed));
        var profile = Profile(Dark, Stepper(a));
        return Enumerable.Range(0, 60).SelectMany(_ => Lit(Tick(engine, profile))).ToArray();
    }

    [Fact]
    public void AProfileThatNeverUsesAStochasticOrder_drawsNothingFromTheSeededStream()
    {
        var used  = new Random(42);
        var fresh = new Random(42);
        var engine = new MotionEngine(used);

        for (int i = 0; i < 40; i++) Tick(engine, Profile(a: Stepper(PixelBarPresets.Comet.Animation)));

        used.Next().Should().Be(fresh.Next(), "the Spider choreography's seeded sequence must be undisturbed");
    }

    // ── 5. Composition ───────────────────────────────────────────────────

    [Fact]
    public void Compose_followsTheOneFormula()
    {
        var b    = Enumerable.Repeat(Blue, 8).ToArray();
        var heat = new float[] { 0f, 1f, 0.5f, 0f, 1f, 0f, 0f, 0f };

        var full = PixelBarPatterns.Compose(b, heat, Red, 1f);
        full[0].Should().Be(Blue, "no heat leaves the base untouched");
        full[1].Should().Be(Red, "Strength 1 replaces on a fully active zone");
        Near(full[2], RgbColor.Lerp(Blue, Red, 0.5f));

        var none = PixelBarPatterns.Compose(b, heat, Red, 0f);
        none.Should().OnlyContain(c => c == Blue, "Strength 0 returns the base exactly");

        var half = PixelBarPatterns.Compose(b, heat, Red, 0.5f);
        Near(half[1], RgbColor.Lerp(Blue, Red, 0.5f));
    }

    [Fact]
    public void Dark_darkensOnlyTheActiveZones_leavingTheBaseLit()
    {
        var engine = new MotionEngine();
        var profile = Profile(
            new PixelBarBase { RoleA = PaletteRole.Secondary },
            Stepper(new PixelBarAnimation { Colour = PixelBarColour.Dark }) with { Colour = PixelBarColour.Dark });

        var colors = Tick(engine, profile);   // step 0: zone 0 is the head
        colors[0].Should().Be(RgbColor.Black);
        colors.Skip(1).Should().OnlyContain(c => c == Blue, "a moving shadow on a lit base");
    }

    [Fact]
    public void AnimationColour_followsTheRole()
    {
        foreach (var (colour, expected) in new[] { (PixelBarColour.Primary, Red), (PixelBarColour.Secondary, Blue), (PixelBarColour.Accent, Green) })
        {
            var colors = Tick(new MotionEngine(), Profile(Dark, Stepper(new PixelBarAnimation()) with { Colour = colour }));
            colors[0].Should().Be(expected);
        }
    }

    // ── 6. Colour ────────────────────────────────────────────────────────

    [Fact]
    public void APaletteChangeMidRun_changesColours_notGeometry()
    {
        var engine = new MotionEngine();
        var profile = Profile(Dark, Stepper(new PixelBarAnimation { Colour = PixelBarColour.Primary }));

        var first = Tick(engine, profile, palette: Palette);
        var second = Tick(engine, profile, palette: new ColorPalette { Primary = Green, Secondary = Red, Accent = Blue });

        Lit(first).Should().Equal(0);
        second[1].Should().Be(Green, "the head moved on one zone and wears the new Primary");
        second.Select((c, z) => (c, z)).Where(t => t.c != RgbColor.Black).Select(t => t.z).Should().Equal(1);
    }

    [Fact]
    public void ComplementaryAccent_sitsOnTheHsvPathBetweenPrimaryAndSecondary()
    {
        // Complementary: Accent is 90° round from the Primary, Secondary 180°, so the three-colour path
        // Primary → Accent → Secondary is the same walk as Primary → Secondary.
        var palette = new ColorPalette { Primary = RgbColor.FromHsv(20f, 1f, 1f), Accent = RgbColor.FromHsv(110f, 1f, 1f), Secondary = RgbColor.FromHsv(200f, 1f, 1f) };

        var three = PixelBarPatterns.BaseColors(new PixelBarBase
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Accent, RoleC = PaletteRole.Secondary,
        }, palette, StageColor, 0f);
        var two = PixelBarPatterns.BaseColors(new PixelBarBase
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary,
        }, palette, StageColor, 0f);

        for (int z = 0; z < 8; z++) Near(three[z], two[z], $"zone {z}");
    }

    [Fact]
    public void NoPalette_readsAsBlack_notAnException()
    {
        var intents = Intents();
        new MotionEngine().Evolve(Profile(a: Stepper(new PixelBarAnimation())), null, 1f, intents, Rig, palette: null);
        intents[Bar.Id].SegmentColors.Should().HaveCount(8);
    }

    // ── 7. Timing ────────────────────────────────────────────────────────

    [Fact]
    public void Beat_stepsOnTheBeatWrap_andBarOnTheBarIndex()
    {
        var beat = Profile(Dark, new PixelBarAnimation { Timing = MotionTimingMode.Beat, Colour = PixelBarColour.Primary });
        var engine = new MotionEngine();

        int Head(AudioSnapshot a) => Lit(Tick(engine, beat, 0.05f, a)).Single();

        Head(Locked(0.50f)).Should().Be(0);
        Head(Locked(0.90f)).Should().Be(0);
        Head(Locked(0.05f)).Should().Be(1, "phase wrapped: one beat, one step");
        Head(Locked(0.50f)).Should().Be(1);
        Head(Locked(0.02f)).Should().Be(2);

        var bar = Profile(Dark, new PixelBarAnimation { Timing = MotionTimingMode.BarSync, StepBars = 1, Colour = PixelBarColour.Primary });
        var barEngine = new MotionEngine();
        int BarHead(int index) => Lit(Tick(barEngine, bar, 0.05f, Locked(0.5f, index))).Single();

        BarHead(3).Should().Be(0);
        BarHead(3).Should().Be(0);
        BarHead(4).Should().Be(1);
        BarHead(5).Should().Be(2);
    }

    [Fact]
    public void LosingTheBeat_fallsBackToTheLastHeardTempy_andRelockingDoesNotDoubleStep()
    {
        var profile = Profile(Dark, new PixelBarAnimation { Timing = MotionTimingMode.Beat, Colour = PixelBarColour.Primary });
        var engine = new MotionEngine();

        Tick(engine, profile, 0.05f, Locked(0.5f, bpm: 120f));   // tempo heard: 0.5 s per beat
        Tick(engine, profile, 0.05f, Locked(0.9f, bpm: 120f));
        Tick(engine, profile, 0.05f, Locked(0.05f, bpm: 120f));   // step 1

        var heads = new List<int>();
        for (int i = 0; i < 11; i++) heads.Add(Lit(Tick(engine, profile, 0.1f, audio: null)).Single());

        heads.Distinct().Should().Equal(new[] { 1, 2, 3 }, "unlocked, a step every half second at the tempo it last heard: 5 ticks of 0.1 s");
        heads.Take(4).Should().OnlyContain(h => h == 1);

        int atRelock = Lit(Tick(engine, profile, 0.05f, Locked(0.30f, bpm: 120f))).Single();
        int next     = Lit(Tick(engine, profile, 0.05f, Locked(0.35f, bpm: 120f))).Single();
        next.Should().Be(atRelock, "the first locked frames after a gap are not read as a beat wrap");
    }

    [Fact]
    public void Smooth_glidesBetweenZones_andArrivesOnTheStep()
    {
        var a = new PixelBarAnimation { Motion = PixelBarMotion.Smooth, Timing = MotionTimingMode.Timer, StepSeconds = 1f, Colour = PixelBarColour.Primary };
        var engine = new MotionEngine();
        var profile = Profile(Dark, a);

        // Four ticks of a quarter second make one step; the step lands on the fourth.
        var t0 = Tick(engine, profile, 0.25f);   // a quarter into step 0
        var t1 = Tick(engine, profile, 0.25f);
        var t2 = Tick(engine, profile, 0.25f);
        t0[0].R.Should().BeApproximately(0.75f, Tol);
        t1[0].R.Should().BeApproximately(0.5f, Tol, "halfway between the steps");
        t1[1].R.Should().BeApproximately(0.5f, Tol);
        t2[0].R.Should().BeApproximately(0.25f, Tol);
        t2[1].R.Should().BeApproximately(0.75f, Tol);

        var arrived = Tick(engine, profile, 0.25f);
        arrived[1].R.Should().BeApproximately(1f, Tol, "the head is on zone 1 as the step fires");
        arrived[0].R.Should().BeApproximately(0f, Tol);
        arrived[2].R.Should().BeApproximately(0f, Tol);
    }

    [Fact]
    public void Smooth_trailFadesAtAConstantRatePerStep()
    {
        var a = new PixelBarAnimation { Motion = PixelBarMotion.Smooth, Timing = MotionTimingMode.Timer, StepSeconds = 1f,
                                        Colour = PixelBarColour.Primary, Decay = 2f };
        var engine = new MotionEngine();
        var profile = Profile(Dark, a);
        RgbColor[] last = [];
        for (int i = 0; i < 9; i++) last = Tick(engine, profile, 0.25f);   // two steps and a quarter: step 2 fired at tick 8

        last[2].R.Should().BeGreaterThan(0.6f);
        last[1].R.Should().BeInRange(0.3f, 0.8f);
    }

    [Fact]
    public void BaseDrift_isWallClock_evenWhenTheBeatIsLost()
    {
        var b = new PixelBarBase
        {
            Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, DriftSeconds = 8f,
        };
        var engine = new MotionEngine();
        var profile = Profile(b);

        var locked = Tick(engine, profile, 1f, Locked(0.5f));
        var lost   = Tick(engine, profile, 1f, audio: null);

        // Two seconds of an eight-second cycle, whatever the audio did: two zones along.
        var expected = PixelBarPatterns.BaseColors(b, Palette, StageColor, 2f / 8f);
        for (int z = 0; z < 8; z++) Near(lost[z], expected[z]);
        locked.Should().NotEqual(lost);
    }

    // ── 8. Composition with the rest of Motion ───────────────────────────

    [Fact]
    public void MotionSuppression_switchesTheBarOff()
    {
        var stage = new StageProfile
        {
            Name = "s",
            Fixtures = new Dictionary<string, StageFixtureRules> { ["Pixel Bar"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.9f } },
        };
        var profile = Profile(a: Stepper(PixelBarPresets.Chase.Animation)) with
        {
            Modulation = [new IntensityModulation
            {
                Kind = ModulationKind.Suppression, DarkFraction = 1f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["Pixel Bar"],
            }],
        };

        var intents = Intents();
        new MotionEngine().Evolve(profile, null, 1f, intents, Rig, Palette, stage);

        intents[Bar.Id].IsActive.Should().BeFalse();
        intents[Bar.Id].Dimmer.Should().Be(0f);
    }

    [Fact]
    public void ModulationRunsAfterThePattern_soItScalesTheMasterAndLeavesTheZonesAlone()
    {
        var stage = new StageProfile
        {
            Name = "s",
            Fixtures = new Dictionary<string, StageFixtureRules> { ["Pixel Bar"] = new() { Enabled = true, MinIntensity = 0.2f, MaxIntensity = 0.9f } },
        };
        var plain = Profile(a: Stepper(PixelBarPresets.Chase.Animation));
        var withModulation = plain with
        {
            Modulation = [new IntensityModulation { Kind = ModulationKind.RiseAndHold, Timing = MotionTimingMode.Timer, CycleSeconds = 4f, FixtureNames = ["Pixel Bar"] }],
        };

        var a = Intents(); new MotionEngine().Evolve(plain, null, 1f, a, Rig, Palette, stage);
        var b = Intents(); new MotionEngine().Evolve(withModulation, null, 1f, b, Rig, Palette, stage);

        b[Bar.Id].SegmentColors.Should().Equal(a[Bar.Id].SegmentColors, "modulation never writes colour");
    }

    [Fact]
    public void AnAnimatedBar_countsForLessOfTheRoomBudgetThanASolidOne()
    {
        var budget = new RoomBrightnessBudget { Enabled = true };

        var solid = Intents();
        new MotionEngine().Evolve(Profile(new PixelBarBase { RoleA = PaletteRole.Primary }), null, 1f, solid, Rig, Palette);

        var chase = Intents();
        new MotionEngine().Evolve(Profile(Dark, Stepper(PixelBarPresets.Chase.Animation)), null, 1f, chase, Rig, Palette);

        float s = RoomBrightnessModel.Contribution(Bar, solid[Bar.Id], budget);
        float c = RoomBrightnessModel.Contribution(Bar, chase[Bar.Id], budget);
        c.Should().BeGreaterThan(0f);
        c.Should().BeLessThan(s);
    }

    [Fact]
    public void RetuningTheShapeMidRun_keepsTheStepCount()
    {
        var engine = new MotionEngine();
        for (int i = 0; i < 4; i++) Tick(engine, Profile(Dark, Stepper(new PixelBarAnimation())));   // head on zone 3

        var colors = Tick(engine, Profile(Dark, Stepper(new PixelBarAnimation { Width = 2 })));      // step 4, now two wide
        Lit(colors).Should().Equal(new[] { 4, 5 }, "the pattern carries on from where it was rather than restarting at zone 0");
    }

    // ── 9. Plumbing ──────────────────────────────────────────────────────

    private static MotionProfile Full => new()
    {
        Name = "bar", DisplayName = "Bar", Description = "",
        PixelBar = new PixelBarSettings
        {
            Base = new PixelBarBase
            {
                Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Accent, RoleC = PaletteRole.Secondary,
                Blend = PixelBarBlend.Rgb, SpreadZones = 6f, DriftSeconds = 30f, DriftDirection = ProgressionMode.PingPong, Level = 0.4f,
            },
            Animation = PixelBarPresets.AlternatingEnds.Animation with
            {
                Motion = PixelBarMotion.Smooth, Colour = PixelBarColour.Dark, Strength = 0.7f, Timing = MotionTimingMode.BarSync, StepBars = 2,
            },
        },
    };

    [Fact]
    public void ProfileValues_comparesThePixelBarRecordByValue()
    {
        ProfileValues.Equal(Full, Full with { }).Should().BeTrue();
        ProfileValues.Equal(Full, Full with { PixelBar = Full.PixelBar! with { Base = Full.PixelBar.Base with { Level = 0.5f } } }).Should().BeFalse();
        ProfileValues.Equal(Full, Full with { PixelBar = Full.PixelBar! with { Animation = null } }).Should().BeFalse();
        ProfileValues.Equal(Full, Full with { PixelBar = null }).Should().BeFalse();
    }

    [Fact]
    public void ProfileSource_emitsEveryPixelBarValue()
    {
        string emitted = string.Join(" ", ProfileSource.Emit(Full).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        foreach (string expected in new[]
        {
            "PixelBar = new PixelBarSettings",
            "Base = new PixelBarBase",
            "Source = PixelBarBaseSource.Gradient", "RoleA = PaletteRole.Primary", "RoleB = PaletteRole.Accent", "RoleC = PaletteRole.Secondary",
            "Blend = PixelBarBlend.Rgb", "SpreadZones = 6.0f", "DriftSeconds = 30.0f", "DriftDirection = ProgressionMode.PingPong", "Level = 0.4f",
            "Animation = new PixelBarAnimation",
            "Order = PixelBarOrder.AlternatingEnds", "Colour = PixelBarColour.Dark", "Strength = 0.7f",
            "Motion = PixelBarMotion.Smooth", "Timing = MotionTimingMode.BarSync", "StepBars = 2",
        })
            emitted.Should().Contain(expected);
    }

    [Fact]
    public void ProfileSource_describesTheBar()
    {
        string source = ProfileSource.Emit(Full);
        source.Should().Contain("Pixel Bar three-colour gradient drifting 30 s");
        source.Should().Contain("animated by alternating ends");
    }

    [Fact]
    public void EveryPreset_isAFullyValidAnimation_thatNamesItself()
    {
        PixelBarPresets.All.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        PixelBarPresets.All.Should().HaveCount(11);
        foreach (var p in PixelBarPresets.All)
            Norm(p.Animation).Should().Be(p.Animation with { Strength = Norm(p.Animation).Strength }, p.Name + " needs no correction");
    }

    // ── Stage 1 validation: random decisions under Smooth, frame rate, lock loss ──

    private sealed class CountingRandom(int seed) : Random(seed)
    {
        public int Calls;
        public override int Next() { Calls++; return base.Next(); }
        public override int Next(int maxValue) { Calls++; return base.Next(maxValue); }
    }

    /// <summary>The cursor's zone each time it changes: the traversal sequence, whatever the tick rate.</summary>
    private static List<int> Traversal(PixelBarAnimation a, int steps, float dt, int seed)
    {
        var engine = new MotionEngine(new Random(seed));
        var profile = Profile(Dark, a with { Timing = MotionTimingMode.Timer, StepSeconds = 1f, Colour = PixelBarColour.Primary });
        var seq = new List<int>();
        for (int i = 0; seq.Count < steps && i < 100000; i++)
        {
            var colors = Tick(engine, profile, dt);
            int arg = Enumerable.Range(0, 8).MaxBy(z => colors[z].R);
            if (seq.Count == 0 || seq[^1] != arg) seq.Add(arg);
        }
        return seq;
    }

    [Theory]
    [InlineData(PixelBarOrder.Random)]
    [InlineData(PixelBarOrder.RandomWalk)]
    [InlineData(PixelBarOrder.Shuffle)]
    public void TheTraversal_isTheSameSteppedOrSmooth_andAtAnyTickRate(PixelBarOrder order)
    {
        var stepped = new PixelBarAnimation { Order = order, Motion = PixelBarMotion.Stepped };
        var smooth  = stepped with { Motion = PixelBarMotion.Smooth };

        var reference = Traversal(stepped, 30, dt: 1f, seed: 21);

        Traversal(stepped, 30, dt: 0.1f,   seed: 21).Should().Equal(reference, "a faster Show tick must not skip, repeat or reorder decisions");
        Traversal(smooth,  30, dt: 0.033f, seed: 21).Should().Equal(reference);
        Traversal(smooth,  30, dt: 0.25f,  seed: 21).Should().Equal(reference);
    }

    [Fact]
    public void LosingAndRecoveringTheBeat_doesNotAdvanceOrSkipTheRandomSequence()
    {
        var a = new PixelBarAnimation { Order = PixelBarOrder.Random, Motion = PixelBarMotion.Smooth };
        var reference = Traversal(a, 24, dt: 0.05f, seed: 5);

        // The same animation on the beat clock, with the lock dropping out and returning part-way.
        var engine = new MotionEngine(new Random(5));
        var profile = Profile(Dark, a with { Timing = MotionTimingMode.Beat, Colour = PixelBarColour.Primary });
        var seq = new List<int>();
        for (int i = 0; seq.Count < 24 && i < 20000; i++)
        {
            AudioSnapshot? audio = (i / 60) % 3 == 1 ? null : Locked((i % 10) / 10f, i / 40);
            var colors = Tick(engine, profile, 0.05f, audio);
            int arg = Enumerable.Range(0, 8).MaxBy(z => colors[z].R);
            if (seq.Count == 0 || seq[^1] != arg) seq.Add(arg);
        }

        seq.Should().Equal(reference);
    }

    [Theory]
    [InlineData(PixelBarMotion.Stepped, 1f)]
    [InlineData(PixelBarMotion.Smooth, 1f)]
    [InlineData(PixelBarMotion.Smooth, 0.033f)]
    public void ARandomOrder_drawsOneDecisionPerStep_plusTheOneItLooksAhead(PixelBarMotion motion, float dt)
    {
        var counting = new CountingRandom(1);
        var runner = new PixelBarRunner(() => counting);
        var clock = new MusicalClock();
        var a = new PixelBarAnimation { Order = PixelBarOrder.Random, Motion = motion, Timing = MotionTimingMode.Timer, StepSeconds = 1f };

        int ticks = (int)(10f / dt);
        for (int i = 0; i < ticks; i++)
        {
            clock.Update(null, dt);
            runner.Advance(a, clock);
        }

        // The first tick draws steps 0 and 1; every later step draws exactly one more, and no tick draws otherwise.
        counting.Calls.Should().Be((int)runner.Step + 2);
    }

    // ── Stage 1 validation: transitions between very different configurations ──

    private static readonly PixelBarBase Gradient = new() { Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Secondary, DriftSeconds = 6f };

    private static MotionProfile Cfg(PixelBarBase b, PixelBarAnimation? a) =>
        Profile(b, a is null ? null : a with { Timing = MotionTimingMode.Timer, StepSeconds = 0.3f });

    [Fact]
    public void ChangingBetweenSubstantiallyDifferentConfigurations_alwaysYieldsEightValidZones()
    {
        var counting = new CountingRandom(3);
        var engine = new MotionEngine(counting);
        var chain = new[]
        {
            Cfg(new PixelBarBase(), PixelBarPresets.Chase.Animation),
            Cfg(new PixelBarBase(), PixelBarPresets.Scatter.Animation),
            Cfg(Gradient, null),
            Cfg(Gradient, PixelBarPresets.Comet.Animation),
            Cfg(Gradient, PixelBarPresets.Comet.Animation with { Motion = PixelBarMotion.Smooth }),
            Cfg(Gradient, PixelBarPresets.Comet.Animation with { Motion = PixelBarMotion.Smooth, Order = PixelBarOrder.Random }),
            Cfg(Gradient, PixelBarPresets.ShuffleFill.Animation),
            Cfg(Dark, PixelBarPresets.Pulse.Animation),
            Cfg(new PixelBarBase(), null),
            Cfg(Gradient with { RoleC = PaletteRole.Accent }, PixelBarPresets.BuildRelease.Animation),
        };

        for (int round = 0; round < 3; round++)
        foreach (var profile in chain)
        for (int i = 0; i < 25; i++)
        {
            var intents = Intents();
            intents[Bar.Id] = intents[Bar.Id] with { IsActive = (i % 7) != 0 };   // Stage drops the bar now and then
            engine.Evolve(profile, i % 9 < 3 ? Locked((i % 8) / 8f) : null, 0.04f, intents, Rig, Palette);

            var bar = intents[Bar.Id];
            if (!bar.IsActive) { bar.SegmentColors.Should().BeNull("Motion never lights a bar Stage left dark"); continue; }

            bar.SegmentColors.Should().HaveCount(8);
            foreach (var c in bar.SegmentColors!)
                new[] { c.R, c.G, c.B }.Should().OnlyContain(v => v >= 0f && v <= 1f && !float.IsNaN(v));
        }

        counting.Calls.Should().Be(1, "the bar takes one seed from the engine stream, once, however many transitions there are");
    }

    [Fact]
    public void ProfilesThatNeverUseAStochasticOrder_drawNothing_acrossTransitions()
    {
        var counting = new CountingRandom(3);
        var engine = new MotionEngine(counting);
        foreach (var profile in new[]
        {
            Cfg(new PixelBarBase(), PixelBarPresets.Chase.Animation), Cfg(Gradient, null), Cfg(Gradient, PixelBarPresets.Comet.Animation),
            Cfg(Dark, PixelBarPresets.Crossing.Animation with { Motion = PixelBarMotion.Smooth }), Cfg(new PixelBarBase(), PixelBarPresets.BuildRelease.Animation),
        })
            for (int i = 0; i < 30; i++) Tick(engine, profile, 0.1f);

        counting.Calls.Should().Be(0);
    }

    [Fact]
    public void AnAnimationThatReturnsAfterAGap_startsCleanRatherThanResumingAStaleTrail()
    {
        var engine = new MotionEngine(new Random(4));
        var scatter = Cfg(Dark, PixelBarPresets.Scatter.Animation with { Colour = PixelBarColour.Primary, Decay = 8f });
        for (int i = 0; i < 40; i++) Tick(engine, scatter, 0.1f);

        for (int i = 0; i < 5; i++) Tick(engine, Cfg(Gradient, null), 0.1f);   // gradient only: no animation at all

        var back = Tick(engine, scatter, 0.1f);
        back.Count(c => c.R > 0.01f).Should().BeLessThanOrEqualTo(3, "only this step's cursors are lit; the old 8-step trail is gone");
    }

    [Fact]
    public void GradientOnly_thenComet_startsTheCometAtTheBeginning()
    {
        var engine = new MotionEngine();
        for (int i = 0; i < 20; i++) Tick(engine, Cfg(Gradient, null), 0.1f);

        var first = Tick(engine, Cfg(Dark, PixelBarPresets.Comet.Animation with { Colour = PixelBarColour.Primary }), 0.1f);
        Lit(first).Should().Equal(new[] { 0 });
    }

    [Fact]
    public void RetuningWhileRunning_keepsTheCursorValid_acrossOrderChanges()
    {
        var engine = new MotionEngine(new Random(9));
        var chase = Cfg(Dark, PixelBarPresets.Chase.Animation with { Colour = PixelBarColour.Primary });
        for (int i = 0; i < 8; i++) Tick(engine, chase, 0.3f);   // several steps in

        var random = Cfg(Dark, PixelBarPresets.Chase.Animation with { Colour = PixelBarColour.Primary, Order = PixelBarOrder.Random });
        for (int i = 0; i < 20; i++) Lit(Tick(engine, random, 0.3f)).Should().HaveCount(1);

        var shuffle = Cfg(Dark, PixelBarPresets.Chase.Animation with { Colour = PixelBarColour.Primary, Order = PixelBarOrder.Shuffle });
        for (int i = 0; i < 20; i++) Lit(Tick(engine, shuffle, 0.3f)).Should().HaveCount(1);
        for (int i = 0; i < 20; i++) Lit(Tick(engine, chase, 0.3f)).Should().HaveCount(1);
    }

    [Fact]
    public void BaseOff_thenSolid_thenGradient_followsTheLivePalette()
    {
        var engine = new MotionEngine();
        Tick(engine, Cfg(Dark, null)).Should().OnlyContain(c => c == RgbColor.Black);
        Tick(engine, Cfg(new PixelBarBase { RoleA = PaletteRole.Accent }, null)).Should().OnlyContain(c => c == Green);

        var gradient = Tick(engine, Cfg(Gradient with { DriftSeconds = 0f }, null), palette: new ColorPalette { Primary = Blue, Secondary = Red, Accent = Green });
        Near(gradient[0], Blue);
        Near(gradient[7], Red);
    }

    // ── Studio authoring rules (M3) ──────────────────────────────────────

    [Fact]
    public void EachPreset_isRecognisedAsItself_andAsNoOtherPreset()
    {
        foreach (var p in PixelBarPresets.All)
        {
            PixelBarPresetMatching.Find(p.Animation).Should().BeSameAs(p);
            PixelBarPresets.All.Count(o => PixelBarPresetMatching.Matches(o, p.Animation)).Should().Be(1, p.Name);
        }
    }

    [Fact]
    public void LoadingAPreset_setsTheShape_butLeavesColourStrengthMotionAndTimingAlone()
    {
        var current = new PixelBarAnimation
        {
            Colour = PixelBarColour.Dark, Strength = 0.4f, Motion = PixelBarMotion.Smooth, Timing = MotionTimingMode.BarSync, StepBars = 4, StepSeconds = 2f,
            Heads = 3, Order = PixelBarOrder.Random,
        };

        var loaded = PixelBarPresetMatching.Apply(PixelBarPresets.Ripple, current);

        PixelBarPresetMatching.Find(loaded).Should().BeSameAs(PixelBarPresets.Ripple);
        loaded.Colour.Should().Be(PixelBarColour.Dark);
        loaded.Strength.Should().Be(0.4f);
        loaded.Motion.Should().Be(PixelBarMotion.Smooth);
        loaded.Timing.Should().Be(MotionTimingMode.BarSync);
        loaded.StepBars.Should().Be(4);
        loaded.StepSeconds.Should().Be(2f);
    }

    [Fact]
    public void EditingAPresetMakesItCustom_andPuttingTheValueBackRestoresTheName()
    {
        var comet = PixelBarPresets.Comet.Animation;
        PixelBarPresetMatching.Find(comet)!.Name.Should().Be("Comet");

        var edited = comet with { Decay = 3f };
        PixelBarPresetMatching.Find(edited).Should().BeNull("custom");

        PixelBarPresetMatching.Find(edited with { Decay = 4f })!.Name.Should().Be("Comet");

        // Timing, colour and motion are not part of a preset's identity.
        PixelBarPresetMatching.Find(comet with { Colour = PixelBarColour.Dark, Timing = MotionTimingMode.Timer, Motion = PixelBarMotion.Smooth })!.Name.Should().Be("Comet");
    }

    [Fact]
    public void ApplicabilityRules_agreeWithWhatTheEngineNormalisesAway()
    {
        var build = new PixelBarAnimation { Occupancy = PixelBarOccupancy.Build, Heads = 3 };
        PixelBarRules.UsesHeads(build).Should().BeFalse();
        PixelBarRules.UsesOpposed(build with { Heads = 2 }).Should().BeFalse();
        PixelBarRules.AllowsPingPong(build).Should().BeFalse();
        PixelBarRules.AllowsOrder(build, PixelBarOrder.Random).Should().BeFalse();
        PixelBarRules.AllowsOrder(build, PixelBarOrder.Shuffle).Should().BeTrue();

        var head = new PixelBarAnimation();
        PixelBarRules.UsesOpposed(head).Should().BeFalse("one head has nothing to oppose");
        PixelBarRules.UsesOpposed(head with { Heads = 2 }).Should().BeTrue();
        PixelBarRules.UsesDirection(head with { Order = PixelBarOrder.Random }).Should().BeFalse();
        PixelBarRules.UsesDirection(head with { Order = PixelBarOrder.AlternatingEnds }).Should().BeTrue();

        // Whatever the rules disallow, Normalize removes, so a stale control value can never reach the engine.
        var n = PixelBarPatterns.Normalize(build with { Order = PixelBarOrder.Random, Direction = ProgressionMode.PingPong });
        PixelBarRules.AllowsOrder(build, n.Order).Should().BeTrue();
        n.Direction.Should().NotBe(ProgressionMode.PingPong);
    }

    // ── Synthetic golden

    private static string Hash(MotionProfile profile, int seed)
    {
        ulong h = 14695981039346656037UL;
        void Mix(float f) { h ^= (ulong)BitConverter.SingleToInt32Bits(f) & 0xFFFFFFFFUL; h *= 1099511628211UL; }

        var engine = new MotionEngine(new Random(seed));
        for (int i = 0; i < 600; i++)
        {
            var audio = i % 150 < 100 ? Locked((i % 14) / 14f, i / 28) : null;
            foreach (var c in Tick(engine, profile, 0.033f, audio)) { Mix(c.R); Mix(c.G); Mix(c.B); }
        }
        return h.ToString("x16");
    }

    /// <summary>
    /// Pins the bar's output for one profile that exercises the base drift, a trail, a random order and the
    /// beat fallback together, so a later edit to any of them cannot change what the bar shows unnoticed.
    /// Recorded when the engine was first written; it is not a reference to a hardware measurement.
    /// </summary>
    [Fact]
    public void SyntheticBarProfile_matchesTheRecordedOutput()
    {
        var profile = Profile(
            new PixelBarBase
            {
                Source = PixelBarBaseSource.Gradient, RoleA = PaletteRole.Primary, RoleB = PaletteRole.Accent, RoleC = PaletteRole.Secondary,
                DriftSeconds = 12f, Level = 0.35f,
            },
            PixelBarPresets.Scatter.Animation with { Motion = PixelBarMotion.Smooth, Timing = MotionTimingMode.Beat, Colour = PixelBarColour.Primary });

        string actual = Hash(profile, seed: 20261025);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "aurora_pixelbar_golden.txt"), actual);

        if (Golden.Length == 0) return;   // recording run
        actual.Should().Be(Golden);
    }

    private const string Golden = "ce3f0288e7d1b96f";
}
