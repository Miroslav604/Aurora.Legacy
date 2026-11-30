namespace Aurora.Show.Tests;

/// <summary>
/// M2 — flexible paths, the Converge/Diverge and Call &amp; Response gestures, the additive musical clock, path events and the Spider
/// choreography that waits on them. Pure functions are pinned directly; the engine tests then drive <see cref="MotionEngine"/>
/// with synthetic intents and audio. Nothing here uses the Vibe catalog.
/// </summary>
public sealed class PathGestureTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static FixtureInstance Fx(string n) => Rig.Fixtures.First(f => f.Name == n);
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

    private static readonly RgbColor Red = new(1f, 0f, 0f), Blue = new(0f, 0f, 1f), Green = new(0f, 1f, 0f);
    private static ColorPalette Palette => new() { Primary = Red, Secondary = Blue, Accent = Green };
    private const float Composed = 0.6f;

    // ── Harness ──────────────────────────────────────────────────────────

    private static Dictionary<Guid, FixtureIntent> Intents(bool wl = true, bool wr = true, bool bar = true, params string[] also)
    {
        bool On(FixtureInstance f) => f.Name switch { "WL" => wl, "WR" => wr, "Pixel Bar" => bar, _ => also.Contains(f.Name) };
        return Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => On(f)
                ? new FixtureIntent { IsActive = true, Dimmer = Composed, Color = new RgbColor(0.5f, 0.5f, 0.5f) }
                : new FixtureIntent { IsActive = false });
    }

    private static StageProfile Stage() => new()
    {
        Name     = "s",
        Fixtures = new[] { "WL", "WR", "Pixel Bar" }.ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = 0f, MaxIntensity = 0.8f }),
    };

    /// <summary>Whole-node steps, one per second-long tick, dark between, so a node is lit or it is not.</summary>
    private static PathChoreographySettings Hop(Func<PathChoreographySettings, PathChoreographySettings>? tune = null)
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
        Dictionary<Guid, FixtureIntent>? intents = null)
    {
        intents ??= Intents();
        engine.Evolve(profile, audio, dt, intents, Rig, Palette, Stage());
        return intents;
    }

    /// <summary>Each node's brightness in [0,1]: a wash by its level against what Stage composed, a bar zone by its brightest channel.</summary>
    private static float[] Read(Dictionary<Guid, FixtureIntent> intents, PathGeometry g) =>
        [.. g.Nodes.Select(n => n.Zone is { } z
            ? (intents[Bar.Id].SegmentColors is { } zs ? Math.Max(zs[z].R, Math.Max(zs[z].G, zs[z].B)) : 0f)
            : (intents[Fx(n.Fixture).Id] is { IsActive: true } fi ? fi.Dimmer / Composed : 0f))];

    private static int[] Lit(float[] nodes) => Enumerable.Range(0, nodes.Length).Where(i => nodes[i] > 0.5f).ToArray();

    private static AudioSnapshot Locked(float phase, int bar = 0, int beatInBar = 0, int phrase4 = 0, int phrase8 = 0, float bpm = 120f) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = bpm },
            Beat        = new BeatState { Phase = phase, BarIndex = bar, BeatInBar = beatInBar, Phrase4Index = phrase4, Phrase8Index = phrase8 },
        },
    };

    // ══ Flexible paths ═══════════════════════════════════════════════════

    [Fact]
    public void EveryGeometry_hasItsDocumentedNodes()
    {
        string Name(PathNode n) => n.Zone is { } z ? $"PB{z + 1}" : n.Fixture;
        string Route(PathGeometry g) => string.Join(">", g.Nodes.Select(Name));

        Route(PathPresets.Curtain).Should().Be("PB1>PB2>PB3>PB4>PB5>PB6>PB7>PB8");
        Route(PathPresets.ExtendedCurtain).Should().Be("WL>PB1>PB2>PB3>PB4>PB5>PB6>PB7>PB8>WR");
        Route(PathPresets.LeftCascade).Should().Be("WL>PB1>PB2>PB3>PB4>PB5>PB6>PB7>PB8");
        Route(PathPresets.RightCascade).Should().Be("PB1>PB2>PB3>PB4>PB5>PB6>PB7>PB8>WR");
        Route(PathPresets.WallDialogue).Should().Be("WL>WR");
        PathPresets.All.Select(g => g.Nodes.Count).Should().Equal(8, 10, 9, 9, 2);
        PathPresets.All.Select(g => g.Label).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void BarFlipped_reversesOnlyTheBarRun_inPlace_andIsItsOwnInverse()
    {
        string Zones(PathGeometry g) => string.Join("", g.Nodes.Select(n => n.Zone is { } z ? (z + 1).ToString() : n.Fixture[0].ToString()));

        Zones(PathPresets.ExtendedCurtain.BarFlipped()).Should().Be("W87654321W");
        Zones(PathPresets.LeftCascade.BarFlipped()).Should().Be("W87654321");
        Zones(PathPresets.RightCascade.BarFlipped()).Should().Be("87654321W");
        Zones(PathPresets.Curtain.BarFlipped()).Should().Be("87654321");

        PathPresets.WallDialogue.HasBar.Should().BeFalse();
        PathPresets.WallDialogue.BarFlipped().Nodes.Should().Equal(PathPresets.WallDialogue.Nodes, "there is no bar to flip");

        foreach (var g in PathPresets.All)
            g.BarFlipped().BarFlipped().Nodes.Should().Equal(g.Nodes);
    }

    [Fact]
    public void Identify_namesTheGeometry_andWhetherItsBarIsFlipped()
    {
        foreach (var g in PathPresets.All)
        {
            PathPresets.Identify(g)!.Value.Should().Be((g, false));
            if (g.HasBar) PathPresets.Identify(g.BarFlipped())!.Value.Should().Be((g, true));
        }

        PathPresets.Identify(PathPresets.ExtendedCurtain.Reversed()).Should().BeNull("a wholly reversed route is Custom");
        PathPresets.Identify(new PathGeometry { Nodes = [new PathNode { Fixture = "WL" }] }).Should().BeNull();
    }

    [Fact]
    public void EveryGeometry_walksItsNodesInOrder_unflippedAndFlipped()
    {
        foreach (var preset in PathPresets.All)
        foreach (var flipped in preset.HasBar ? new[] { false, true } : new[] { false })
        {
            var route  = flipped ? preset.BarFlipped() : preset;
            var engine = new MotionEngine();
            var profile = Profile(Hop(s => s with { Path = route }));

            for (int step = 0; step < route.Nodes.Count * 2 + 1; step++)
                Lit(Read(Tick(engine, profile), route)).Should().Equal(new[] { step % route.Nodes.Count },
                    $"{route.Label}, step {step}: the head is on node {step % route.Nodes.Count} in path order");
        }
    }

    [Fact]
    public void ABarFlippedPath_lightsTheOtherEndOfTheBarFirst()
    {
        var engine  = new MotionEngine();
        var flipped = PathPresets.LeftCascade.BarFlipped();
        Tick(engine, Profile(Hop(s => s with { Path = flipped })));                       // step 0: WL
        var second = Tick(engine, Profile(Hop(s => s with { Path = flipped })));          // step 1: the first bar node of the flipped route = PB8

        var zones = second[Bar.Id].SegmentColors!;
        Enumerable.Range(0, 8).Where(z => zones[z].R > 0.5f).Should().Equal(7);
    }

    [Fact]
    public void ABarOnlyPath_leavesTheWashesToStage_andTheWashChoreography()
    {
        var wash = new WashChoreographySettings { Fixtures = ["WL", "WR"], Size = 1, Timing = MotionTimingMode.Timer, StepSeconds = 1f };
        var profile = new MotionProfile { Name = "p", WashChoreography = wash, PathChoreography = Hop(s => s with { Path = PathPresets.Curtain }) };
        var engine  = new MotionEngine();

        var lit = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            var intents = Tick(engine, profile);
            lit.Add(string.Join("", new[] { "WL", "WR" }.Where(n => intents[Fx(n).Id].IsActive)));
        }
        lit.Should().OnlyContain(x => x == "WL" || x == "WR", "exactly one wash is lit each tick: the wash choreography still owns them, the path names none");
        lit.Zip(lit.Skip(1), (a, b) => a != b).Should().OnlyContain(changed => changed, "and it alternates");
    }

    [Fact]
    public void AWashOnlyPath_leavesTheBarAnimationRunning()
    {
        var animation = new PixelBarAnimation { Width = 1, Colour = PixelBarColour.Accent, Timing = MotionTimingMode.Timer, StepSeconds = 1f };
        var profile = new MotionProfile
        {
            Name = "p",
            PixelBar = new PixelBarSettings { Animation = animation },
            PathChoreography = Hop(s => s with { Path = PathPresets.WallDialogue }),
        };

        var engine = new MotionEngine();
        Tick(engine, profile);
        Tick(engine, profile)[Bar.Id].SegmentColors!.Should().Contain(c => c.G > 0.9f, "the path names no bar zone, so the bar animation is not suppressed");
    }

    [Fact]
    public void StageDisabledNodes_closeUpEveryGeometry_withoutActivatingAnything()
    {
        // Left cascade without WL: eight bar nodes remain.
        var engine = new MotionEngine();
        var profile = Profile(Hop(s => s with { Path = PathPresets.LeftCascade }));
        var seen = new List<int>();
        for (int i = 0; i < 10; i++)
        {
            var intents = Tick(engine, profile, intents: Intents(wl: false));
            intents[Fx("WL").Id].IsActive.Should().BeFalse();
            seen.Add(Lit(Read(intents, PathPresets.LeftCascade)).Single());
        }
        seen.Should().Equal(Enumerable.Range(0, 10).Select(i => 1 + i % 8));

        // Wall dialogue without WR: one node, always the head.
        engine = new MotionEngine();
        profile = Profile(Hop(s => s with { Path = PathPresets.WallDialogue }));
        for (int i = 0; i < 4; i++)
        {
            var intents = Tick(engine, profile, intents: Intents(wr: false));
            intents[Fx("WR").Id].IsActive.Should().BeFalse();
            Lit(Read(intents, PathPresets.WallDialogue)).Should().Equal(new[] { 0 });
        }

        // Right cascade without the bar: only WR is left to light.
        engine = new MotionEngine();
        profile = Profile(Hop(s => s with { Path = PathPresets.RightCascade }));
        var noBar = Tick(engine, profile, intents: Intents(bar: false));
        noBar[Bar.Id].IsActive.Should().BeFalse();
        noBar[Bar.Id].SegmentColors.Should().BeNull();
    }

    // ══ Converge / Diverge ═══════════════════════════════════════════════

    [Fact]
    public void Rings_nestPairsFromTheEnds_forOddAndEvenCounts()
    {
        PathPatterns.Rings(10).Should().Be(5);
        PathPatterns.Rings(9).Should().Be(5, "the middle node is a ring of its own");
        PathPatterns.Rings(8).Should().Be(4);
        PathPatterns.Rings(2).Should().Be(1);
        PathPatterns.Rings(1).Should().Be(1);

        Enumerable.Range(0, 10).Select(i => PathPatterns.RingOf(i, 10)).Should().Equal(0, 1, 2, 3, 4, 4, 3, 2, 1, 0);
        Enumerable.Range(0, 9).Select(i => PathPatterns.RingOf(i, 9)).Should().Equal(0, 1, 2, 3, 4, 3, 2, 1, 0);
    }

    [Fact]
    public void SymmetricHeat_isMirrorSymmetric_forEveryCountHeadAndWidth()
    {
        for (int n = 1; n <= 11; n++)
        for (int width = 1; width <= 4; width++)
        foreach (bool inward in new[] { true, false })
        for (float head = 0f; head < PathPatterns.Rings(n) + 1; head += 0.37f)
        {
            var h = PathPatterns.SymmetricHeat(n, head, +1, width, inward);
            h.Should().HaveCount(n);
            for (int i = 0; i < n; i++) h[i].Should().BeApproximately(h[n - 1 - i], 1e-6f, $"n={n} w={width} head={head}");
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(9)]
    [InlineData(8)]
    public void Converge_movesFromTheEndsToTheMiddle_andDivergeBack(int nodes)
    {
        // A path of `nodes` washes-or-zones: use the bar-based geometries so the count is exact.
        var route = nodes switch { 10 => PathPresets.ExtendedCurtain, 9 => PathPresets.LeftCascade, _ => PathPresets.Curtain };
        int rings = PathPatterns.Rings(nodes);

        foreach (var gesture in new[] { PathGesture.Converge, PathGesture.Diverge })
        {
            var engine = new MotionEngine();
            var profile = Profile(Hop(s => s with { Path = route, Gesture = gesture }));

            for (int step = 0; step <= rings; step++)
            {
                int ring = gesture == PathGesture.Converge ? step % rings : rings - 1 - step % rings;
                var expected = Enumerable.Range(0, nodes).Where(i => PathPatterns.RingOf(i, nodes) == ring).ToArray();
                Lit(Read(Tick(engine, profile), route)).Should().Equal(expected, $"{gesture} on {nodes} nodes, step {step}");
            }
        }
    }

    [Fact]
    public void Converge_pingPong_closesInThenOpensOut_withoutDwellingAtTheTurn()
    {
        var route  = PathPresets.ExtendedCurtain;
        var engine = new MotionEngine();
        var profile = Profile(Hop(s => s with { Path = route, Gesture = PathGesture.Converge, Direction = ProgressionMode.PingPong }));

        var rings = new List<int>();
        for (int i = 0; i < 11; i++)
        {
            var lit = Lit(Read(Tick(engine, profile), route));
            lit.Should().HaveCount(2);
            rings.Add(PathPatterns.RingOf(lit[0], 10));
        }
        rings.Should().Equal(0, 1, 2, 3, 4, 3, 2, 1, 0, 1, 2);
    }

    [Fact]
    public void Converge_widthLightsSeveralRings_andTheTrailStaysSymmetric()
    {
        var route  = PathPresets.ExtendedCurtain;
        var engine = new MotionEngine();
        var profile = Profile(Hop(s => s with { Path = route, Gesture = PathGesture.Converge, Width = 2, Tail = 2, Motion = PixelBarMotion.Smooth }));

        for (int i = 0; i < 160; i++)
        {
            var nodes = Read(Tick(engine, profile, dt: 0.25f), route);
            for (int k = 0; k < 10; k++) nodes[k].Should().BeApproximately(nodes[9 - k], 1e-4f, $"tick {i}");
        }
    }

    [Fact]
    public void Converge_closesUpOverStageDisabledNodes_andStaysSymmetricOverWhatIsLeft()
    {
        var route  = PathPresets.ExtendedCurtain;
        var engine = new MotionEngine();
        var profile = Profile(Hop(s => s with { Path = route, Gesture = PathGesture.Converge }));

        // WL off: nine nodes remain (PB1..PB8, WR), so the rings are nested over those: 0={PB1,WR}, 4={PB5}.
        var sets = new List<int[]>();
        for (int i = 0; i < 5; i++) sets.Add(Lit(Read(Tick(engine, profile, intents: Intents(wl: false)), route)));
        sets.Select(x => string.Join(",", x)).Should().Equal("1,9", "2,8", "3,7", "4,6", "5");
    }

    [Fact]
    public void Normalize_dropsWhatTheSymmetricAndCallGesturesCannotUse()
    {
        var c = PathPatterns.Normalize(new PathChoreographySettings { Gesture = PathGesture.Converge, Direction = ProgressionMode.Reverse, Wrap = true });
        (c.Direction, c.Wrap).Should().Be((ProgressionMode.Forward, false));

        PathPatterns.Normalize(new PathChoreographySettings { Gesture = PathGesture.Diverge, Direction = ProgressionMode.PingPong }).Direction
            .Should().Be(ProgressionMode.PingPong, "back and forth survives");

        var r = PathPatterns.Normalize(new PathChoreographySettings { Gesture = PathGesture.CallResponse, Direction = ProgressionMode.PingPong, Wrap = true, ResponseDelay = 99, ResponseLevel = 7f });
        (r.Direction, r.Wrap, r.ResponseDelay, r.ResponseLevel).Should().Be((ProgressionMode.Forward, false, 8, 1f));
    }

    // ══ Call & Response ══════════════════════════════════════════════════

    [Fact]
    public void CallCount_givesTheOddNodeToTheCaller()
    {
        (PathPatterns.CallCount(10), PathPatterns.CallCount(9), PathPatterns.CallCount(8), PathPatterns.CallCount(2), PathPatterns.CallCount(1))
            .Should().Be((5, 5, 4, 1, 1));
        PathPatterns.IsResponse(4, 10, reversed: false).Should().BeFalse();
        PathPatterns.IsResponse(5, 10, reversed: false).Should().BeTrue();
        PathPatterns.IsResponse(5, 10, reversed: true).Should().BeFalse("reversed, the far end calls");
        PathPatterns.IsResponse(4, 10, reversed: true).Should().BeTrue();
    }

    [Fact]
    public void CallResponse_sequential_sweepsTheCall_waits_thenSweepsTheAnswer()
    {
        // 10 nodes, hold 1, delay 2: call 0..4 at steps 0..4, silence 5-6, answer 5..9 at steps 7..11, silence 12-13, cycle 14.
        PathPatterns.CallResponseCycle(10, 1, 2, CallResponseOrder.Sequential).Should().Be(14);

        int[] LitAt(int phase) => Lit(PathPatterns.CallResponseHeat(10, phase, 1, 2, CallResponseOrder.Sequential, 1f, reversed: false));

        for (int p = 0; p < 5; p++)  LitAt(p).Should().Equal(new[] { p }, $"call, step {p}");
        LitAt(5).Should().BeEmpty();
        LitAt(6).Should().BeEmpty();
        for (int p = 7; p < 12; p++) LitAt(p).Should().Equal(new[] { p - 2 }, $"answer, step {p}");
        LitAt(12).Should().BeEmpty();
        LitAt(13).Should().BeEmpty();
        LitAt(14).Should().Equal(new[] { 0 }, "and the call comes round again");
    }

    [Fact]
    public void CallResponse_alternating_lightsEachRegionAsABlock_inTurn()
    {
        // hold 2, delay 1: call block steps 0-1, silence 2, answer block steps 3-4, silence 5, cycle 6.
        PathPatterns.CallResponseCycle(10, 2, 1, CallResponseOrder.Alternating).Should().Be(6);

        int[] LitAt(int phase) => Lit(PathPatterns.CallResponseHeat(10, phase, 2, 1, CallResponseOrder.Alternating, 1f, false));

        LitAt(0).Should().Equal(0, 1, 2, 3, 4);
        LitAt(1).Should().Equal(0, 1, 2, 3, 4);
        LitAt(2).Should().BeEmpty();
        LitAt(3).Should().Equal(5, 6, 7, 8, 9);
        LitAt(4).Should().Equal(5, 6, 7, 8, 9);
        LitAt(5).Should().BeEmpty();
    }

    [Fact]
    public void CallResponse_delayZero_isGapless_andTheResponseLevelScalesOnlyTheAnswer()
    {
        // No delay: the answer's first node follows the call's last with no empty step between.
        var seq = Enumerable.Range(0, 11).Select(p => Lit(PathPatterns.CallResponseHeat(10, p, 1, 0, CallResponseOrder.Sequential, 1f, false))).ToArray();
        seq.Should().OnlyContain(l => l.Length == 1);
        seq.Take(10).Select(l => l[0]).Should().Equal(Enumerable.Range(0, 10));

        var heat = PathPatterns.CallResponseHeat(10, 6, 2, 0, CallResponseOrder.Sequential, 0.4f, false);
        heat.Take(5).Max().Should().BeLessThanOrEqualTo(1f);
        PathPatterns.CallResponseHeat(10, 0, 1, 0, CallResponseOrder.Sequential, 0.4f, false)[0].Should().Be(1f, "the call is always full");
        PathPatterns.CallResponseHeat(10, 5, 1, 0, CallResponseOrder.Sequential, 0.4f, false)[5].Should().BeApproximately(0.4f, 1e-5f);
    }

    [Fact]
    public void CallResponse_reversed_makesTheFarEndTheCaller_andSweepsTowardTheStart()
    {
        int[] LitAt(int p) => Lit(PathPatterns.CallResponseHeat(10, p, 1, 0, CallResponseOrder.Sequential, 1f, reversed: true));
        Enumerable.Range(0, 10).Select(p => LitAt(p).Single()).Should().Equal(9, 8, 7, 6, 5, 4, 3, 2, 1, 0);
    }

    [Fact]
    public void CallResponse_smooth_neverExceedsItsLevels()
    {
        for (float p = 0f; p < 30f; p += 0.13f)
        {
            var h = PathPatterns.CallResponseHeat(10, p, 2, 1, CallResponseOrder.Sequential, 0.5f, false);
            h.Take(5).Should().OnlyContain(x => x >= 0f && x <= 1f + 1e-5f);
            h.Skip(5).Should().OnlyContain(x => x >= 0f && x <= 0.5f + 1e-5f);
        }
    }

    [Fact]
    public void CallResponse_throughTheEngine_gives_eachRegionItsOwnPaletteRole()
    {
        var route = PathPresets.ExtendedCurtain;
        var engine = new MotionEngine();
        var profile = Profile(Hop(s => s with
        {
            Path = route, Gesture = PathGesture.CallResponse, ResponseOrder = CallResponseOrder.Alternating, ResponseDelay = 1,
            CallRole = PaletteRole.Primary, ResponseRole = PaletteRole.Accent, Width = 1,
        }));

        // Alternating, hold 1, delay 1: step 0 = call block, step 1 = silence, step 2 = answer block.
        var call = Tick(engine, profile);
        Tick(engine, profile);
        var answer = Tick(engine, profile);

        call[Fx("WL").Id].Color.Should().Be(Red);
        call[Fx("WL").Id].IsActive.Should().BeTrue();
        call[Fx("WR").Id].IsActive.Should().BeFalse("the answer has not come yet");
        call[Bar.Id].SegmentColors!.Take(4).Should().OnlyContain(c => c.R > 0.99f && c.G < 1e-3f, "bar zones 1-4 are the call: Primary");

        answer[Fx("WR").Id].Color.Should().Be(Green);
        answer[Fx("WL").Id].IsActive.Should().BeFalse();
        answer[Bar.Id].SegmentColors!.Skip(4).Should().OnlyContain(c => c.G > 0.99f && c.R < 1e-3f, "bar zones 5-8 answer in Accent");
    }

    [Fact]
    public void WallDialogue_isAConversationBetweenTheTwoWalls()
    {
        var route = PathPresets.WallDialogue;
        var engine = new MotionEngine();
        var profile = Profile(Hop(s => s with { Path = route, Gesture = PathGesture.CallResponse, ResponseOrder = CallResponseOrder.Sequential, ResponseDelay = 1 }));

        // 2 nodes, hold 1, delay 1: WL at 0, silence at 1, WR at 2, silence at 3, cycle 4.
        var lit = Enumerable.Range(0, 9).Select(_ => string.Join("", new[] { "WL", "WR" }.Where(n => Tick(engine, profile)[Fx(n).Id].IsActive))).ToArray();
        // (each Tick above advances the engine once per name; recompute with one tick per step instead)
        engine = new MotionEngine();
        var steps = new List<string>();
        for (int i = 0; i < 9; i++)
        {
            var intents = Tick(engine, profile);
            steps.Add(string.Join("", new[] { "WL", "WR" }.Where(n => intents[Fx(n).Id].IsActive)));
        }
        steps.Should().Equal("WL", "", "WR", "", "WL", "", "WR", "", "WL");
        lit.Should().NotBeNull();
    }

    // ══ Shared musical clock ═════════════════════════════════════════════

    private static (MusicalClock Clock, Func<int, int, bool> Beat) Drive()
    {
        // Feeds one tick per call; returns whether the tick crossed a beat. 20 ticks to a beat.
        var clock = new MusicalClock();
        return (clock, (tick, beatInBar) =>
        {
            clock.Update(Locked((tick % 20) / 20f, bar: 0, beatInBar: beatInBar), 0.025f);
            return clock.BeatFired;
        });
    }

    [Fact]
    public void AlignedStepCounter_landsOnTheBarLine_wherePlainCountingDoesNot()
    {
        // Observation starts on beat 2 of a bar. A plain 4-beat counter steps 4 beats later (beat 2 again); the aligned one waits for beat 1.
        foreach (int count in new[] { 1, 2, 4 })
        {
            var clock   = new MusicalClock();
            var aligned = new AlignedStepCounter();
            var plain   = new StepCounter();
            var alignedSteps = new List<int>();
            var plainSteps   = new List<int>();

            for (int tick = 0; tick < 20 * 17; tick++)
            {
                int beat = 1 + tick / 20;                     // absolute beat index; beat 1 (0-based) is beat 2 of bar 0
                clock.Update(Locked((tick % 20) / 20f, bar: beat / 4, beatInBar: beat % 4 + 1), 0.025f);
                if (aligned.Advance(clock, count, 0.5f)) alignedSteps.Add(beat);
                if (plain.Advance(clock, StepUnit.Beats, count, 0.5f)) plainSteps.Add(beat);
            }

            alignedSteps.Should().NotBeEmpty();
            alignedSteps.Should().OnlyContain(b => b % 4 % count == 0, $"every {count} beat(s) from the bar line");
            if (count == 4) alignedSteps.Should().OnlyContain(b => b % 4 == 0, "four beats aligned = the downbeat");
            if (count == 4) plainSteps.Should().OnlyContain(b => b % 4 != 0, "the plain counter is the one that drifts off the bar line");
        }
    }

    [Fact]
    public void AlignedStepCounter_withoutALock_fallsBackToATimer_deterministically()
    {
        int Run()
        {
            var clock = new MusicalClock();
            var counter = new AlignedStepCounter();
            int steps = 0;
            for (int i = 0; i < 100; i++)
            {
                clock.Update(null, 0.1f);                   // 10 s with no tempo ever heard: 0.5 s per beat, 2 beats per step
                if (counter.Advance(clock, 2, MusicalClock.DefaultBeatSeconds)) steps++;
            }
            return steps;
        }
        Run().Should().Be(10);
        Run().Should().Be(Run());
    }

    [Fact]
    public void AlignedStepCounter_withALockThatPublishesNoBeatPosition_countsPlainBeats()
    {
        var clock = new MusicalClock();
        var counter = new AlignedStepCounter();
        int steps = 0;
        for (int tick = 0; tick < 20 * 8 + 1; tick++)
        {
            clock.Update(Locked((tick % 20) / 20f, beatInBar: 0), 0.025f);
            if (counter.Advance(clock, 2, 0.5f)) steps++;
        }
        steps.Should().Be(4, "BeatInBar 0 = unknown: plain 2-beat counting (8 beats, 4 steps) rather than never stepping");
    }

    [Fact]
    public void StepClock_barAlignedIsOptIn_andTheDefaultIsUnchanged()
    {
        var a = new StepClock();
        var b = new StepClock();
        var clock = new MusicalClock();
        for (int tick = 0; tick < 20 * 12; tick++)
        {
            int beat = 1 + tick / 20;
            clock.Update(Locked((tick % 20) / 20f, bar: beat / 4, beatInBar: beat % 4 + 1), 0.025f);
            a.Due(clock, MotionTimingMode.Beat, ChaseStepBeats.Four, 1, 1f)
             .Should().Be(b.Due(clock, MotionTimingMode.Beat, ChaseStepBeats.Four, 1, 1f, barAligned: false));
        }
    }

    [Fact]
    public void Clock_reportsBars_andPhrases_whenLocked_exactlyOnceEach()
    {
        var clock = new MusicalClock();
        int bars = 0, p4 = 0, p8 = 0;
        for (int tick = 0; tick < 20 * 4 * 33; tick++)         // 33 bars
        {
            int beat = tick / 20, bar = beat / 4;
            clock.Update(Locked((tick % 20) / 20f, bar: bar, beatInBar: beat % 4 + 1, phrase4: bar / 4, phrase8: bar / 8), 0.025f);
            if (clock.BarFired) bars++;
            if (clock.Phrase4Fired) p4++;
            if (clock.Phrase8Fired) p8++;
        }
        (bars, p4, p8).Should().Be((32, 8, 4), "boundaries are changes of the published index; the first locked tick only records it");
    }

    [Fact]
    public void Phrases_withoutALock_keepComingOnATimer_atTheLastTempoHeard()
    {
        var clock = new MusicalClock();
        // Hear 150 BPM (0.4 s a beat), then lose the beat.
        for (int i = 0; i < 10; i++) clock.Update(Locked(i / 10f, bar: 0, beatInBar: 1, bpm: 150f), 0.04f);

        int p4 = 0, p8 = 0;
        for (int i = 0; i < 1000; i++)                          // 100 s with no lock
        {
            clock.Update(null, 0.1f);
            if (clock.Phrase4Fired) p4++;
            if (clock.Phrase8Fired) p8++;
        }
        p4.Should().Be((int)(100f / (0.4f * 16f)));             // 15
        p8.Should().Be((int)(100f / (0.4f * 32f)));             // 7

        // And when the lock returns, a phrase is not invented by the outage.
        clock.Update(Locked(0.1f, bar: 40, beatInBar: 2, phrase4: 10, phrase8: 5), 0.04f);
        clock.Phrase4Fired.Should().BeFalse();
        clock.Phrase8Fired.Should().BeFalse();
        clock.BarFired.Should().BeFalse();
    }

    [Fact]
    public void ExistingClockBehaviour_isUntouched()
    {
        // The original fields behave as before whatever the new ones do: beat wrap, bar index, lock, tempo.
        var clock = new MusicalClock();
        clock.Update(Locked(0.9f, bar: 3, beatInBar: 4, bpm: 100f), 0.05f);
        clock.Update(Locked(0.1f, bar: 3, beatInBar: 1, bpm: 100f), 0.05f);
        (clock.Locked, clock.BeatFired, clock.BarIndex).Should().Be((true, true, 3));
        clock.BeatSeconds.Should().BeApproximately(0.6f, 1e-5f);
        clock.Update(null, 0.05f);
        (clock.Locked, clock.BeatFired).Should().Be((false, false));
        clock.BeatSeconds.Should().BeApproximately(0.6f, 1e-5f, "the last tempo is kept across a loss of lock");
    }

    [Fact]
    public void ABarAlignedPath_stepsOnTheBarLine_throughTheEngine()
    {
        var route = PathPresets.ExtendedCurtain;
        List<int> Run(bool aligned)
        {
            var engine = new MotionEngine();
            var profile = Profile(Hop(s => s with { Path = route, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.Four, BarAligned = aligned }));
            var heads = new List<int>();
            // Starts on beat 2 of a bar: 20 ticks of 0.025 s a beat.
            for (int tick = 0; tick < 20 * 16; tick++)
            {
                int beat = 1 + tick / 20;
                var intents = Tick(engine, profile, 0.025f, Locked((tick % 20) / 20f, bar: beat / 4, beatInBar: beat % 4 + 1));
                int head = Lit(Read(intents, route)).Single();
                if (heads.Count == 0 || heads[^1] != head) heads.Add(head);
            }
            return heads;
        }

        Run(aligned: true).Count.Should().BeGreaterThan(1);
        Run(aligned: true).Should().NotEqual(Run(aligned: false), "an aligned layer steps on different beats from a plain one started mid-bar");
        Run(aligned: false).Should().Equal(Run(aligned: false), "and either is deterministic");
    }

    // ══ Events ═══════════════════════════════════════════════════════════

    private static List<PathEvents> EventsOver(PathChoreographySettings s, int steps, bool[]? present = null)
    {
        var runner = new PathRunner();
        var clock  = new MusicalClock();
        var events = new List<PathEvents>();
        present ??= Enumerable.Repeat(true, s.Path.Nodes.Count).ToArray();
        for (int i = 0; i < steps; i++)
        {
            clock.Update(null, 1f);
            runner.Advance(s, present, clock);
            events.Add(runner.Events);
        }
        return events;
    }

    [Fact]
    public void Events_aForwardWaveWraps_onceAPass()
    {
        var events = EventsOver(Hop(), 25);
        events.Select((e, i) => (e, i)).Where(t => (t.e & PathEvents.Wrapped) != 0).Select(t => t.i).Should().Equal(10, 20);
        events.Where(e => (e & PathEvents.Reversed) != 0).Should().BeEmpty();
        events.Where(e => (e & PathEvents.SegmentStarted) != 0).Should().HaveCount(2);
    }

    [Fact]
    public void Events_aReverseWaveWraps_too()
    {
        var events = EventsOver(Hop(s => s with { Direction = ProgressionMode.Reverse }), 25);
        events.Select((e, i) => (e, i)).Where(t => (t.e & PathEvents.Wrapped) != 0).Select(t => t.i).Should().Equal(10, 20);
    }

    [Fact]
    public void Events_aPingPongReverses_atBothEnds_andStartsASegmentAtTheStart()
    {
        var events = EventsOver(Hop(s => s with { Direction = ProgressionMode.PingPong }), 40);
        events.Select((e, i) => (e, i)).Where(t => (t.e & PathEvents.Reversed) != 0).Select(t => t.i).Should().Equal(10, 18, 28, 36);
        events.Select((e, i) => (e, i)).Where(t => (t.e & PathEvents.SegmentStarted) != 0).Select(t => t.i).Should().Equal(18, 36);
        events.Where(e => (e & PathEvents.Wrapped) != 0).Should().BeEmpty("a ping-pong turns; it does not wrap");
    }

    [Fact]
    public void Events_aCallAndResponseCycleBeginningAgain_isAWrapAndASegment()
    {
        var s = Hop(s => s with { Gesture = PathGesture.CallResponse, ResponseOrder = CallResponseOrder.Alternating, ResponseDelay = 1, Width = 2 });
        int cycle = PathPatterns.CallResponseCycle(10, 2, 1, CallResponseOrder.Alternating);   // 6
        var events = EventsOver(s, cycle * 3 + 1);
        events.Select((e, i) => (e, i)).Where(t => (t.e & PathEvents.SegmentStarted) != 0).Select(t => t.i).Should().Equal(cycle, cycle * 2, cycle * 3);
    }

    [Fact]
    public void Events_aChangeInHowManyNodesArePresent_isNotAGesture()
    {
        var runner = new PathRunner();
        var clock  = new MusicalClock();
        var all    = Enumerable.Repeat(true, 10).ToArray();
        var fewer  = Enumerable.Repeat(true, 10).Select((p, i) => i != 0).ToArray();
        var s      = Hop();

        for (int i = 0; i < 7; i++) { clock.Update(null, 1f); runner.Advance(s, all, clock); }
        clock.Update(null, 1f);
        runner.Advance(s, fewer, clock);
        runner.Events.Should().Be(PathEvents.None, "the head relocates over nine nodes; that is not a wrap");
    }

    // ══ Spider choreography waiting on an event ══════════════════════════

    private static readonly string[] Spiders = ["Spider L", "Spider R"];

    private static SpiderChoreographySettings Quick(ChoreographyStart start = ChoreographyStart.Immediately) => new()
    {
        Timing = MotionTimingMode.Timer, StepSeconds = 0.5f,
        DensityMin = 4, DensityMax = 4,
        BuildStyles = [RevealStyle.Progressive], ReleaseStyles = [RevealStyle.Progressive],
        HoldStepsMin = 2, HoldStepsMax = 2, MoveStepsMin = 2, MoveStepsMax = 2,
        LifetimeMin = 4, LifetimeMax = 4, StartOn = start,
    };

    private static bool SpiderLit(Dictionary<Guid, FixtureIntent> intents) =>
        Spiders.Any(n => intents[Fx(n).Id].SegmentColors is { } c && c.Any(x => x.R + x.G + x.B > 0.05f));

    [Fact]
    public void SpiderStartOn_immediately_isTheOriginalBehaviour()
    {
        var plain = new MotionProfile { Name = "p", SpiderChoreography = Quick() with { StartOn = ChoreographyStart.Immediately } };
        var baseline = new MotionProfile { Name = "p", SpiderChoreography = Quick() };
        var a = new MotionEngine(new Random(8));
        var b = new MotionEngine(new Random(8));

        for (int i = 0; i < 200; i++)
        {
            var x = Tick(a, plain,    0.25f, intents: Intents(also: Spiders));
            var y = Tick(b, baseline, 0.25f, intents: Intents(also: Spiders));
            foreach (var n in Spiders)
            {
                x[Fx(n).Id].SegmentColors.Should().BeEquivalentTo(y[Fx(n).Id].SegmentColors, $"tick {i}");
                x[Fx(n).Id].SpiderMotion.Should().Be(y[Fx(n).Id].SpiderMotion);
            }
        }
    }

    [Fact]
    public void SpiderStartOn_phraseBoundary_holdsDarkAndStill_thenPlaysFromTheBoundary()
    {
        var profile = new MotionProfile { Name = "p", SpiderChoreography = Quick(ChoreographyStart.PhraseBoundary) };
        var engine  = new MotionEngine(new Random(8));

        // Locked at 120 BPM, one tick per 0.05 s (10 per beat); the phrase index turns over at tick 160 (bar 4).
        var heldMotion = new HashSet<string>();
        for (int tick = 0; tick < 160; tick++)
        {
            int beat = tick / 10, bar = beat / 4;
            var intents = Tick(engine, profile, 0.05f, Locked((tick % 10) / 10f, bar: bar, beatInBar: beat % 4 + 1, phrase4: bar / 4), Intents(also: Spiders));
            SpiderLit(intents).Should().BeFalse($"tick {tick}: the execution is planned but waiting for the phrase");
            heldMotion.Add(intents[Fx("Spider L").Id].SpiderMotion?.ToString() ?? "-");
        }
        heldMotion.Should().HaveCount(1, "nothing steps while held, so the arms do not move");

        bool lit = false;
        for (int tick = 160; tick < 260 && !lit; tick++)
        {
            int beat = tick / 10, bar = beat / 4;
            lit = SpiderLit(Tick(engine, profile, 0.05f, Locked((tick % 10) / 10f, bar: bar, beatInBar: beat % 4 + 1, phrase4: bar / 4), Intents(also: Spiders)));
        }
        lit.Should().BeTrue("the boundary released it");
    }

    [Fact]
    public void SpiderStartOn_phraseBoundary_withoutALock_waitsOnTheTimerFallback()
    {
        var profile = new MotionProfile { Name = "p", SpiderChoreography = Quick(ChoreographyStart.PhraseBoundary) };
        var engine  = new MotionEngine(new Random(8));

        // No beat ever heard: 0.5 s a beat, so a four-bar phrase is 8 s. At 0.25 s a tick that is tick 32.
        for (int tick = 1; tick < 32; tick++)
            SpiderLit(Tick(engine, profile, 0.25f, intents: Intents(also: Spiders))).Should().BeFalse($"tick {tick}");

        bool lit = false;
        for (int tick = 32; tick < 60 && !lit; tick++) lit = SpiderLit(Tick(engine, profile, 0.25f, intents: Intents(also: Spiders)));
        lit.Should().BeTrue();
    }

    [Fact]
    public void SpiderStartOn_pathWrapped_waitsForThePathToWrap_andIsImmediateWithoutOne()
    {
        var path = Hop(s => s with { Path = PathPresets.ExtendedCurtain });          // wraps at step 10
        var waiting = new MotionProfile { Name = "p", SpiderChoreography = Quick(ChoreographyStart.PathWrapped), PathChoreography = path };
        var engine  = new MotionEngine(new Random(8));

        var firstLit = -1;
        for (int tick = 0; tick < 40 && firstLit < 0; tick++)
            if (SpiderLit(Tick(engine, waiting, 0.5f, intents: Intents(also: Spiders)))) firstLit = tick;
        firstLit.Should().BeGreaterThan(18, "the path (1 s a node, 0.5 s a tick) wraps after 20 ticks; the Spiders began after it");
        firstLit.Should().BeLessThan(30);

        // No path: nothing to wait for, so the choreography is not held.
        var noPath = new MotionProfile { Name = "p", SpiderChoreography = Quick(ChoreographyStart.PathWrapped) };
        engine = new MotionEngine(new Random(8));
        bool lit = false;
        for (int tick = 0; tick < 8 && !lit; tick++) lit = SpiderLit(Tick(engine, noPath, 0.5f, intents: Intents(also: Spiders)));
        lit.Should().BeTrue("with no path playing the choreography behaves as Immediately");
    }

    [Fact]
    public void SpiderStartOn_holdsAgainAfterEachExecution()
    {
        var path = Hop(s => s with { Path = PathPresets.Curtain, Direction = ProgressionMode.PingPong });   // turns round every seven steps
        var profile = new MotionProfile { Name = "p", SpiderChoreography = Quick(ChoreographyStart.PathReversed), PathChoreography = path };
        var engine  = new MotionEngine(new Random(8));

        // The wave turns round every 6-8 s; an execution lasts a few seconds, then Release ends and the Spiders go dark again until the next turn.
        var litTicks = new List<bool>();
        for (int tick = 0; tick < 200; tick++)
            litTicks.Add(SpiderLit(Tick(engine, profile, 0.25f, intents: Intents(also: Spiders))));

        litTicks.Should().Contain(true);
        litTicks.Should().Contain(false);
        engine.Choreography.Executions.Should().BeGreaterThan(1, "it kept planning executions");
    }

    [Fact]
    public void SpiderHeld_neverMovesTheArms_orLightsALens()
    {
        var profile = new MotionProfile { Name = "p", SpiderChoreography = Quick(ChoreographyStart.PathSegmentStarted),
            PathChoreography = Hop(s => s with { Path = PathPresets.Curtain, Direction = ProgressionMode.PingPong }) };
        var engine  = new MotionEngine(new Random(2));

        // Before the first segment starts (a ping-pong over 8 nodes turns back to the start at step 14) the Spiders are held.
        for (int tick = 0; tick < 13; tick++)
        {
            var intents = Tick(engine, profile, 1f, intents: Intents(also: Spiders));
            SpiderLit(intents).Should().BeFalse();
            intents[Fx("Spider L").Id].IsActive.Should().BeTrue("held is dark lenses on an active fixture, which keeps the arms where they are");
        }
    }

    // ══ Studio round trip, determinism, handover, diagnostics ═════════════

    [Fact]
    public void EveryNewPreset_isMatchedByItself_andEditingItMakesItCustom()
    {
        foreach (var preset in PathPresets.Waves)
        {
            PathPresets.MatchingWave(preset.Settings).Should().BeSameAs(preset);
            PathPresets.MatchingWave(preset.Settings with { Path = PathPresets.WallDialogue }).Should().BeSameAs(preset, "the route is not part of the gesture");
            PathPresets.MatchingWave(preset.Settings with { Width = preset.Settings.Width + 1 }).Should().BeNull();
            PathPatterns.Normalize(preset.Settings).Should().Be(preset.Settings, $"{preset.Name} is already valid as authored");
        }
    }

    [Fact]
    public void ProfileSource_exportsTheNewSettings_andTheSpiderStart()
    {
        var edited = new MotionProfile
        {
            Name = "tuned",
            SpiderChoreography = Quick(ChoreographyStart.PathWrapped),
            PathChoreography   = PathPresets.CallResponseAlternating.Settings with
            {
                Path = PathPresets.WallDialogue, BarAligned = true, Timing = MotionTimingMode.Beat, ResponseDelay = 3, ResponseLevel = 0.5f,
                CallRole = PaletteRole.Accent, ResponseRole = PaletteRole.Secondary,
            },
        };

        string source = System.Text.RegularExpressions.Regex.Replace(ProfileSource.Emit(edited), @"\s+", " ");
        foreach (var expected in new[]
        {
            "Gesture = PathGesture.CallResponse", "ResponseOrder = CallResponseOrder.Alternating", "ResponseDelay = 3", "ResponseLevel = 0.5f",
            "CallRole = PaletteRole.Accent", "ResponseRole = PaletteRole.Secondary", "BarAligned = true", "StartOn = ChoreographyStart.PathWrapped",
            "Label = \"Wall dialogue\"", "Fixture = \"WL\"", "Fixture = \"WR\"",
        })
            source.Should().Contain(expected);
    }

    [Fact]
    public void AGestureRoundTripsThroughTheEditorsRecordOperations_withoutLosingAnything()
    {
        // What the editor does: hold the record, replace fields with `with`, write it back to the profile.
        var profile = new MotionProfile { Name = "x", SpiderChoreography = Quick(), PathChoreography = PathPresets.CurtainForward.Settings };
        var path = profile.PathChoreography!;

        path = path with { Gesture = PathGesture.CallResponse, ResponseDelay = 4, CallRole = PaletteRole.Secondary };
        path = path with { Gesture = PathGesture.Converge };           // switching gesture keeps the call-and-response fields for when it comes back
        path = path with { Gesture = PathGesture.CallResponse };

        path.ResponseDelay.Should().Be(4);
        path.CallRole.Should().Be(PaletteRole.Secondary);
        (profile with { PathChoreography = path }).SpiderChoreography.Should().BeSameAs(profile.SpiderChoreography);
        MotionProfiles.CurtainWaveForward.PathChoreography!.Gesture.Should().Be(PathGesture.Wave, "the catalog instance is untouched");
    }

    [Fact]
    public void EveryGesture_isDeterministic_andDrawsNoRandomNumbers()
    {
        foreach (var preset in PathPresets.Waves)
        {
            var a = new MotionEngine(new Random(5));
            var b = new MotionEngine(new ForbiddenRandom());
            var profile = Profile(preset.Settings);
            for (int i = 0; i < 200; i++)
            {
                var audio = Locked((i % 10) / 10f, bar: i / 40, beatInBar: i / 10 % 4 + 1);
                Tick(a, profile, 0.05f, audio).Should().BeEquivalentTo(Tick(b, profile, 0.05f, audio), $"{preset.Name}, tick {i}");
            }
        }
    }

    private sealed class ForbiddenRandom : Random
    {
        public override int Next() => throw new InvalidOperationException("a path gesture must not draw random numbers");
        public override int Next(int maxValue) => Next();
        public override int Next(int minValue, int maxValue) => Next();
        public override double NextDouble() => Next();
        protected override double Sample() => Next();
        public override void NextBytes(byte[] buffer) => Next();
    }

    [Fact]
    public void Diagnostics_matchTheEngineOutput_forEveryGesture_andPointTheRightWay()
    {
        foreach (var preset in PathPresets.Waves)
        {
            var settings = preset.Settings with { Motion = PixelBarMotion.Smooth, Background = PathBackground.Dark, Path = PathPresets.ExtendedCurtain };
            var engine = new MotionEngine();
            var profile = Profile(settings);

            for (int i = 0; i < 120; i++)
            {
                var intents = Tick(engine, profile, 0.2f);
                var d = engine.PathDiagnostics!;
                d.Gesture.Should().Be(settings.Gesture);
                d.Marker.Should().HaveCount(10);

                var zones = intents[Bar.Id].SegmentColors!;
                for (int z = 0; z < 8; z++)
                {
                    var expected = RgbColor.Lerp(RgbColor.Black, d.Colour[1 + z], d.Heat[1 + z]);
                    zones[z].R.Should().BeApproximately(expected.R, 1e-4f, $"{preset.Name} tick {i} zone {z}");
                    zones[z].G.Should().BeApproximately(expected.G, 1e-4f);
                    zones[z].B.Should().BeApproximately(expected.B, 1e-4f);
                }
                foreach (var (name, node) in new[] { ("WL", 0), ("WR", 9) })
                {
                    var fi = intents[Fx(name).Id];
                    fi.IsActive.Should().Be(d.Heat[node] > 0f, $"{preset.Name} tick {i} {name}");
                    if (fi.IsActive) fi.Dimmer.Should().BeApproximately(d.Heat[node] * Composed, 1e-4f);
                }
            }
        }
    }

    [Fact]
    public void Markers_pointInward_forConverge_outward_forDiverge()
    {
        foreach (var (gesture, leftArrow) in new[] { (PathGesture.Converge, +1), (PathGesture.Diverge, -1) })
        {
            var engine = new MotionEngine();
            var profile = Profile(Hop(s => s with { Path = PathPresets.ExtendedCurtain, Gesture = gesture }));
            for (int i = 0; i < 6; i++)
            {
                Tick(engine, profile);
                var m = engine.PathDiagnostics!.Marker;
                var marked = Enumerable.Range(0, 10).Where(k => m[k] != 0).ToArray();
                marked.Should().HaveCount(2);
                m[marked[0]].Should().Be(leftArrow, $"{gesture}: the left lead");
                m[marked[1]].Should().Be(-leftArrow, $"{gesture}: the right lead");
                (marked[0] + marked[1]).Should().Be(9, "the two leads are mirror images");
            }
        }
    }

    [Fact]
    public void Handover_betweenGestures_andToNothing_isClean()
    {
        var engine = new MotionEngine();
        var gestures = PathPresets.Waves.Select(w => Profile(w.Settings)).ToArray();

        foreach (var profile in gestures)
        {
            for (int i = 0; i < 30; i++) Tick(engine, profile, 0.1f);
            engine.PathDiagnostics.Should().NotBeNull();
        }

        var after = Tick(engine, new MotionProfile { Name = "none" });
        engine.PathDiagnostics.Should().BeNull();
        after[Bar.Id].SegmentColors.Should().BeNull("a profile with no path leaves the bar to Stage again");
        after[Fx("WL").Id].Dimmer.Should().Be(Composed);
    }

    [Fact]
    public void ThroughTheDirector_aGestureHandsOver_toAnotherProfile_andBack()
    {
        var director = new ShowDirector(Rig, seed: 5);
        var t0 = new DateTimeOffset(2026, 11, 2, 20, 0, 0, TimeSpan.Zero);
        long ms = 0;
        RigIntent Step() => director.Tick(new ShowContext { Now = t0.AddMilliseconds(ms += 33) });

        var motion = new MotionProfile { Name = "m", PathChoreography = PathPresets.CallResponseSequential.Settings with { Path = PathPresets.ExtendedCurtain } };
        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = motion });
        for (int i = 0; i < 300; i++) Step();
        director.BuildStatus().Path!.Gesture.Should().Be(PathGesture.CallResponse);

        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = MotionProfiles.AllOff });
        for (int i = 0; i < 10; i++) Step();
        director.BuildStatus().Path.Should().BeNull();

        director.SetProfileOverrides(new ProfileOverrides { Stage = StageProfiles.CurtainField, Motion = motion with { PathChoreography = PathPresets.Converge.Settings } });
        for (int i = 0; i < 10; i++) Step();
        director.BuildStatus().Path!.Gesture.Should().Be(PathGesture.Converge);
    }

    [Fact]
    public void TheM1WaveAndItsGolden_areUnchanged_byTheGestureDefaults()
    {
        // A wave authored before gestures existed reads as Wave, unaligned, with the same defaults - and plays exactly as before.
        var old = new PathChoreographySettings();
        (old.Gesture, old.BarAligned, old.ResponseDelay).Should().Be((PathGesture.Wave, false, 1));
        old.Path.Should().BeSameAs(PathPresets.ExtendedCurtain, "the default route is still M1's ten-node path");
        MotionProfiles.CurtainWaveForward.PathChoreography!.Path.Should().BeSameAs(PathPresets.ExtendedCurtain);
    }
}
