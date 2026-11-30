namespace Aurora.Show.Tests;

/// <summary>
/// M7 — spatial choreography over any ordered subset of the six washes. The patterns are pure functions of
/// position, so they are pinned directly; the engine tests then cover the named presets, arbitrary subsets
/// and orders, Stage's participation and limits, colour distribution, the shared clock and suppression.
/// </summary>
public sealed class WashChoreographyTests
{
    // ── The patterns, directly ─────────────────────────────────────────────

    private static int[] Lit(WashFrame f) => f.Factor.Select((v, i) => (v, i)).Where(t => t.v > 0f).Select(t => t.i).ToArray();

    private static WashFrame F(WashPattern p, int n, long step, int size = 1, int levels = 3, ProgressionMode d = ProgressionMode.Forward) =>
        WashPatterns.Frame(p, n, step, size, levels, d);

    [Fact]
    public void Chase_runsARunnerAlongTheOrder_andWraps()
    {
        for (int step = 0; step < 8; step++)
            Lit(F(WashPattern.Chase, 6, step)).Should().Equal(new[] { step % 6 });

        Lit(F(WashPattern.Chase, 6, 0, size: 2)).Should().Equal(new[] { 0, 1 });
        Lit(F(WashPattern.Chase, 6, 5, size: 2)).Should().Equal(new[] { 0, 5 }, "the runner wraps round the end of the order");
        Lit(F(WashPattern.Chase, 6, 1, size: 99)).Should().Equal(Enumerable.Range(0, 6), "a runner longer than the order lights all of it");
    }

    [Fact]
    public void Direction_reversesOrGoesBackAndForth()
    {
        Enumerable.Range(0, 6).Select(s => Lit(F(WashPattern.Chase, 4, s, d: ProgressionMode.Reverse))[0])
            .Should().Equal(0, 3, 2, 1, 0, 3);

        Enumerable.Range(0, 8).Select(s => Lit(F(WashPattern.Chase, 4, s, d: ProgressionMode.PingPong))[0])
            .Should().Equal(0, 1, 2, 3, 2, 1, 0, 1);
    }

    [Fact]
    public void PairExchange_litsOnePairAtATime_readingTheOrderAsPairs()
    {
        Lit(F(WashPattern.PairExchange, 6, 0)).Should().Equal(new[] { 0, 1 });
        Lit(F(WashPattern.PairExchange, 6, 1)).Should().Equal(new[] { 2, 3 });
        Lit(F(WashPattern.PairExchange, 6, 2)).Should().Equal(new[] { 4, 5 });
        Lit(F(WashPattern.PairExchange, 6, 3)).Should().Equal(new[] { 0, 1 }, "and round again");

        Lit(F(WashPattern.PairExchange, 5, 2)).Should().Equal(new[] { 4 }, "an odd one out is a pair of one");
    }

    [Fact]
    public void Ripple_expandsFromTheMiddleOfTheOrder()
    {
        Lit(F(WashPattern.Ripple, 6, 0)).Should().Equal(new[] { 2, 3 });
        Lit(F(WashPattern.Ripple, 6, 1)).Should().Equal(new[] { 1, 4 });
        Lit(F(WashPattern.Ripple, 6, 2)).Should().Equal(new[] { 0, 5 });

        Lit(F(WashPattern.Ripple, 5, 0)).Should().Equal(new[] { 2 });
        Lit(F(WashPattern.Ripple, 5, 1)).Should().Equal(new[] { 1, 3 });
        Lit(F(WashPattern.Ripple, 5, 2)).Should().Equal(new[] { 0, 4 });

        Lit(F(WashPattern.Ripple, 6, 1, d: ProgressionMode.Reverse)).Should().Equal(new[] { 0, 5 }, "reversed, the ring closes in from the ends");
    }

    [Fact]
    public void BuildRelease_fillsThenEmpties_endingInDarkness()
    {
        Enumerable.Range(0, 12).Select(s => Lit(F(WashPattern.BuildRelease, 6, s)).Length)
            .Should().Equal(1, 2, 3, 4, 5, 6, 5, 4, 3, 2, 1, 0);

        Enumerable.Range(0, 6).Select(s => Lit(F(WashPattern.BuildRelease, 6, s, size: 2)).Length)
            .Should().Equal(2, 4, 6, 4, 2, 0);

        Lit(F(WashPattern.BuildRelease, 6, 7)).Should().Equal(new[] { 2, 3, 4, 5 }, "the earliest come in, so the earliest go out");
    }

    [Fact]
    public void AlternatingGroups_takeTurnsInBlocks()
    {
        Lit(F(WashPattern.AlternatingGroups, 6, 0)).Should().Equal(new[] { 0, 2, 4 });
        Lit(F(WashPattern.AlternatingGroups, 6, 1)).Should().Equal(new[] { 1, 3, 5 });
        Lit(F(WashPattern.AlternatingGroups, 6, 0, size: 3)).Should().Equal(new[] { 0, 1, 2 }, "blocks of three: the first half…");
        Lit(F(WashPattern.AlternatingGroups, 6, 1, size: 3)).Should().Equal(new[] { 3, 4, 5 }, "…then the second");
    }

    [Fact]
    public void IntensityWave_stepsDownThroughItsLevels()
    {
        var f = F(WashPattern.IntensityWave, 6, 3, size: 4, levels: 4);

        f.Factor[3].Should().BeApproximately(1f, 1e-5f);          // the head
        f.Factor[2].Should().BeApproximately(2f / 3f, 1e-5f);
        f.Factor[1].Should().BeApproximately(2f / 3f, 1e-5f);
        f.Factor[0].Should().BeApproximately(1f / 3f, 1e-5f);
        f.Factor[4].Should().Be(0f);
        f.Factor.Where(v => v > 0f).Distinct().Count().Should().BeGreaterThan(2, "more than on/off");
        f.Lead.Should().Be(3);
    }

    [Fact]
    public void IntensityWave_withTwoLevelsIsBinary()
    {
        var f = F(WashPattern.IntensityWave, 6, 2, size: 3, levels: 2);

        f.Factor.Distinct().Should().BeEquivalentTo(new[] { 0f, 1f });
    }

    [Theory]
    [InlineData(0f, 3, 0f)]
    [InlineData(0.24f, 3, 0f)]
    [InlineData(0.26f, 3, 0.5f)]
    [InlineData(0.8f, 3, 1f)]
    [InlineData(0.5f, 2, 1f)]
    [InlineData(0.49f, 2, 0f)]
    [InlineData(2f, 5, 1f)]
    public void Quantize_snapsToEvenlySpacedLevels(float heat, int levels, float expected) =>
        WashPatterns.Quantize(heat, levels).Should().BeApproximately(expected, 1e-5f);

    [Fact]
    public void Patterns_haveNothingToDoWithZeroOrOneFixtures()
    {
        foreach (var pattern in Enum.GetValues<WashPattern>())
        {
            F(pattern, 0, 3).Factor.Should().BeEmpty(pattern.ToString());
            F(pattern, 1, 0).Factor.Should().HaveCount(1);
        }
        Lit(F(WashPattern.Chase, 1, 5)).Should().Equal(new[] { 0 });
    }

    [Fact]
    public void EveryPattern_atEveryStep_staysInRange_forAnySize()
    {
        foreach (var pattern in Enum.GetValues<WashPattern>())
            foreach (var direction in Enum.GetValues<ProgressionMode>())
                for (int n = 1; n <= 6; n++)
                    for (int size = -1; size <= 8; size++)
                        for (long step = 0; step < 30; step++)
                        {
                            var f = F(pattern, n, step, size, levels: 5, d: direction);
                            f.Factor.Should().HaveCount(n).And.OnlyContain(v => v >= 0f && v <= 1f);
                            f.Lead.Should().BeInRange(0, n - 1);
                        }
    }

    // ── Presets ────────────────────────────────────────────────────────────

    [Fact]
    public void Presets_areTheDocumentedOrders()
    {
        WashPresets.FloorBackdropPair.Fixtures.Should().Equal("WL", "WR");
        WashPresets.TBarWashes.Fixtures.Should().Equal("L1", "L2", "R1", "R2");
        WashPresets.LeftThree.Fixtures.Should().Equal("WL", "L1", "L2");
        WashPresets.RightThree.Fixtures.Should().Equal("R1", "R2", "WR");
        WashPresets.InnerPair.Fixtures.Should().Equal("L2", "R1");
        WashPresets.OuterPair.Fixtures.Should().Equal("L1", "R2");
        WashPresets.AllSix.Fixtures.Should().Equal("WL", "L1", "L2", "R1", "R2", "WR");
        WashPresets.All.Should().HaveCount(7);
    }

    // ── Through the engine ─────────────────────────────────────────────────

    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly string[] AllSixNames = ["WL", "WR", "L1", "L2", "R1", "R2"];

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    private static Guid Id(string name) => Rig.Fixtures.First(f => f.Name == name).Id;

    private static Dictionary<Guid, FixtureIntent> Lit(float level, params string[] names) =>
        Rig.Fixtures.ToDictionary(
            f => f.Id,
            f => names.Contains(f.Name)
                ? new FixtureIntent { IsActive = true, Dimmer = level, Color = new RgbColor(0.5f, 0.5f, 0.5f) }
                : new FixtureIntent { IsActive = false });

    private static StageProfile Stage(float min = 0.2f) => new()
    {
        Name     = "s",
        Fixtures = AllSixNames.ToDictionary(n => n, _ => new StageFixtureRules { Enabled = true, MinIntensity = min, MaxIntensity = 0.8f }),
    };

    private static WashChoreographySettings Timer(WashChoreographySettings s) =>
        s with { Timing = MotionTimingMode.Timer, StepSeconds = 1f };

    private static MotionProfile Profile(WashChoreographySettings s) => new() { Name = "w", WashChoreography = s };

    private static Dictionary<Guid, FixtureIntent> Tick(
        MotionEngine engine, WashChoreographySettings s, float dt, float level = 0.5f, string[]? lit = null,
        AudioSnapshot? audio = null, StageProfile? stage = null)
    {
        var intents = Lit(level, lit ?? AllSixNames);
        engine.Evolve(Profile(s), audio, dt, intents, Rig, Palette, stage ?? Stage());
        return intents;
    }

    private static string[] Names(Dictionary<Guid, FixtureIntent> intents, params string[] among) =>
        among.Where(n => intents[Id(n)].IsActive).ToArray();

    /// <summary>Runs one tick at step 0 (dt too short to step), then <paramref name="steps"/> one-second steps.</summary>
    private static List<Dictionary<Guid, FixtureIntent>> Steps(WashChoreographySettings s, int steps, string[]? lit = null, float level = 0.5f, StageProfile? stage = null)
    {
        var engine = new MotionEngine();
        var frames = new List<Dictionary<Guid, FixtureIntent>> { Tick(engine, Timer(s), 0.01f, level, lit, null, stage) };
        for (int i = 0; i < steps; i++) frames.Add(Tick(engine, Timer(s), 1f, level, lit, null, stage));
        return frames;
    }

    [Fact]
    public void EveryNamedPreset_runsAChaseOverItsOwnOrder_andLeavesTheOtherWashesAlone()
    {
        foreach (var preset in WashPresets.All)
        {
            var frames = Steps(new WashChoreographySettings { Fixtures = preset.Fixtures }, preset.Fixtures.Count);

            for (int step = 0; step < preset.Fixtures.Count; step++)
            {
                Names(frames[step], preset.Fixtures.ToArray()).Should().Equal(new[] { preset.Fixtures[step] },
                    $"{preset.Name}, step {step}: the runner is at position {step} of the preset's order");

                foreach (var other in AllSixNames.Except(preset.Fixtures))
                {
                    frames[step][Id(other)].IsActive.Should().BeTrue($"{preset.Name}: {other} is not in the preset and keeps what Stage gave it");
                    frames[step][Id(other)].Dimmer.Should().Be(0.5f);
                }
            }
        }
    }

    [Fact]
    public void ACustomSubsetInACustomOrder_isFollowedExactly()
    {
        var frames = Steps(new WashChoreographySettings { Fixtures = ["R2", "WL", "L1"] }, 3);

        string[] three = ["R2", "WL", "L1"];
        Names(frames[0], three).Should().Equal("R2");
        Names(frames[1], three).Should().Equal("WL");
        Names(frames[2], three).Should().Equal("L1");
        Names(frames[3], three).Should().Equal(new[] { "R2" }, "and round again");
    }

    [Fact]
    public void UnknownRepeatedAndNonWashNames_areIgnored()
    {
        var frames = Steps(new WashChoreographySettings { Fixtures = ["Bogus", "WL", "Spider L", "WL", "WR"] }, 2);

        string[] pair = ["WL", "WR"];
        Names(frames[0], pair).Should().Equal("WL");
        Names(frames[1], pair).Should().Equal("WR");
        frames[0][Id("Spider L")].IsActive.Should().BeFalse("a Spider is not a wash and is never touched");
    }

    [Fact]
    public void AnEmptyList_doesNothing()
    {
        var frames = Steps(new WashChoreographySettings { Fixtures = [] }, 3);

        foreach (var frame in frames)
            foreach (var name in AllSixNames)
            {
                frame[Id(name)].IsActive.Should().BeTrue(name);
                frame[Id(name)].Dimmer.Should().Be(0.5f);
            }
    }

    [Fact]
    public void PairExchange_isTheRequirementsWorkedExample()
    {
        // WL/WR → L1/R2 → L2/R1, the rest dark between steps.
        var frames = Steps(new WashChoreographySettings { Pattern = WashPattern.PairExchange, Fixtures = ["WL", "WR", "L1", "R2", "L2", "R1"] }, 3);

        Names(frames[0], AllSixNames).Should().BeEquivalentTo("WL", "WR");
        Names(frames[1], AllSixNames).Should().BeEquivalentTo("L1", "R2");
        Names(frames[2], AllSixNames).Should().BeEquivalentTo("L2", "R1");
        Names(frames[3], AllSixNames).Should().BeEquivalentTo("WL", "WR");
    }

    [Fact]
    public void EachFamily_playsThroughTheEngine()
    {
        string[] order = ["WL", "L1", "L2", "R1", "R2", "WR"];

        Names(Steps(new WashChoreographySettings { Pattern = WashPattern.Ripple, Fixtures = order }, 0)[0], order)
            .Should().BeEquivalentTo("L2", "R1");
        Names(Steps(new WashChoreographySettings { Pattern = WashPattern.AlternatingGroups, Fixtures = order, Size = 3 }, 1)[1], order)
            .Should().BeEquivalentTo("R1", "R2", "WR");
        Steps(new WashChoreographySettings { Pattern = WashPattern.BuildRelease, Fixtures = order }, 5)
            .Select(f => Names(f, order).Length).Should().Equal(1, 2, 3, 4, 5, 6);
        Names(Steps(new WashChoreographySettings { Pattern = WashPattern.IntensityWave, Fixtures = order, Size = 3 }, 0)[0], order)
            .Should().BeEquivalentTo("WL", "WR", "R2");   // the head and its two-wash tail, which wraps behind it
    }

    [Fact]
    public void BuildRelease_endsInCompleteDarkness_byChoice()
    {
        var frames = Steps(new WashChoreographySettings { Pattern = WashPattern.BuildRelease, Fixtures = ["WL", "WR", "L1"] }, 5);

        Names(frames[5], ["WL", "WR", "L1"]).Should().BeEmpty("a pattern may take every participant dark at once");
        foreach (var name in new[] { "WL", "WR", "L1" })
            frames[5][Id(name)].Dimmer.Should().Be(0f);
    }

    // ── Binary and multilevel intensity ────────────────────────────────────

    [Fact]
    public void Binary_litWashesKeepExactlyTheLevelStageComposed()
    {
        foreach (var frame in Steps(new WashChoreographySettings { Fixtures = AllSixNames, Size = 2 }, 6, level: 0.5f))
            foreach (var name in AllSixNames.Where(n => frame[Id(n)].IsActive))
                frame[Id(name)].Dimmer.Should().Be(0.5f);
    }

    [Fact]
    public void Multilevel_tailsSitBetweenStagesFloorAndTheComposedLevel()
    {
        // Stage Min 0.2, composed level 0.8; 4 levels, width 4: factors 1, 2/3, 2/3, 1/3.
        var frame = Steps(new WashChoreographySettings { Pattern = WashPattern.IntensityWave, Fixtures = AllSixNames, Size = 4, Levels = 4 }, 3, level: 0.8f)[3];
        // Step 3 on the order WL, WR, L1, L2, R1, R2 puts the head on L2.
        frame[Id("L2")].Dimmer.Should().BeApproximately(0.8f, 1e-5f, "the head is exactly the composed level");
        frame[Id("L1")].Dimmer.Should().BeApproximately(0.2f + (2f / 3f) * 0.6f, 1e-4f);
        frame[Id("WR")].Dimmer.Should().BeApproximately(0.2f + (2f / 3f) * 0.6f, 1e-4f);
        frame[Id("WL")].Dimmer.Should().BeApproximately(0.2f + (1f / 3f) * 0.6f, 1e-4f);

        foreach (var name in AllSixNames.Where(n => frame[Id(n)].IsActive))
            frame[Id(name)].Dimmer.Should().BeInRange(0.2f - 1e-4f, 0.8f + 1e-4f, "lit means within Stage's floor and the composed level");
        Names(frame, AllSixNames).Should().NotContain("R1").And.NotContain("R2", "the wave has not reached them");
    }

    [Fact]
    public void NoPattern_everRaisesALevel_orLightsABelowFloorWash()
    {
        foreach (var pattern in Enum.GetValues<WashPattern>())
            foreach (var frame in Steps(new WashChoreographySettings { Pattern = pattern, Fixtures = AllSixNames, Size = 3, Levels = 5 }, 14, level: 0.6f))
                foreach (var name in AllSixNames.Where(n => frame[Id(n)].IsActive))
                    frame[Id(name)].Dimmer.Should().BeInRange(0.2f - 1e-4f, 0.6f + 1e-6f, pattern.ToString());
    }

    // ── Stage's participation and limits ───────────────────────────────────

    [Fact]
    public void AListedWashStageLeftOff_isNeverActivated_andThePatternRunsOverTheRest()
    {
        // Stage lit only WL and WR; the list names all six.
        var frames = Steps(new WashChoreographySettings { Fixtures = AllSixNames }, 3, lit: ["WL", "WR"]);

        foreach (var frame in frames)
            foreach (var off in new[] { "L1", "L2", "R1", "R2" })
            {
                frame[Id(off)].IsActive.Should().BeFalse($"{off} was disabled by Stage");
                frame[Id(off)].Dimmer.Should().Be(0f);
            }

        Names(frames[0], ["WL", "WR"]).Should().Equal("WL");
        Names(frames[1], ["WL", "WR"]).Should().Equal("WR");
        Names(frames[2], ["WL", "WR"]).Should().Equal(new[] { "WL" }, "the runner moves over the two participants");
    }

    [Fact]
    public void FewerParticipants_neverRaiseAnyonesLevel()
    {
        var frames = Steps(new WashChoreographySettings { Fixtures = AllSixNames, Size = 2 }, 4, lit: ["L1", "R2"], level: 0.4f);

        foreach (var frame in frames)
            foreach (var name in new[] { "L1", "R2" }.Where(n => frame[Id(n)].IsActive))
                frame[Id(name)].Dimmer.Should().Be(0.4f, "two washes sharing the work do not each get brighter");
    }

    // ── Colour movement ────────────────────────────────────────────────────

    private static readonly RgbColor Red = new(1f, 0f, 0f), Blue = new(0f, 0f, 1f), Green = new(0f, 1f, 0f);

    private static RgbColor[] Colours(Dictionary<Guid, FixtureIntent> frame, string[] order) => order.Select(n => frame[Id(n)].Color).ToArray();

    // Size 6 keeps every wash lit, so the colour arrangement is visible on all of them.
    private static WashChoreographySettings AllLit(WashColorMode mode, ProgressionMode d = ProgressionMode.Forward) =>
        new() { Fixtures = AllSixNames, Size = 6, Colors = mode, Direction = d };

    [Fact]
    public void Colors_spreadDealsPrimarySecondaryAccentAlongTheOrder()
    {
        var frame = Steps(AllLit(WashColorMode.Spread), 0)[0];

        Colours(frame, AllSixNames).Should().Equal(Red, Blue, Green, Red, Blue, Green);
    }

    [Fact]
    public void Colors_travellingMovesTheThreeColoursOnePlaceEachStep()
    {
        var frames = Steps(AllLit(WashColorMode.Traveling), 3);

        Colours(frames[0], AllSixNames).Should().Equal(Red, Blue, Green, Red, Blue, Green);
        Colours(frames[1], AllSixNames).Should().Equal(Blue, Green, Red, Blue, Green, Red);
        Colours(frames[2], AllSixNames).Should().Equal(Green, Red, Blue, Green, Red, Blue);
        Colours(frames[3], AllSixNames).Should().Equal(new[] { Red, Blue, Green, Red, Blue, Green }, "back to the start after three");
    }

    [Fact]
    public void Colors_travellingReverseTravelsTheOtherWay()
    {
        var frames = Steps(AllLit(WashColorMode.Traveling, ProgressionMode.Reverse), 1);

        Colours(frames[1], AllSixNames).Should().Equal(Green, Red, Blue, Green, Red, Blue);
    }

    [Fact]
    public void Colors_dualGivesTheLeadPrimaryAndTheRestSecondary()
    {
        var frame = Steps(AllLit(WashColorMode.Dual), 0)[0];

        Colours(frame, AllSixNames).Should().Equal(Red, Blue, Blue, Blue, Blue, Blue);
    }

    [Fact]
    public void Motion_neverInventsAHue_everyColourIsOneOfTheThreePaletteColours()
    {
        var allowed = new[] { Red, Blue, Green };

        foreach (var mode in Enum.GetValues<WashColorMode>())
            foreach (var pattern in Enum.GetValues<WashPattern>())
                foreach (var frame in Steps(new WashChoreographySettings { Pattern = pattern, Fixtures = AllSixNames, Size = 3, Colors = mode }, 12))
                    foreach (var name in AllSixNames.Where(n => frame[Id(n)].IsActive))
                        allowed.Should().Contain(frame[Id(name)].Color, $"{mode}/{pattern}");
    }

    // ── The shared clock ───────────────────────────────────────────────────

    private static AudioSnapshot Locked(float phase, int bar = 0) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = 120f },
            Beat        = new BeatState { Phase = phase, BarIndex = bar },
        },
    };

    private static string[] Order = ["WL", "WR", "L1"];

    private static string Runner(Dictionary<Guid, FixtureIntent> frame) => Names(frame, Order).Single();

    [Fact]
    public void BeatStepping_followsTheBeat()
    {
        var engine = new MotionEngine();
        var s = new WashChoreographySettings { Fixtures = Order, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One };

        Runner(Tick(engine, s, 0.05f, audio: Locked(0.9f))).Should().Be("WL");
        Runner(Tick(engine, s, 0.05f, audio: Locked(0.95f))).Should().Be("WL", "no beat yet");
        Runner(Tick(engine, s, 0.05f, audio: Locked(0.05f))).Should().Be("WR", "the wrap is the beat");
        Runner(Tick(engine, s, 0.05f, audio: Locked(0.5f))).Should().Be("WR");
        Runner(Tick(engine, s, 0.05f, audio: Locked(0.05f))).Should().Be("L1");
    }

    [Fact]
    public void BarStepping_followsTheBar()
    {
        var engine = new MotionEngine();
        var s = new WashChoreographySettings { Fixtures = Order, Timing = MotionTimingMode.BarSync, StepBars = 1 };

        Runner(Tick(engine, s, 0.05f, audio: Locked(0.5f, bar: 7))).Should().Be("WL");
        Runner(Tick(engine, s, 0.05f, audio: Locked(0.6f, bar: 7))).Should().Be("WL");
        Runner(Tick(engine, s, 0.05f, audio: Locked(0.5f, bar: 8))).Should().Be("WR");
    }

    [Fact]
    public void WithoutAMusicLock_beatSteppingFallsBackToATimer()
    {
        var engine = new MotionEngine();
        var s = new WashChoreographySettings { Fixtures = Order, Timing = MotionTimingMode.Beat, StepBeats = ChaseStepBeats.One };

        Enumerable.Range(0, 4).Select(_ => Runner(Tick(engine, s, 0.25f))).Should().Equal("WL", "WR", "WR", "L1");
    }

    [Fact]
    public void SecondsStepping_ignoresTheMusic()
    {
        var engine = new MotionEngine();
        var s = new WashChoreographySettings { Fixtures = Order, Timing = MotionTimingMode.Timer, StepSeconds = 1f };

        Runner(Tick(engine, s, 0.5f, audio: Locked(0.9f))).Should().Be("WL");
        Runner(Tick(engine, s, 0.5f, audio: Locked(0.05f))).Should().Be("WR", "1 s has passed, whatever the beat did");
    }

    // ── Suppression semantics ──────────────────────────────────────────────

    [Fact]
    public void ADarkenedWash_isSwitchedOffOutright_likeAnyMotionSuppression()
    {
        var frame = Steps(new WashChoreographySettings { Fixtures = Order }, 0)[0];

        frame[Id("WR")].IsActive.Should().BeFalse();
        frame[Id("WR")].Dimmer.Should().Be(0f);
        frame[Id("L1")].IsActive.Should().BeFalse();
    }

    [Fact]
    public void ModulationComposesAfterwards_andNeverRelightsADarkenedWash()
    {
        var profile = new MotionProfile
        {
            Name              = "both",
            WashChoreography  = Timer(new WashChoreographySettings { Fixtures = AllSixNames }),
            Modulation        = [new IntensityModulation { Kind = ModulationKind.Oscillate, Depth = 1f, Timing = MotionTimingMode.Timer, CycleSeconds = 4f }],
        };
        var intents = Lit(0.5f, AllSixNames);

        new MotionEngine().Evolve(profile, null, 1f, intents, Rig, Palette, Stage());

        Names(intents, AllSixNames).Should().HaveCount(1, "only the runner is lit; the oscillation does not bring the others back");
    }

    // ── Authoring output and engine ownership ──────────────────────────────

    [Fact]
    public void ProfileSource_emitsAWashChoreography_withItsOrder()
    {
        var profile = Profile(new WashChoreographySettings
        {
            Pattern = WashPattern.PairExchange, Fixtures = ["WL", "WR", "L1", "R2"], Direction = ProgressionMode.PingPong,
            Colors = WashColorMode.Traveling, Timing = MotionTimingMode.BarSync,
        });

        string emitted   = ProfileSource.Emit(profile);
        string collapsed = string.Join(' ', emitted.Split('\n', '\r').Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));

        collapsed.Should().Contain("WashChoreography = new WashChoreographySettings")
                 .And.Contain("Pattern = WashPattern.PairExchange")
                 .And.Contain("Fixtures = [\"WL\", \"WR\", \"L1\", \"R2\"]")
                 .And.Contain("Direction = ProgressionMode.PingPong")
                 .And.Contain("Colors = WashColorMode.Traveling");
        emitted.Should().Contain("Pair exchange across 4 wash(es)");
    }

    [Theory]
    [InlineData("StageEngine.cs")]
    [InlineData("TransitionEngine.cs")]
    [InlineData("ColorEngine.cs")]
    public void NoOtherEngine_knowsTheWashChoreography(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "Aurora.Show", "Engines", file));

        text.Should().NotContain("WashChoreography").And.NotContain("WashPatterns");
    }

    [Fact]
    public void ThePatterns_knowNoFixtureNames()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "Aurora.Show", "Engines", "WashPatterns.cs"));

        foreach (var name in new[] { "\"WL\"", "\"WR\"", "\"L1\"", "\"L2\"", "\"R1\"", "\"R2\"", "TBar", "Backdrop" })
            text.Should().NotContain(name, "a pattern sees positions along the authored order, nothing else");
    }

    [Fact]
    public void WashChoreography_isAuthoredOnlyOverTheSixWashes()
    {
        var vibes = SunsetVibes.All.Concat(MoonlightVibes.All).Concat(StarboundVibes.All).Concat(AfterglowVibes.All);

        vibes.Where(v => v.Motion.WashChoreography != null).Should().OnlyContain(v => v.Motion.WashChoreography!.Fixtures.All(f => new[] { "WL", "WR", "L1", "L2", "R1", "R2" }.Contains(f)));
    }
}
