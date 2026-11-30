namespace Aurora.Show.Tests;

/// <summary>
/// M1 — the path wave: one cursor across WL → the Pixel Bar's eight zones → WR. The pattern functions are pinned directly;
/// the engine tests then cover traversal, the single shared cursor, timing, Stage participation and limits, colour roles,
/// precedence against the wash choreography and the bar animation, reset, determinism and a synthetic golden.
/// </summary>
public sealed class PathChoreographyTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static FixtureInstance Fx(string name) => Rig.Fixtures.First(f => f.Name == name);
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

    private static readonly RgbColor Red   = new(1f, 0f, 0f);
    private static readonly RgbColor Blue  = new(0f, 0f, 1f);
    private static readonly RgbColor Green = new(0f, 1f, 0f);
    private static readonly RgbColor StageColor = new(0.5f, 0.5f, 0.5f);

    private static ColorPalette Palette => new() { Primary = Red, Secondary = Blue, Accent = Green };

    private const float Composed = 0.6f;

    // ── The patterns, directly ─────────────────────────────────────────────

    [Fact]
    public void Head_forward_reverse_pingPong_overTenNodes()
    {
        float[] H(ProgressionMode d, int steps) => Enumerable.Range(0, steps).Select(s => PathPatterns.Head(s, 10, d).Head).ToArray();

        H(ProgressionMode.Forward, 12).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0, 1);
        H(ProgressionMode.Reverse, 12).Should().Equal(9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 9, 8);
        H(ProgressionMode.PingPong, 20).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 1);

        PathPatterns.Head(3, 10, ProgressionMode.Forward).Sign.Should().Be(1);
        PathPatterns.Head(3, 10, ProgressionMode.Reverse).Sign.Should().Be(-1);
        PathPatterns.Head(12, 10, ProgressionMode.PingPong).Sign.Should().Be(-1, "past the far end it is coming back");
    }

    [Fact]
    public void Heat_wholeHead_litsExactlyWidthNodes()
    {
        for (int width = 1; width <= 4; width++)
        {
            var heat = PathPatterns.Heat(10, 5f, +1, width, wrap: false);
            heat.Count(h => h > 0f).Should().Be(width);
            heat.Sum().Should().BeApproximately(width, 1e-5f);
            heat[5].Should().Be(1f, "the head is the front edge");
            heat[5 - (width - 1)].Should().Be(1f, "the body runs behind it");
        }

        var reversed = PathPatterns.Heat(10, 5f, -1, 3, wrap: false);
        reversed.Select((h, i) => (h, i)).Where(t => t.h > 0f).Select(t => t.i).Should().Equal(5, 6, 7);
    }

    [Fact]
    public void Heat_betweenNodes_sharesTheRunner_andConservesIt()
    {
        var heat = PathPatterns.Heat(10, 3.25f, +1, 1, wrap: false);
        heat[3].Should().BeApproximately(0.75f, 1e-5f);
        heat[4].Should().BeApproximately(0.25f, 1e-5f);
        heat.Sum().Should().BeApproximately(1f, 1e-5f);

        for (float head = 0f; head < 10f; head += 0.173f)
            PathPatterns.Heat(10, head, +1, 2, wrap: true).Sum().Should().BeApproximately(2f, 1e-4f, $"head {head}");
    }

    [Fact]
    public void Heat_wrap_letsTheRunnerStraddleTheSeam()
    {
        var ring = PathPatterns.Heat(10, 0f, +1, 2, wrap: true);
        ring[0].Should().Be(1f);
        ring[9].Should().Be(1f, "the body wraps back onto the last node");

        var line = PathPatterns.Heat(10, 0f, +1, 2, wrap: false);
        line[0].Should().Be(1f);
        line[9].Should().Be(0f);
    }

    [Fact]
    public void Normalize_dropsWrapForPingPong_andClampsToThePath()
    {
        PathPatterns.Normalize(new PathChoreographySettings { Direction = ProgressionMode.PingPong, Wrap = true }).Wrap.Should().BeFalse();
        PathPatterns.Normalize(new PathChoreographySettings { Width = 99, Tail = 99 }).Should().Match<PathChoreographySettings>(s => s.Width == 10 && s.Tail == 10);
        PathPatterns.Normalize(new PathChoreographySettings { Width = 0, Tail = -3 }).Should().Match<PathChoreographySettings>(s => s.Width == 1 && s.Tail == 0);
    }

    [Fact]
    public void GradientPosition_pinsToTheHeadByRate()
    {
        // Rate 1: the same colour sits at the head wherever it is.
        PathPatterns.GradientPosition(3, 10, 3f, 1f, 3).Should().BeApproximately(PathPatterns.GradientPosition(7, 10, 7f, 1f, 3), 1e-5f);
        // Rate 0: the gradient belongs to the path, whatever the head does.
        PathPatterns.GradientPosition(4, 10, 1f, 0f, 3).Should().BeApproximately(PathPatterns.GradientPosition(4, 10, 8f, 0f, 3), 1e-5f);
        PathPatterns.GradientPosition(9, 10, 0f, 0f, 3).Should().BeLessThan(3f);
    }

    [Fact]
    public void Curtain_isTenNodes_WL_barZones_WR()
    {
        var nodes = PathPresets.ExtendedCurtain.Nodes;
        nodes.Should().HaveCount(10);
        nodes[0].Should().Be(new PathNode { Fixture = "WL" });
        nodes[9].Should().Be(new PathNode { Fixture = "WR" });
        nodes.Skip(1).Take(8).Select(n => n.Zone).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
        nodes.Skip(1).Take(8).Should().OnlyContain(n => n.Fixture == "Pixel Bar");

        PathPresets.ExtendedCurtain.BarFlipped().Nodes.Skip(1).Take(8).Select(n => n.Zone).Should().Equal(7, 6, 5, 4, 3, 2, 1, 0);
        PathPresets.ExtendedCurtain.Reversed().Nodes.Select(n => n.Fixture).First().Should().Be("WR");
    }

    // ── Harness ──────────────────────────────────────────────────────────

    private static Dictionary<Guid, FixtureIntent> Intents(bool wl = true, bool wr = true, bool bar = true, params string[] also)
    {
        bool On(FixtureInstance f) => f.Name switch { "WL" => wl, "WR" => wr, "Pixel Bar" => bar, _ => also.Contains(f.Name) };
        return Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => On(f)
                ? new FixtureIntent { IsActive = true, Dimmer = Composed, Color = StageColor }
                : new FixtureIntent { IsActive = false });
    }

    private static StageProfile Stage(float min = 0f) => new()
    {
        Name     = "s",
        Fixtures = new[] { "WL", "WR", "Pixel Bar", "L1" }.ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = min, MaxIntensity = 0.8f }),
    };

    /// <summary>Whole-node steps, one per second-long tick, Dark so a node is lit or it is not.</summary>
    private static PathChoreographySettings Wave(Func<PathChoreographySettings, PathChoreographySettings>? tune = null)
    {
        var s = new PathChoreographySettings
        {
            Timing = MotionTimingMode.Timer, StepSeconds = 1f, Motion = PixelBarMotion.Stepped,
            Width = 1, Tail = 0, Background = PathBackground.Dark, ColourA = PaletteRole.Primary,
        };
        return tune is null ? s : tune(s);
    }

    private static MotionProfile Profile(PathChoreographySettings s) => new() { Name = "p", PathChoreography = s };

    private static Dictionary<Guid, FixtureIntent> Tick(
        MotionEngine engine, MotionProfile profile, float dt = 1f, AudioSnapshot? audio = null,
        Dictionary<Guid, FixtureIntent>? intents = null, StageProfile? stage = null, ColorPalette? palette = null)
    {
        intents ??= Intents();
        engine.Evolve(profile, audio, dt, intents, Rig, palette ?? Palette, stage ?? Stage());
        return intents;
    }

    /// <summary>Each of the ten nodes' brightness in [0,1]: a wash by its level against what Stage composed, a bar zone by its red.</summary>
    private static float[] Nodes(Dictionary<Guid, FixtureIntent> intents)
    {
        float Wash(string name) => intents[Fx(name).Id] is { IsActive: true } fi ? fi.Dimmer / Composed : 0f;
        var zones = intents[Bar.Id].SegmentColors;
        return [Wash("WL"), .. Enumerable.Range(0, 8).Select(z => zones is null ? 0f : zones[z].R), Wash("WR")];
    }

    private static int[] LitNodes(float[] nodes) => Enumerable.Range(0, nodes.Length).Where(i => nodes[i] > 0.5f).ToArray();

    private static AudioSnapshot Locked(float phase, int bar = 0, float bpm = 120f) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = bpm },
            Beat        = new BeatState { Phase = phase, BarIndex = bar },
        },
    };

    // ── Traversal ────────────────────────────────────────────────────────

    [Fact]
    public void Forward_runsWL_throughTheBar_toWR_andRoundAgain()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave());

        var lit = Enumerable.Range(0, 12).Select(_ => LitNodes(Nodes(Tick(engine, profile))).Single()).ToArray();
        lit.Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0, 1);
    }

    [Fact]
    public void Reverse_runsWR_toWL()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Direction = ProgressionMode.Reverse }));

        Enumerable.Range(0, 11).Select(_ => LitNodes(Nodes(Tick(engine, profile))).Single()).ToArray()
            .Should().Equal(9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 9);
    }

    [Fact]
    public void PingPong_turnsAtBothEnds_withoutDwelling()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Direction = ProgressionMode.PingPong }));

        Enumerable.Range(0, 21).Select(_ => LitNodes(Nodes(Tick(engine, profile))).Single()).ToArray()
            .Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 1, 2);
    }

    [Fact]
    public void Wrap_decidesWhetherARunnerStraddlesTheSeam()
    {
        LitAtSeam(wrap: true).Should().Equal(new[] { 0, 9 }, "a width-2 runner whose head has just wrapped still covers WR");
        LitAtSeam(wrap: false).Should().Equal(new[] { 0 });

        static int[] LitAtSeam(bool wrap)
        {
            var engine  = new MotionEngine();
            var profile = Profile(Wave(s => s with { Width = 2, Wrap = wrap }));
            int[] lit = [];
            for (int i = 0; i <= 10; i++) lit = LitNodes(Nodes(Tick(engine, profile)));   // tick 10 is step 10: the head is back on node 0
            return lit;
        }
    }

    [Fact]
    public void Width_andTail_shapeTheRunner_acrossTheFixtureBoundary()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Width = 2, Tail = 3, Wrap = false }));

        float[] last = [];
        for (int i = 0; i <= 5; i++) last = Nodes(Tick(engine, profile));      // head on node 5 = bar zone 4

        // Head and body at full, then the tail stepping down — across WL, the zones and on, with no seam between families.
        last[5].Should().BeApproximately(1f, 1e-4f);
        last[4].Should().BeApproximately(1f, 1e-4f);
        last[3].Should().BeApproximately(0.75f, 1e-4f);
        last[2].Should().BeApproximately(0.5f, 1e-4f);
        last[1].Should().BeApproximately(0.25f, 1e-4f);
        last[0].Should().Be(0f);
        last[6].Should().Be(0f, "nothing ahead of a stepped head");
    }

    [Fact]
    public void Tail_reachesAcrossTheWashToTheBar_andBack()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Width = 1, Tail = 2, Wrap = false }));

        Tick(engine, profile);                                   // head on WL
        var second = Nodes(Tick(engine, profile));               // head on bar zone 0
        second[1].Should().Be(1f);
        second[0].Should().BeApproximately(2f / 3f, 1e-4f, "WL, a wash, carries the tail of a wave that has moved onto the bar");
    }

    // ── One cursor ───────────────────────────────────────────────────────

    [Fact]
    public void Smooth_theWholePathIsOneObject_ItsBrightnessNeverChangesAsItCrossesFamilies()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Width = 2, Wrap = true, Motion = PixelBarMotion.Smooth }));

        var totals = new List<float>();
        for (int i = 0; i < 160; i++)
            totals.Add(Nodes(Tick(engine, profile, dt: 0.25f)).Sum());

        // Washes and zones read the same head, so the sum of what is lit is the runner's width at every instant — through
        // the WL → bar and bar → WR handoffs too. Two animations that merely coincided would not conserve it.
        totals.Should().OnlyContain(t => Math.Abs(t - 2f) < 1e-3f);
    }

    [Fact]
    public void Smooth_theHeadMovesContinuously_overTheHandoffs()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Width = 1, Wrap = true, Motion = PixelBarMotion.Smooth }));

        float Centre(float[] n) => n.Select((h, i) => h * i).Sum() / n.Sum();

        var centres = Enumerable.Range(0, 36).Select(_ => Centre(Nodes(Tick(engine, profile, dt: 0.25f)))).ToArray();
        for (int i = 1; i < 9; i++)                                // first ten nodes' worth, before the wrap
            (centres[i] - centres[i - 1]).Should().BeApproximately(0.25f, 0.02f, "constant speed across WL → zone 0 and every zone");
    }

    // ── Timing ───────────────────────────────────────────────────────────

    [Fact]
    public void Timing_beatStepsOnTheBeat_barOnTheBar_timerOnTheClock()
    {
        int HeadAfter(MotionTimingMode timing, int ticks)
        {
            var engine  = new MotionEngine();
            var profile = Profile(Wave(s => s with { Timing = timing, StepBeats = ChaseStepBeats.One, StepBars = 1, StepSeconds = 0.5f }));
            int[] lit = [];
            for (int i = 0; i < ticks; i++)
                lit = LitNodes(Nodes(Tick(engine, profile, dt: 0.05f, audio: Locked((i % 10) / 10f, bar: i / 40))));   // 120 BPM: a beat is 10 ticks
            return lit.Single();
        }

        HeadAfter(MotionTimingMode.Beat, 35).Should().Be(3);          // beats 10, 20, 30
        HeadAfter(MotionTimingMode.BarSync, 85).Should().Be(2);       // bars 40, 80
        HeadAfter(MotionTimingMode.Timer, 35).Should().Be(3);         // 0.5 s = 10 ticks
    }

    [Fact]
    public void Timing_losingTheBeat_keepsGoingAtTheLastTempo()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One }));

        for (int i = 0; i < 25; i++) Tick(engine, profile, 0.05f, Locked((i % 10) / 10f));   // heard 120 BPM: steps at ticks 10 and 20
        int[] lit = [];
        for (int i = 0; i < 30; i++) lit = LitNodes(Nodes(Tick(engine, profile, 0.05f, audio: null)));

        lit.Single().Should().BeGreaterThan(2, "the wave kept stepping on a timer at the tempo it had heard");
    }

    // ── Stage ────────────────────────────────────────────────────────────

    [Fact]
    public void ADisabledEndpoint_neverLights_andThePathClosesUpAroundIt()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave());

        var lit = new List<int>();
        for (int i = 0; i < 20; i++)
        {
            var intents = Tick(engine, profile, intents: Intents(wl: false));
            intents[Fx("WL").Id].IsActive.Should().BeFalse("the path never activates a fixture Stage left off");
            lit.Add(LitNodes(Nodes(intents)).Single());
        }

        lit.Should().Equal(Enumerable.Range(0, 20).Select(i => 1 + i % 9), "nine nodes remain and the wave runs over them without a dark step");
    }

    [Fact]
    public void ADisabledBar_leavesTheWashesAlone_andNeverGivesTheBarAColour()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave());

        var lit = new List<int>();
        for (int i = 0; i < 6; i++)
        {
            var intents = Tick(engine, profile, intents: Intents(bar: false));
            intents[Bar.Id].IsActive.Should().BeFalse();
            intents[Bar.Id].SegmentColors.Should().BeNull();
            lit.Add(LitNodes(Nodes(intents)).Single());
        }

        lit.Should().Equal(new[] { 0, 9, 0, 9, 0, 9 }, "two nodes remain: WL and WR");
    }

    [Fact]
    public void NoNodesAvailable_changesNothing_andDoesNotThrow()
    {
        var engine  = new MotionEngine();
        var before  = Intents(wl: false, wr: false, bar: false);
        var after   = Tick(engine, Profile(Wave()), intents: Intents(wl: false, wr: false, bar: false));
        after.Should().BeEquivalentTo(before);
    }

    [Fact]
    public void Stage_ceilingAndFloor_areNeverCrossed()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { Width = 2, Tail = 4, Motion = PixelBarMotion.Smooth, Background = PathBackground.Floor }));
        var stage   = Stage(min: 0.2f);

        for (int i = 0; i < 400; i++)
        {
            var intents = Tick(engine, profile, 0.1f, intents: Intents(), stage: stage);
            foreach (var name in new[] { "WL", "WR" })
            {
                var fi = intents[Fx(name).Id];
                fi.IsActive.Should().BeTrue("a Floor wash rests at Stage's Min, still lit");
                fi.Dimmer.Should().BeInRange(0.2f - 1e-5f, Composed + 1e-5f, "between Stage's floor and the level it composed — never above");
            }
            intents[Bar.Id].Dimmer.Should().Be(Composed, "the bar's master level is Stage's alone");
        }
    }

    [Fact]
    public void FloorBackground_restsTheBarOnItsBase_andDarkRestsItBlack()
    {
        var baseLayer = new PixelBarSettings { Base = new PixelBarBase { Source = PixelBarBaseSource.Solid, RoleA = PaletteRole.Secondary, Level = 0.5f } };

        MotionProfile With(PathBackground bg) => new() { Name = "p", PixelBar = baseLayer, PathChoreography = Wave(s => s with { Background = bg, Width = 1 }) };

        var floor = Tick(new MotionEngine(), With(PathBackground.Floor)).Let(i => i[Bar.Id].SegmentColors!);   // head on WL: every zone at rest
        floor.Should().OnlyContain(c => Math.Abs(c.B - 0.5f) < 1e-3f && c.R < 1e-3f, "the Base layer shows under the wave");

        var dark = Tick(new MotionEngine(), With(PathBackground.Dark)).Let(i => i[Bar.Id].SegmentColors!);
        dark.Should().OnlyContain(c => c.R < 1e-3f && c.G < 1e-3f && c.B < 1e-3f);
    }

    // ── Colour ───────────────────────────────────────────────────────────

    [Fact]
    public void FixedColour_isExactlyThePaletteRole_onEveryFamily()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with { ColourA = PaletteRole.Secondary, Background = PathBackground.Floor }));

        for (int i = 0; i < 10; i++)
        {
            var intents = Tick(engine, profile);
            intents[Fx("WL").Id].Color.Should().Be(Blue);
            intents[Fx("WR").Id].Color.Should().Be(Blue);

            var zones = intents[Bar.Id].SegmentColors!;
            foreach (var c in zones.Where(c => c.B > 0.99f))
                (c.R, c.G).Should().Be((0f, 0f));
        }
    }

    [Fact]
    public void GradientColour_neverLeavesThePalette_aWashTakesWholeRoles_aZoneBlendsOnlyBetweenThem()
    {
        var engine  = new MotionEngine();
        var profile = Profile(Wave(s => s with
        {
            Motion = PixelBarMotion.Smooth, Width = 3, ColourMode = PathColourMode.Gradient, ColourRate = 1f,
            ColourA = PaletteRole.Primary, ColourB = PaletteRole.Secondary, ColourC = PaletteRole.Accent,
            ColourBlend = PixelBarBlend.Rgb,
        }));

        var seenWash = new HashSet<RgbColor>();
        for (int i = 0; i < 200; i++)
        {
            var intents = Tick(engine, profile, 0.1f);
            foreach (var n in new[] { "WL", "WR" })
                if (intents[Fx(n).Id] is { IsActive: true } lit) seenWash.Add(lit.Color);

            // Rgb blending of the three roles stays inside their hull: channels non-negative and summing to at most the zone's brightness.
            foreach (var c in intents[Bar.Id].SegmentColors!)
                (c.R + c.G + c.B).Should().BeLessThanOrEqualTo(1.0001f);
        }
        seenWash.Should().BeSubsetOf(new[] { Red, Blue, Green });
        seenWash.Count.Should().BeGreaterThan(1, "the colour travels");
    }

    [Fact]
    public void ColourRate_separatesWhereTheColourIs_fromWhereTheLightIs()
    {
        MotionProfile P(float rate) => Profile(Wave(s => s with
        {
            Motion = PixelBarMotion.Stepped, Width = 10, ColourMode = PathColourMode.Gradient, ColourRate = rate,
            ColourA = PaletteRole.Primary, ColourB = PaletteRole.Secondary, ColourBlend = PixelBarBlend.Rgb,
        }));

        RgbColor[] Zones(float rate, int steps)
        {
            var engine = new MotionEngine();
            RgbColor[] z = [];
            for (int i = 0; i < steps; i++) z = Tick(engine, P(rate))[Bar.Id].SegmentColors!.ToArray();
            return z;
        }

        Zones(0f, 1).Should().Equal(Zones(0f, 6), "rate 0: the gradient is fixed to the path");
        Zones(1f, 1).Should().NotEqual(Zones(1f, 6), "rate 1: the gradient moves with the head");
    }

    [Fact]
    public void NoPalette_generatesNoHue()
    {
        var raw = Intents();
        new MotionEngine().Evolve(Profile(Wave()), null, 1f, raw, Rig, null, Stage());
        raw[Bar.Id].SegmentColors!.Should().OnlyContain(c => c.R == 0f && c.G == 0f && c.B == 0f);
        raw[Fx("WL").Id].Color.Should().Be(StageColor, "a wash keeps the colour Stage gave it when there is no palette to take a role from");
    }

    // ── Precedence ───────────────────────────────────────────────────────

    [Fact]
    public void PathOwnsItsZones_theBarAnimationDoesNotRun_butTheBaseStillDraws()
    {
        var animation = new PixelBarAnimation
        {
            Width = 1, Colour = PixelBarColour.Accent, Timing = MotionTimingMode.Timer, StepSeconds = 1f, Strength = 1f,
        };
        var bar = new PixelBarSettings
        {
            Base      = new PixelBarBase { Source = PixelBarBaseSource.Solid, RoleA = PaletteRole.Secondary, Level = 0.4f },
            Animation = animation,
        };

        // Control: with no path the animation lights a zone Accent (green) that moves.
        var control = new MotionProfile { Name = "c", PixelBar = bar };
        var engine  = new MotionEngine();
        Tick(engine, control);
        Tick(engine, control)[Bar.Id].SegmentColors!.Should().Contain(c => c.G > 0.9f, "the bar animation runs when no path is set");

        // With a path that names the bar: no green anywhere, whatever the animation says; the Base shows between the wave.
        var withPath = control with { PathChoreography = Wave(s => s with { Background = PathBackground.Floor, Width = 1 }) };
        engine = new MotionEngine();
        for (int i = 0; i < 12; i++)
        {
            var zones = Tick(engine, withPath)[Bar.Id].SegmentColors!;
            zones.Should().OnlyContain(c => c.G < 1e-3f, "the animation's Accent never appears: one writer per zone");
            zones.Count(c => Math.Abs(c.B - 0.4f) < 1e-3f).Should().BeGreaterThanOrEqualTo(7, "the Base layer is the floor under the wave");
        }
    }

    [Fact]
    public void PathClaimsItsWashes_theWashChoreographyKeepsTheRest()
    {
        var wash = new WashChoreographySettings
        {
            Pattern = WashPattern.Chase, Fixtures = ["WL", "L1", "WR"], Size = 1,
            Timing = MotionTimingMode.Timer, StepSeconds = 1f, Colors = WashColorMode.Primary,
        };
        var profile = new MotionProfile { Name = "p", WashChoreography = wash, PathChoreography = Wave() };
        var engine  = new MotionEngine();

        var intents = Tick(engine, profile, intents: Intents(also: "L1"));      // step 0
        intents = Tick(engine, profile, intents: Intents(also: "L1"));          // step 1: path head on bar zone 0

        intents[Fx("WL").Id].IsActive.Should().BeFalse("WL belongs to the path, which is elsewhere; the wash chase must not light it");
        intents[Fx("WR").Id].IsActive.Should().BeFalse();
        intents[Fx("L1").Id].IsActive.Should().BeTrue("L1 is not on the path, so the wash chase still governs it (alone, it is always the runner)");
        intents[Fx("L1").Id].Dimmer.Should().Be(Composed);
    }

    [Fact]
    public void WithoutAPath_thePixelBarAnimationAndWashChoreography_areExactlyAsBefore()
    {
        var animation = new PixelBarAnimation { Width = 2, Decay = 2, Timing = MotionTimingMode.Timer, StepSeconds = 1f };
        var wash      = new WashChoreographySettings { Fixtures = ["WL", "WR"], Timing = MotionTimingMode.Timer, StepSeconds = 1f };
        var plain     = new MotionProfile { Name = "p", PixelBar = new PixelBarSettings { Animation = animation }, WashChoreography = wash };

        var a = new MotionEngine(new Random(4));
        var b = new MotionEngine(new Random(4));
        for (int i = 0; i < 40; i++)
        {
            // b first runs a path profile once and then drops it: a profile that stops authoring a path leaves no trace.
            if (i == 0) Tick(b, Profile(Wave()));
            Tick(a, plain).Should().BeEquivalentTo(Tick(b, plain), $"tick {i}");
        }
    }

    [Fact]
    public void SpidersAreUntouched_byAPath()
    {
        var spiders = new[] { "Spider L", "Spider R" };
        var choreo  = new SpiderChoreographySettings { Timing = MotionTimingMode.Timer, StepSeconds = 0.2f };

        var plain    = new MotionProfile { Name = "p", SpiderChoreography = choreo };
        var withPath = plain with { PathChoreography = Wave() };

        var a = new MotionEngine(new Random(11));
        var b = new MotionEngine(new Random(11));
        for (int i = 0; i < 120; i++)
        {
            var x = Tick(a, plain,    0.1f, intents: Intents(also: spiders));
            var y = Tick(b, withPath, 0.1f, intents: Intents(also: spiders));
            foreach (var name in spiders)
            {
                y[Fx(name).Id].SegmentColors.Should().BeEquivalentTo(x[Fx(name).Id].SegmentColors, $"{name} lenses, tick {i}");
                y[Fx(name).Id].SpiderMotion.Should().Be(x[Fx(name).Id].SpiderMotion, $"{name} arms, tick {i}");
            }
        }
    }

    [Fact]
    public void Modulation_stillComposesOverTheWave_insideStagesBand()
    {
        var profile = Profile(Wave(s => s with { Background = PathBackground.Floor })) with
        {
            Modulation = [new IntensityModulation { Kind = ModulationKind.Oscillate, Depth = 1f, FixtureNames = ["WL", "WR"], Timing = MotionTimingMode.Timer, CycleSeconds = 2f }],
        };
        var stage  = Stage(min: 0.2f);
        var engine = new MotionEngine();
        for (int i = 0; i < 60; i++)
        {
            var intents = Tick(engine, profile, 0.1f, stage: stage);
            foreach (var n in new[] { "WL", "WR" })
                intents[Fx(n).Id].Dimmer.Should().BeInRange(0.2f - 1e-5f, 0.8f + 1e-5f);
        }
    }

    // ── Reset, handover, determinism ─────────────────────────────────────

    [Fact]
    public void Reset_whenThePathIsDropped_aReturningWaveStartsAtTheBeginning()
    {
        var engine = new MotionEngine();
        var path   = Profile(Wave());

        for (int i = 0; i < 4; i++) Tick(engine, path);                                      // head on node 3
        var plain = Tick(engine, new MotionProfile { Name = "none" });
        plain[Bar.Id].SegmentColors.Should().BeNull("a profile without a path leaves the bar to Stage");
        plain[Fx("WL").Id].Dimmer.Should().Be(Composed);

        LitNodes(Nodes(Tick(engine, path))).Single().Should().Be(0, "a wave that comes back starts clean at its first node");
    }

    [Fact]
    public void ANullProfile_resetsToo()
    {
        var engine = new MotionEngine();
        for (int i = 0; i < 4; i++) Tick(engine, Profile(Wave()));
        engine.Evolve(null, null, 1f, Intents(), Rig, Palette);
        LitNodes(Nodes(Tick(engine, Profile(Wave())))).Single().Should().Be(0);
    }

    [Fact]
    public void Determinism_sameInputs_sameOutput_andNoRandomnessIsDrawn()
    {
        var a = new MotionEngine(new Random(9));
        var b = new MotionEngine(new ForbiddenRandom());          // throws if anything asks it for a number

        var profile = MotionProfiles.CurtainWaveRhythmic;
        for (int i = 0; i < 300; i++)
        {
            var audio = Locked((i % 10) / 10f, bar: i / 40);
            Tick(a, profile, 0.05f, audio).Should().BeEquivalentTo(Tick(b, profile, 0.05f, audio), $"tick {i}");
        }
    }

    private sealed class ForbiddenRandom : Random
    {
        public override int Next() => throw new InvalidOperationException("the path wave must not draw random numbers");
        public override int Next(int maxValue) => Next();
        public override int Next(int minValue, int maxValue) => Next();
        public override double NextDouble() => Next();
        protected override double Sample() => Next();
        public override void NextBytes(byte[] buffer) => Next();
    }

    [Fact]
    public void VibeHandover_throughTheDirector_comesAndGoesCleanly()
    {
        var director = new ShowDirector(Rig, seed: 3);
        var t0       = new DateTimeOffset(2026, 10, 31, 20, 0, 0, TimeSpan.Zero);
        long ms      = 0;
        RigIntent Step() => director.Tick(new ShowContext { Now = t0.AddMilliseconds(ms += 33) });

        // A flat-band Stage (Curtain Field: Min = Max) that enables WL, WR and the bar, and a path over it.
        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = MotionProfiles.CurtainWaveForward });
        RigIntent last = null!;
        var seen = new HashSet<string>();
        for (int i = 0; i < 400; i++)
        {
            last = Step();
            seen.Add(string.Join("", Enumerable.Range(0, 8).Select(z => last.Fixtures[Bar.Id].SegmentColors is { } s && s[z].R + s[z].G + s[z].B > 0.05f ? '#' : '.')));
        }
        seen.Count.Should().BeGreaterThan(3, "the bar's lit zones change as the wave passes");

        // Hand over to a Motion that authors nothing: the path's writes stop at once and Stage's solid bar stands.
        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = MotionProfiles.AllOff });
        for (int i = 0; i < 20; i++) last = Step();
        last.Fixtures[Bar.Id].SegmentColors.Should().BeNull();
        last.Fixtures[Fx("WL").Id].IsActive.Should().BeTrue();
        last.Fixtures[Fx("WR").Id].IsActive.Should().BeTrue();
    }

    // ── Catalog ──────────────────────────────────────────────────────────

    [Fact]
    public void TheThreeExperimentalProfiles_areInThePicker_andBoundToNoVibe()
    {
        var experimental = new[] { MotionProfiles.CurtainWaveForward, MotionProfiles.CurtainWavePingPong, MotionProfiles.CurtainWaveRhythmic };

        MotionProfiles.All.Should().Contain(experimental);
        experimental.Select(p => p.Name).Should().OnlyHaveUniqueItems();
        experimental.Should().OnlyContain(p => p.PathChoreography != null && p.Description.StartsWith("Experimental. Pick"));

        var vibes = new[] { SunsetVibes.All, MoonlightVibes.All, StarboundVibes.All, AfterglowVibes.All }.SelectMany(v => v);
        vibes.Select(v => v.Motion.Name).Should().NotContain(experimental.Select(p => p.Name));
        vibes.Should().OnlyContain(v => v.Motion.PathChoreography == null, "no Vibe uses the path in M1");

        MotionProfiles.CurtainWaveForward.PathChoreography!.Direction.Should().Be(ProgressionMode.Forward);
        MotionProfiles.CurtainWavePingPong.PathChoreography!.Direction.Should().Be(ProgressionMode.PingPong);
        MotionProfiles.CurtainWaveRhythmic.PathChoreography!.Timing.Should().Be(MotionTimingMode.Beat);
    }

    // ── M0: the suspected bar-line alignment issue (characterisation; no clock behaviour changed) ──────────

    [Fact]
    public void M0_aFourBeatCounter_startedMidBar_stepsOffTheBarLine_whileABarCounterStepsOnIt()
    {
        // 120 BPM at 40 ticks a second: a beat is 20 ticks. Observation begins on the second beat of a bar.
        var clock  = new MusicalClock();
        var beats4 = new StepCounter();
        var bars1  = new StepCounter();

        var beatSteps = new List<int>();
        var barSteps  = new List<int>();
        int startBeat = 1;                                          // beat index 1 of bar 0 (bar = beat / 4)

        for (int tick = 0; tick < 20 * 17; tick++)
        {
            int beat = startBeat + tick / 20;
            clock.Update(Locked((tick % 20) / 20f, bar: beat / 4), 0.025f);
            if (beats4.Advance(clock, StepUnit.Beats, 4, MusicalClock.DefaultBeatSeconds)) beatSteps.Add(startBeat + tick / 20);
            if (bars1.Advance(clock, StepUnit.Bars, 1, MusicalClock.DefaultBeatSeconds))   barSteps.Add(startBeat + tick / 20);
        }

        barSteps.Should().OnlyContain(b => b % 4 == 0, "a bar counter steps when the bar index changes, i.e. on beat 1");
        beatSteps.Should().NotBeEmpty();
        beatSteps.Should().OnlyContain(b => b % 4 != 0, "a 4-beat counter counts from where it started, so it never lands on the bar line here");
        beatSteps.Intersect(barSteps).Should().BeEmpty("two layers authored 'every 4 beats' and 'every bar' are offset — the alignment issue the plan flagged (F2)");
    }

    // ── Synthetic golden ─────────────────────────────────────────────────

    private static ulong Mix(ulong h, ulong v) { h ^= v; return h * 1099511628211UL; }
    private static ulong Mix(ulong h, float f) => Mix(h, (ulong)BitConverter.SingleToInt32Bits(f) & 0xFFFFFFFFUL);
    private static ulong Mix(ulong h, RgbColor c) => Mix(Mix(Mix(h, c.R), c.G), c.B);

    /// <summary>600 ticks of a profile on the default rig with Stage's WL/WR/bar lit, a locked-then-lost-then-locked beat, and a fixed palette.</summary>
    private static string Golden(MotionProfile profile)
    {
        var engine = new MotionEngine(new Random(1));
        ulong h = 14695981039346656037UL;
        for (int i = 0; i < 600; i++)
        {
            AudioSnapshot? audio = (i / 100) % 3 == 1 ? null : Locked((i % 12) / 12f, bar: i / 48, bpm: 125f);
            var intents = Tick(engine, profile, 0.033f, audio, stage: Stage(min: 0.1f));
            foreach (var name in new[] { "WL", "WR", "Pixel Bar" })
            {
                var fi = intents[Fx(name).Id];
                h = Mix(h, fi.IsActive ? 1UL : 0UL);
                h = Mix(h, fi.Dimmer);
                h = Mix(h, fi.Color);
                if (fi.SegmentColors is { } seg) foreach (var c in seg) h = Mix(h, c);
            }
        }
        return h.ToString("x16");
    }

    private static readonly Dictionary<string, string> RecordedGolden = new()
    {
        ["CurtainWaveForward"]  = "a7abd5e8728eeb00",
        ["CurtainWavePingPong"] = "b37ec16dfb8fe7f3",
        ["CurtainWaveRhythmic"] = "38b4ad83bd71cd39",
    };

    [Fact]
    public void SyntheticGolden_theThreeExperimentalWaves_matchTheirRecordedOutput()
    {
        var actual = new[] { MotionProfiles.CurtainWaveForward, MotionProfiles.CurtainWavePingPong, MotionProfiles.CurtainWaveRhythmic }
            .ToDictionary(p => p.Name, Golden);

        actual.Values.Distinct().Should().HaveCount(3, "each wave looks different");
        actual.Should().BeEquivalentTo(RecordedGolden,
            "the path wave's output is pinned; if this changes on purpose, re-record: " + string.Join(", ", actual.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}

internal static class TestExtensions
{
    internal static TResult Let<T, TResult>(this T value, Func<T, TResult> f) => f(value);
}
