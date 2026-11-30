namespace Aurora.Show.Tests;

/// <summary>
/// S5b — the look-scheduling policy: <see cref="TransitionEngine.SecondsToNextBlend"/> (a read-only estimate) and how the Conductor uses it: wait for a
/// natural blend that is close, ask for one controlled transition when it is far, never while a blend is under way, once per composition.
/// </summary>
public sealed class LookSchedulingTests
{
    private static VibeDefinition Plain => VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe;

    private static TransitionProfile Timer(float min, float max, float blend = 10f) => new()
    {
        Name = "t", Mode = TransitionTriggerMode.Timer, BlendDuration = blend, Timer = new TimerSettings { MinSeconds = min, MaxSeconds = max },
    };

    // ── The estimate ─────────────────────────────────────────────────────

    [Fact]
    public void Timer_estimateIsExact_countsDown_andChangesNothing()
    {
        var p = Timer(40f, 40f);
        var e = new TransitionEngine(new Random(1)); e.SetProfile(p);
        var control = new TransitionEngine(new Random(1)); control.SetProfile(p);

        e.SecondsToNextBlend(p).Should().BeApproximately(40f, 1e-4f);
        for (int i = 0; i < 100; i++)
        {
            e.SecondsToNextBlend(p);                        // asking, repeatedly, must change nothing
            e.Evaluate(p, null, 0.1f, 1f); control.Evaluate(p, null, 0.1f, 1f);
            e.IsTransitioning.Should().Be(control.IsTransitioning);
            e.BlendProgress.Should().Be(control.BlendProgress);
        }
        e.SecondsToNextBlend(p).Should().BeApproximately(30f, 1e-3f);
    }

    [Fact]
    public void Timer_estimateFollowsTheTimeScale_becauseTheEngineDoes()
    {
        var p = Timer(40f, 40f);
        var e = new TransitionEngine(new Random(1)); e.SetProfile(p);
        for (int i = 0; i < 10; i++) e.Evaluate(p, null, 1f, timeScale: 2f);    // 20 s of show time
        e.SecondsToNextBlend(p).Should().BeApproximately(20f, 1e-3f);
    }

    [Fact]
    public void WhileBlending_theNextBlendIsTheRestOfThisOnePlusAFullInterval()
    {
        var p = Timer(10f, 10f, blend: 8f);
        var e = new TransitionEngine(new Random(1)); e.SetProfile(p);
        for (int i = 0; i < 101; i++) e.Evaluate(p, null, 0.1f, 1f);           // past the 10 s timer: a blend has begun
        e.IsTransitioning.Should().BeTrue();
        e.SecondsToNextBlend(p).Should().BeApproximately(8f + 10f, 0.5f);
        for (int i = 0; i < 40; i++) e.Evaluate(p, null, 0.1f, 1f);            // 4 s into the 8 s blend
        e.SecondsToNextBlend(p).Should().BeApproximately(4f + 10f, 0.5f);
    }

    [Fact]
    public void ManualClocks_andMusicWithoutAFallback_areUnknown_andMusicWithOneIsBounded()
    {
        var manual = new TransitionProfile { Name = "m", Mode = TransitionTriggerMode.Manual, BlendDuration = 5f };
        var e = new TransitionEngine(new Random(1)); e.SetProfile(manual);
        e.SecondsToNextBlend(manual).Should().BeNull();

        var music = new TransitionProfile { Name = "mu", Mode = TransitionTriggerMode.Music, BlendDuration = 5f, Music = new MusicSettings { FallbackWindowSeconds = 0f } };
        e.SetProfile(music);
        e.SecondsToNextBlend(music).Should().BeNull();

        var withFallback = music with { Music = new MusicSettings { FallbackWindowSeconds = 60f } };
        e.SecondsToNextBlend(withFallback).Should().BeApproximately(60f, 1e-3f);
    }

    // ── The policy ───────────────────────────────────────────────────────

    private static Composition Comp(string id, StageProfile? stage = null, float dwell = 3f, IReadOnlyList<string>? successors = null, MotionProfile? motion = null) => new()
    {
        Id = id, Stage = stage, Motion = motion, Dwell = new DwellRange { MinSeconds = dwell, MaxSeconds = dwell + 0.5f },
        EntrySeconds = 1f, ExitSeconds = 1f, Weight = 1f, Successors = successors,
    };

    private static Character Chars(float naturalWait, float lookWait = 240f) => new()
    {
        Name = "sched", Executes = ConductorEngines.Motion | ConductorEngines.Stage,
        Home = Comp("home", WallAtmosphere.HomeStage),
        Compositions = [Comp("a", WallAtmosphere.OpposingStage, successors: ["home"], motion: WallAtmosphere.OpposingBreath)],
        Preferences = new ConductorPreferences { RestMinSeconds = 1f, RestMaxSeconds = 1f, HistoryDepth = 1, RecencyPenalty = 0f, MaxAwayCompositions = 0, NaturalWaitSeconds = naturalWait, LookWaitSeconds = lookWait },
    };

    private static LookObservation Obs(StageProfile current, StageProfile? next, bool blending, float? estimate) =>
        new(Plain.Color, Plain.Color, false, current, next, blending, ColorSecondsToBlend: null, StageSecondsToBlend: estimate);

    /// <summary>A Conductor with Home established, then moved to just after composition "a" is planned, with the Stage layer reporting what the caller says.</summary>
    private static Conductor ReachPlanned(Character ch, float? estimate, bool blending = false, bool generated = true)
    {
        var c = new Conductor(ch, Plain, new Random(1));
        var home = WallAtmosphere.HomeStage; var opp = WallAtmosphere.OpposingStage;

        for (int i = 0; i < 4000 && c.Diagnose().State != ConductorState.Develop; i++) { c.Observe(Obs(home, home, false, 100f)); c.Advance(0.05f, null); }
        c.RequestNext().Should().BeTrue();
        for (int i = 0; i < 4000 && !(c.Diagnose().State == ConductorState.Rest && c.Diagnose().ActiveComposition == "a"); i++) { c.Observe(Obs(home, home, false, 100f)); c.Advance(0.05f, null); }
        c.Diagnose().ActiveComposition.Should().Be("a");
        c.Observe(Obs(home, generated ? opp : home, blending, estimate));
        c.Advance(0.05f, null);
        return c;
    }

    [Fact]
    public void ANearNaturalBlend_isWaitedFor_noRequest()
    {
        var c = ReachPlanned(Chars(naturalWait: 30f), estimate: 12f);
        c.TakeLookRequest().Should().Be(ConductorEngines.None);
        c.Diagnose().LookRequested.Should().BeFalse();
        c.Diagnose().LookEstimateSeconds.Should().BeApproximately(12f, 1e-4f);
    }

    [Fact]
    public void ADistantNaturalBlend_isReplacedByOneControlledTransition_onceOnly()
    {
        var c = ReachPlanned(Chars(naturalWait: 30f), estimate: 85f);
        c.TakeLookRequest().Should().Be(ConductorEngines.Stage);
        c.Diagnose().LookRequested.Should().BeTrue();
        c.Diagnose().LookInterventions.Should().Be(1);
        for (int i = 0; i < 200; i++) { c.Advance(0.05f, null); c.TakeLookRequest().Should().Be(ConductorEngines.None, "once per composition"); }
        c.Diagnose().LookInterventions.Should().Be(1);
    }

    [Fact]
    public void ABlendUnderWay_isNeverInterrupted()
    {
        ReachPlanned(Chars(naturalWait: 30f), estimate: 85f, blending: true).TakeLookRequest().Should().Be(ConductorEngines.None);
    }

    [Fact]
    public void ALookNotYetGenerated_isNotRequested_theLayerHasNothingToBlendTo()
    {
        ReachPlanned(Chars(naturalWait: 30f), estimate: 85f, generated: false).TakeLookRequest().Should().Be(ConductorEngines.None);
    }

    [Fact]
    public void AnUnknownEstimate_waits_boundedByTheLastResort()
    {
        var c = ReachPlanned(Chars(naturalWait: 30f, lookWait: 20f), estimate: null);
        c.TakeLookRequest().Should().Be(ConductorEngines.None);
        var got = ConductorEngines.None;
        for (int i = 0; i < 2000 && got == ConductorEngines.None; i++)
        {
            c.Observe(Obs(WallAtmosphere.HomeStage, WallAtmosphere.OpposingStage, false, null));
            c.Advance(0.05f, null); got = c.TakeLookRequest();
        }
        got.Should().Be(ConductorEngines.Stage, "after LookWaitSeconds the gesture still gets its look");
    }

    [Fact]
    public void NaturalWaitOf3600_reproducesNaturalOnlyPacing()
    {
        ReachPlanned(Chars(naturalWait: 3600f), estimate: 500f).TakeLookRequest().Should().Be(ConductorEngines.None);
    }

    [Fact]
    public void NaturalWaitIsValidated()
    {
        var ch = Chars(30f);
        CharacterValidator.Validate(ch, Plain).Should().BeEmpty();
        CharacterValidator.Validate(ch with { Preferences = ch.Preferences with { NaturalWaitSeconds = -1f } }, Plain).Should().Contain(e => e.Contains("NaturalWaitSeconds"));
        CharacterValidator.Validate(ch with { Preferences = ch.Preferences with { NaturalWaitSeconds = 5000f } }, Plain).Should().Contain(e => e.Contains("NaturalWaitSeconds"));
    }
}
