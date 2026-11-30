namespace Aurora.Show.Tests;

/// <summary>
/// M4 — the shared beat-stepping primitive (<see cref="MusicalClock"/> + <see cref="StepCounter"/>),
/// and that the wash chase and Spider lens animation still step exactly as they did before they
/// were moved onto it.
/// </summary>
public sealed class MusicalSteppingTests
{
    private static AudioSnapshot Locked(float phase, int bar = 0, float bpm = 120f) => new()
    {
        Rhythm = new RhythmState
        {
            Reliability = RhythmReliability.Stable,
            Bpm         = new BpmState { Bpm = bpm },
            Beat        = new BeatState { Phase = phase, BarIndex = bar },
        },
    };

    private static readonly AudioSnapshot Unlocked = new();

    // ── MusicalClock ───────────────────────────────────────────────────────

    [Fact]
    public void Clock_firesOnPhaseWrap_notOnTheFirstLockedFrame()
    {
        var clock = new MusicalClock();

        clock.Update(Locked(0.9f), 0.01f);
        clock.BeatFired.Should().BeFalse("there is no previous phase to have wrapped from");

        clock.Update(Locked(0.95f), 0.01f);
        clock.BeatFired.Should().BeFalse();

        clock.Update(Locked(0.05f), 0.01f);
        clock.BeatFired.Should().BeTrue("phase fell from 0.95 to 0.05");

        clock.Update(Locked(0.10f), 0.01f);
        clock.BeatFired.Should().BeFalse("the wrap is a single-tick event");
    }

    [Fact]
    public void Clock_neverFiresWhileUnlocked_andDoesNotReadReentryAsAWrap()
    {
        var clock = new MusicalClock();
        clock.Update(Locked(0.1f), 0.01f);

        clock.Update(Unlocked, 0.01f);
        clock.Locked.Should().BeFalse();
        clock.BeatFired.Should().BeFalse();

        // Lock returns at a phase lower than the one it was lost at — a naive tracker calls that a beat.
        clock.Update(Locked(0.05f), 0.01f);
        clock.BeatFired.Should().BeFalse("the first frame back has no valid previous phase");
    }

    [Fact]
    public void Clock_remembersTheLastTempo_acrossALossOfLock()
    {
        var clock = new MusicalClock();
        clock.BeatSeconds.Should().Be(0f, "no tempo has been heard yet");

        clock.Update(Locked(0.2f, bpm: 60f), 0.01f);
        clock.BeatSeconds.Should().BeApproximately(1f, 0.0001f);

        clock.Update(Unlocked, 0.01f);
        clock.BeatSeconds.Should().BeApproximately(1f, 0.0001f, "the timer fallback keeps running at the tempo the room was just playing");
    }

    // ── StepCounter: beats ─────────────────────────────────────────────────

    [Fact]
    public void Counter_stepsEveryNthBeat()
    {
        var clock   = new MusicalClock();
        var counter = new StepCounter();
        int steps   = 0;

        // Eight beats worth of sawtooth, 10 ticks per beat.
        for (int tick = 0; tick < 81; tick++)
        {
            clock.Update(Locked((tick % 10) / 10f), 0.05f);
            if (counter.Advance(clock, StepUnit.Beats, 2, MusicalClock.DefaultBeatSeconds)) steps++;
        }

        steps.Should().Be(4, "8 beats at two beats per step");
    }

    [Fact]
    public void Counter_withDifferentIntervals_shareOneBeatDetection_butStepIndependently()
    {
        var clock = new MusicalClock();
        var every1 = new StepCounter();
        var every4 = new StepCounter();
        int a = 0, b = 0;

        for (int tick = 0; tick < 81; tick++)
        {
            clock.Update(Locked((tick % 10) / 10f), 0.05f);
            if (every1.Advance(clock, StepUnit.Beats, 1, MusicalClock.DefaultBeatSeconds)) a++;
            if (every4.Advance(clock, StepUnit.Beats, 4, MusicalClock.DefaultBeatSeconds)) b++;
        }

        a.Should().Be(8);
        b.Should().Be(2);
    }

    // ── StepCounter: bars ──────────────────────────────────────────────────

    [Fact]
    public void Counter_stepsOnBarIndexAdvance_baselinedOnTheFirstLockedBar()
    {
        var clock   = new MusicalClock();
        var counter = new StepCounter();

        clock.Update(Locked(0.5f, bar: 7), 0.01f);
        counter.Advance(clock, StepUnit.Bars, 2, MusicalClock.DefaultBeatSeconds).Should().BeFalse("bar 7 is only the baseline");

        clock.Update(Locked(0.5f, bar: 8), 0.01f);
        counter.Advance(clock, StepUnit.Bars, 2, MusicalClock.DefaultBeatSeconds).Should().BeFalse("one bar of two");

        clock.Update(Locked(0.5f, bar: 9), 0.01f);
        counter.Advance(clock, StepUnit.Bars, 2, MusicalClock.DefaultBeatSeconds).Should().BeTrue("two bars have passed");

        clock.Update(Locked(0.5f, bar: 9), 0.01f);
        counter.Advance(clock, StepUnit.Bars, 2, MusicalClock.DefaultBeatSeconds).Should().BeFalse("and it counts from there");
    }

    // ── StepCounter: timer fallback and recovery ───────────────────────────

    [Fact]
    public void Counter_fallsBackToATimerAtTheDefaultTempo_whenNeverLocked()
    {
        var clock   = new MusicalClock();
        var counter = new StepCounter();
        var fired   = new List<int>();

        for (int tick = 1; tick <= 12; tick++)
        {
            clock.Update(Unlocked, 0.25f);   // exact in binary, so the accumulator hits 0.5 exactly
            if (counter.Advance(clock, StepUnit.Beats, 1, MusicalClock.DefaultBeatSeconds)) fired.Add(tick);
        }

        // 0.5 s per beat at the default 120 BPM: every second 0.25 s tick.
        fired.Should().Equal(2, 4, 6, 8, 10, 12);
    }

    [Fact]
    public void Counter_fallbackUsesTheLastHeardTempo_forBeatsAndForBars()
    {
        var clock = new MusicalClock();
        clock.Update(Locked(0.2f, bpm: 60f), 0.01f);   // 1 s per beat

        var beats = new StepCounter();
        var bars  = new StepCounter();

        clock.Update(Unlocked, 0.9f);
        beats.Advance(clock, StepUnit.Beats, 1, MusicalClock.DefaultBeatSeconds).Should().BeFalse("0.9 s < 1 s beat");
        bars.Advance(clock, StepUnit.Bars, 1, MusicalClock.DefaultBeatSeconds).Should().BeFalse();

        clock.Update(Unlocked, 0.2f);
        beats.Advance(clock, StepUnit.Beats, 1, MusicalClock.DefaultBeatSeconds).Should().BeTrue("1.1 s ≥ 1 s");
        bars.Advance(clock, StepUnit.Bars, 1, MusicalClock.DefaultBeatSeconds).Should().BeFalse("a bar is four beats: 4 s at 60 BPM");
    }

    [Fact]
    public void Counter_restartsItsCount_whenSyncReturns()
    {
        var clock   = new MusicalClock();
        var counter = new StepCounter();

        // Three of four beats counted, then the lock is lost.
        for (int tick = 0; tick < 31; tick++)
        {
            clock.Update(Locked((tick % 10) / 10f), 0.05f);
            counter.Advance(clock, StepUnit.Beats, 4, MusicalClock.DefaultBeatSeconds);
        }
        clock.Update(Unlocked, 0.01f);
        counter.Advance(clock, StepUnit.Beats, 4, MusicalClock.DefaultBeatSeconds);

        // Sync returns. The half-counted interval must not carry over: one beat after relock is NOT a step.
        int steps = 0;
        for (int tick = 0; tick < 11; tick++)
        {
            clock.Update(Locked((tick % 10) / 10f), 0.05f);
            if (counter.Advance(clock, StepUnit.Beats, 4, MusicalClock.DefaultBeatSeconds)) steps++;
        }

        steps.Should().Be(0, "the first locked step lands on a whole interval after the relock");
    }

    // ── One detection site ────────────────────────────────────────────────

    [Fact]
    public void BeatWrapDetection_existsOnlyInTheSharedClock()
    {
        string root = FindRepoRoot();

        var offenders = Directory.GetFiles(Path.Combine(root, "Aurora.Show", "Engines"), "*.cs")
            .Where(f => Path.GetFileName(f) != "MusicalStepping.cs")
            .Where(f => File.ReadAllText(f).Contains("Beat.Phase") || File.ReadAllText(f).Contains("LastBeatPhase"))
            .Select(Path.GetFileName)
            .ToList();

        offenders.Should().BeEmpty("beat-wrap detection must live in MusicalClock alone; a second copy is how the chase and lens steppers drifted apart");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Aurora.Show", "Engines")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Could not locate the repository root from the test output directory.");
    }

    // ── Existing consumers keep their behavior ─────────────────────────────

    private static readonly RigDefinition Rig = TestRigs.WithRetiredSpiderC();

    private static ColorPalette Palette => new()
    {
        Primary   = new RgbColor(1f, 0f, 0f),
        Secondary = new RgbColor(0f, 0f, 1f),
        Accent    = new RgbColor(0f, 1f, 0f),
    };

    private static Dictionary<Guid, FixtureIntent> AllActive() =>
        Rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = true, Dimmer = 0.5f });

    private static readonly string[] TBars = ["L1", "L2", "R1", "R2"];

    private static string[] LitTBars(Dictionary<Guid, FixtureIntent> intents) =>
        TBars.Where(n => intents[Rig.Fixtures.First(f => f.Name == n).Id].IsActive).ToArray();

    private static MotionProfile Chase(ChaseStepBeats beats) => new()
    {
        Name  = "chase",
        WashChoreography = new WashChoreographySettings { Fixtures = ["L1", "L2", "R1", "R2"], StepBeats = beats, Size = 1 },
    };

    [Fact]
    public void WashChase_stepsOnTheBeat_andHoldsBetweenBeats()
    {
        var engine = new MotionEngine();
        var profile = Chase(ChaseStepBeats.One);

        var first = AllActive();
        engine.Evolve(profile, Locked(0.9f), 0.05f, first, Rig, Palette);
        LitTBars(first).Should().Equal("L1");

        var held = AllActive();
        engine.Evolve(profile, Locked(0.95f), 0.05f, held, Rig, Palette);
        LitTBars(held).Should().Equal(new[] { "L1" }, "no beat yet");

        var stepped = AllActive();
        engine.Evolve(profile, Locked(0.05f), 0.05f, stepped, Rig, Palette);
        LitTBars(stepped).Should().Equal(new[] { "L2" }, "the phase wrap is a beat");
    }

    [Fact]
    public void WashChase_stepsEveryTwoBeats_whenAsked()
    {
        var engine  = new MotionEngine();
        var profile = Chase(ChaseStepBeats.Two);

        engine.Evolve(profile, Locked(0.9f), 0.05f, AllActive(), Rig, Palette);

        var oneBeat = AllActive();
        engine.Evolve(profile, Locked(0.05f), 0.05f, oneBeat, Rig, Palette);
        LitTBars(oneBeat).Should().Equal(new[] { "L1" }, "one beat of two");

        engine.Evolve(profile, Locked(0.9f), 0.05f, AllActive(), Rig, Palette);
        var twoBeats = AllActive();
        engine.Evolve(profile, Locked(0.05f), 0.05f, twoBeats, Rig, Palette);
        LitTBars(twoBeats).Should().Equal("L2");
    }

    [Fact]
    public void WashChase_fallsBackToATimer_whenThereIsNoRhythm()
    {
        var engine  = new MotionEngine();
        var profile = Chase(ChaseStepBeats.One);

        var a = AllActive();
        engine.Evolve(profile, null, 0.3f, a, Rig, Palette);
        LitTBars(a).Should().Equal("L1");

        var b = AllActive();
        engine.Evolve(profile, null, 0.3f, b, Rig, Palette);   // 0.6 s ≥ 0.5 s default beat
        LitTBars(b).Should().Equal("L2");
    }

    [Fact]
    public void WashChase_nonRunners_areSuppressed_notLeftAtTheirStageLevel()
    {
        var engine  = new MotionEngine();
        var intents = AllActive();

        engine.Evolve(Chase(ChaseStepBeats.One), null, 0.1f, intents, Rig, Palette);

        foreach (var name in new[] { "L2", "R1", "R2" })
        {
            var intent = intents[Rig.Fixtures.First(f => f.Name == name).Id];
            intent.IsActive.Should().BeFalse(name);
            intent.Dimmer.Should().Be(0f, name);
        }
    }

    private static MotionProfile LensBars(int bars) => new()
    {
        Name = "lens",
        SpiderLensAnimation = new Dictionary<string, SpiderLensAnimationSettings>
        {
            [FixtureGroup.Curtain] = new()
            {
                Pattern    = MotionPatternKind.Chase,
                RunnerSize = 1,
                Foreground = SpiderLensColorSource.FromRole(PaletteRole.Primary),
                Background = SpiderLensColorSource.Off,
                Intensity  = SpiderLensIntensityMode.OnOff,
                Timing     = MotionTimingMode.BarSync,
                StepBars   = bars,
            },
        },
    };

    private static RgbColor[] LensColors(Dictionary<Guid, FixtureIntent> intents) =>
        intents[Rig.Fixtures.First(f => f.Name == "Spider C").Id].SegmentColors!.ToArray();

    [Fact]
    public void LensAnimation_barSync_stepsOnTheBar_andFallsBackAtTheLastHeardTempo()
    {
        var engine  = new MotionEngine();
        var profile = LensBars(1);

        var start = AllActive();
        engine.Evolve(profile, Locked(0.5f, bar: 3, bpm: 240f), 0.05f, start, Rig, Palette);
        var before = LensColors(start);

        var sameBar = AllActive();
        engine.Evolve(profile, Locked(0.6f, bar: 3, bpm: 240f), 0.05f, sameBar, Rig, Palette);
        LensColors(sameBar).Should().Equal(before, "still the same bar");

        var nextBar = AllActive();
        engine.Evolve(profile, Locked(0.6f, bar: 4, bpm: 240f), 0.05f, nextBar, Rig, Palette);
        LensColors(nextBar).Should().NotEqual(before, "the bar advanced");

        // Lock lost. 240 BPM is 0.25 s a beat, 1 s a bar: a 0.6 s outage has not stepped yet, 1.2 s has.
        var heldAfter = LensColors(nextBar);
        var shortOutage = AllActive();
        engine.Evolve(profile, null, 0.6f, shortOutage, Rig, Palette);
        LensColors(shortOutage).Should().Equal(heldAfter);

        var longOutage = AllActive();
        engine.Evolve(profile, null, 0.6f, longOutage, Rig, Palette);
        LensColors(longOutage).Should().NotEqual(heldAfter, "1.2 s ≥ one bar at the last-heard 240 BPM (it used to assume 120 BPM and wait 2 s)");
    }
}
