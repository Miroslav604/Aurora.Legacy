namespace Aurora.Show.Tests;

/// <summary>
/// S5a — the Conductor when a composition changes Stage or Color. These drive a <see cref="Conductor"/> directly against a scripted stand-in for the Show's
/// look layers, so each step of bringing a composition in (selected, planned, looks generated, looks becoming active, motion entering, established) is
/// observable and the lags are controlled: a gesture must never be visible before the look it depends on is on stage.
/// </summary>
public sealed class ConductorLookTests
{
    private static VibeDefinition Plain => VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe;

    private static Composition Comp(string id, StageProfile? stage = null, ColorProfile? color = null, MotionProfile? motion = null, float dwell = 5f, IReadOnlyList<string>? successors = null) => new()
    {
        Id = id, Stage = stage, Color = color, Motion = motion,
        Dwell = new DwellRange { MinSeconds = dwell, MaxSeconds = dwell + 0.5f }, EntrySeconds = 2f, ExitSeconds = 2f, Weight = 1f,
    };

    private static Character Chars(ConductorEngines executes, Composition home, params Composition[] others) => new()
    {
        Name = "looks", Executes = executes, Home = home, Compositions = others,
        Preferences = new ConductorPreferences { RestMinSeconds = 1f, RestMaxSeconds = 1f, HistoryDepth = 1, RecencyPenalty = 0f, MaxAwayCompositions = 0, LookWaitSeconds = 30f },
    };

    /// <summary>A stand-in for ShowDirector's look layers: a layer takes <c>generateLag</c> to regenerate its idle next look, waits <c>blendAfter</c>, then blends for <c>blendFor</c>.</summary>
    private sealed class FakeLayer<T> where T : class
    {
        internal T? Current, Next; internal bool Blending;
        private double _sinceChange, _blend; private T? _target;
        private readonly double _generateLag, _blendAfter, _blendFor;
        internal bool Frozen;   // a layer that never blends (for the fallback test)
        internal FakeLayer(T initial, double generateLag, double blendAfter, double blendFor) { Current = Next = initial; _generateLag = generateLag; _blendAfter = blendAfter; _blendFor = blendFor; }

        internal void Tick(T? published, double dt)
        {
            if (published is null || Frozen) return;
            if (!ReferenceEquals(published, _target) && !ReferenceEquals(published, Current) && !Blending)
            {
                _target = published; _sinceChange = 0; _blend = 0;
            }
            if (_target is null) return;
            _sinceChange += dt;
            if (!Blending && Next != _target && _sinceChange >= _generateLag) Next = _target;
            if (!Blending && Next == _target && _sinceChange >= _generateLag + _blendAfter) { Blending = true; _blend = 0; }
            if (Blending) { _blend += dt; if (_blend >= _blendFor) { Current = _target; Blending = false; _target = null; } }
        }
    }

    private sealed class Rig
    {
        internal Conductor C { get; }
        internal FakeLayer<StageProfile> Stage { get; }
        internal FakeLayer<ColorProfile> Color { get; }
        internal double T;
        internal Rig(Character ch, VibeDefinition vibe, double stageBlendAfter = 6, double stageBlendFor = 5, double colorBlendAfter = 6, double colorBlendFor = 5, int seed = 1)
        {
            C = new Conductor(ch, vibe, new Random(seed));
            Stage = new FakeLayer<StageProfile>((ch.Home.Stage ?? vibe.Stage), 0.1, stageBlendAfter, stageBlendFor);
            Color = new FakeLayer<ColorProfile>((ch.Home.Color ?? vibe.Color), 0.1, colorBlendAfter, colorBlendFor);
        }

        internal ConductorDiagnostics Step(double dt = 0.05)
        {
            C.Observe(new LookObservation(Color.Current, Color.Next, Color.Blending, Stage.Current, Stage.Next, Stage.Blending));
            C.Advance((float)dt, null);
            Stage.Tick(C.Active?.Stage, dt); Color.Tick(C.Active?.Color, dt);
            T += dt;
            return C.Diagnose();
        }
    }

    private static StageProfile Home => WallAtmosphere.HomeStage;
    private static StageProfile Opposing => WallAtmosphere.OpposingStage;

    // ── Start ────────────────────────────────────────────────────────────

    [Fact]
    public void ACharacterThatChangesStage_startsUnseen_andEntersOnlyOnceHomesLookIsOnStage()
    {
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Stage, Comp("home", Home), Comp("a", Opposing));
        var rig = new Rig(ch, Plain);
        rig.Stage.Current = Plain.Stage;      // the Vibe's own layout is what is on stage when the Character is chosen
        rig.Stage.Next = Plain.Stage;

        var d = rig.Step();
        d.State.Should().Be(ConductorState.Rest); d.Presence.Should().Be(0f);
        d.AwaitingLooks.Should().Be(ConductorEngines.Stage);

        // The Show regenerates and blends Home's Stage; until then the gesture never appears.
        for (int i = 0; i < 400; i++)
        {
            d = rig.Step();
            if (d.Presence > 0f) rig.Stage.Current.Should().BeSameAs(Home, "the gesture is visible only against Home's Stage look");
            if (ReferenceEquals(rig.Stage.Current, Home)) break;
        }
        for (int i = 0; i < 400 && rig.C.Diagnose().State != ConductorState.Develop; i++) rig.Step();
        rig.C.Diagnose().State.Should().Be(ConductorState.Develop);
        rig.C.Diagnose().Presence.Should().Be(1f);
    }

    [Fact]
    public void AMotionOnlyCharacter_neverWaits_asBefore()
    {
        var ch = Chars(ConductorEngines.Motion, Comp("home"), Comp("a", motion: MotionProfiles.Pulsation));
        var c = new Conductor(ch, Plain, new Random(1));
        c.Diagnose().State.Should().Be(ConductorState.Develop);
        c.Diagnose().Presence.Should().Be(1f);
        c.Diagnose().AwaitingLooks.Should().Be(ConductorEngines.None);
    }

    // ── A composition that changes Stage ─────────────────────────────────

    [Fact]
    public void EstablishmentPassesThroughEveryStep_inOrder_andTheGestureWaitsForTheStageLook()
    {
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Stage, Comp("home", Home, dwell: 3f), Comp("a", Opposing, motion: WallAtmosphere.OpposingBreath, dwell: 4f));
        ch = ch with { Compositions = [Comp("a", Opposing, motion: WallAtmosphere.OpposingBreath, dwell: 4f, successors: ["home"])] };
        var rig = new Rig(ch, Plain, stageBlendAfter: 8, stageBlendFor: 6);
        while (rig.C.Diagnose().State != ConductorState.Develop) rig.Step();          // Home established

        var seen = new List<CompositionEstablishment>();
        bool visibleTooEarly = false; double plannedAt = -1, activeAt = -1, enterAt = -1;
        for (int i = 0; i < 3000; i++)
        {
            var d = rig.Step();
            if (seen.Count == 0 || seen[^1] != d.Establishment) seen.Add(d.Establishment);
            if (d.ActiveComposition == "a")
            {
                if (plannedAt < 0) plannedAt = rig.T;
                if (d.Establishment == CompositionEstablishment.LooksActive && activeAt < 0) activeAt = rig.T;
                if (d.State == ConductorState.Enter && enterAt < 0) enterAt = rig.T;
                if (d.Presence > 0f && !ReferenceEquals(rig.Stage.Current, Opposing)) visibleTooEarly = true;
                if (d.Establishment == CompositionEstablishment.Established) break;
            }
        }
        visibleTooEarly.Should().BeFalse("the opposing gesture never shows before the Opposing Stage look");
        seen.Should().ContainInOrder(
            CompositionEstablishment.Selected, CompositionEstablishment.Planned, CompositionEstablishment.LooksGenerated,
            CompositionEstablishment.LooksBecomingActive, CompositionEstablishment.MotionEntering, CompositionEstablishment.Established);
        (enterAt - plannedAt).Should().BeGreaterThan(10, "plan → regenerate → wait for the ordinary blend → blend; nothing was forced");
    }

    [Fact]
    public void LeavingAStageComposition_waitsForHomesLookToo()
    {
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Stage, Comp("home", Home, dwell: 3f));
        ch = ch with { Compositions = [Comp("a", Opposing, motion: WallAtmosphere.OpposingBreath, dwell: 3f, successors: ["home"])] };
        var rig = new Rig(ch, Plain);
        var order = new List<string>();
        for (int i = 0; i < 8000 && order.Count < 4; i++)
        {
            var d = rig.Step();
            if (d.State == ConductorState.Develop && (order.Count == 0 || order[^1] != d.ActiveComposition)) order.Add(d.ActiveComposition!);
            if (d.Presence > 0f) rig.Stage.Current.Should().BeSameAs(d.ActiveComposition == "a" ? Opposing : Home,
                "while a gesture is visible, the Stage look on stage is the one its own composition planned (the outgoing fade keeps the outgoing one)");
        }
        order.Should().Equal("home", "a", "home", "a");
    }

    [Fact]
    public void ALookThatNeverArrives_isRequestedOnce_andTheGestureStillWaits()
    {
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Stage, Comp("home", Home, dwell: 3f), Comp("a", Opposing, motion: WallAtmosphere.OpposingBreath, dwell: 3f));
        ch = ch with { Compositions = [Comp("a", Opposing, motion: WallAtmosphere.OpposingBreath, dwell: 3f, successors: ["home"])] };
        var rig = new Rig(ch, Plain);
        while (rig.C.Diagnose().State != ConductorState.Develop) rig.Step();
        rig.Stage.Frozen = true;                                   // the layer never blends

        int requests = 0; ConductorEngines asked = ConductorEngines.None;
        for (int i = 0; i < 4000; i++)
        {
            var d = rig.Step();
            var r = rig.C.TakeLookRequest();
            if (r != ConductorEngines.None) { requests++; asked = r; }
            d.Presence.Should().Be(d.State == ConductorState.Exit || d.State == ConductorState.Develop ? d.Presence : 0f);
            if (d.ActiveComposition == "a") d.Presence.Should().Be(0f, "the gesture waits while its look has not arrived");
        }
        requests.Should().Be(1, "once per composition");
        asked.Should().Be(ConductorEngines.Stage);
        rig.C.Diagnose().LookInterventions.Should().Be(1);
    }

    // ── A composition that changes Color ─────────────────────────────────

    [Fact]
    public void AColorChange_isGatedTheSameWay()
    {
        var alt = ColorProfiles.SlowTriadic;
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Color,
            Comp("home", dwell: 3f), Comp("c", color: alt, motion: MotionProfiles.Pulsation, dwell: 3f));
        ch = ch with { Compositions = [Comp("c", color: alt, motion: MotionProfiles.Pulsation, dwell: 3f, successors: ["home"])] };
        var rig = new Rig(ch, Plain, colorBlendAfter: 7, colorBlendFor: 4);
        bool early = false; bool reachedC = false;
        for (int i = 0; i < 6000 && !reachedC; i++)
        {
            var d = rig.Step();
            if (d.ActiveComposition == "c")
            {
                if (d.Presence > 0f && !ReferenceEquals(rig.Color.Current, alt)) early = true;
                if (d.Establishment == CompositionEstablishment.Established) reachedC = true;
            }
        }
        reachedC.Should().BeTrue(); early.Should().BeFalse();
    }

    // ── Operator events ──────────────────────────────────────────────────

    [Fact]
    public void Resume_restartsAtHomeUnseen_andWaitsForHomesLookAgain()
    {
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Stage, Comp("home", Home, dwell: 3f), Comp("a", Opposing, dwell: 3f));
        var rig = new Rig(ch, Plain);
        while (rig.C.Diagnose().State != ConductorState.Develop) rig.Step();

        rig.C.Suspend(); rig.C.Resume();
        var d = rig.C.Diagnose();
        d.State.Should().Be(ConductorState.Rest); d.Presence.Should().Be(0f); d.ActiveComposition.Should().Be("home");
    }

    [Fact]
    public void Next_isRefusedWhileTheGestureIsWaitingForALook()
    {
        var ch = Chars(ConductorEngines.Motion | ConductorEngines.Stage, Comp("home", Home, dwell: 3f));
        ch = ch with { Compositions = [Comp("a", Opposing, motion: WallAtmosphere.OpposingBreath, dwell: 3f, successors: ["home"])] };
        var rig = new Rig(ch, Plain, stageBlendAfter: 30);
        while (rig.C.Diagnose().State != ConductorState.Develop) rig.Step();
        rig.C.RequestNext().Should().BeTrue();
        for (int i = 0; i < 400 && rig.C.Diagnose().State != ConductorState.Rest; i++) rig.Step();
        rig.Step();
        rig.C.Diagnose().State.Should().Be(ConductorState.Rest);
        rig.C.RequestNext().Should().BeFalse("a composition is still being brought in");
    }

    // ── Validation ───────────────────────────────────────────────────────

    [Fact]
    public void ExecutesIsValidated()
    {
        var ok = Chars(ConductorEngines.Motion | ConductorEngines.Stage | ConductorEngines.Color, Comp("home"), Comp("a"));
        CharacterValidator.Validate(ok, Plain).Should().BeEmpty();
        CharacterValidator.Validate(ok with { Executes = ConductorEngines.Stage }, Plain).Should().Contain(e => e.Contains("include Motion"));
        CharacterValidator.Validate(ok with { Executes = ConductorEngines.Motion | ConductorEngines.Transition }, Plain).Should().Contain(e => e.Contains("Transition"));
        CharacterValidator.Validate(ok with { Preferences = ok.Preferences with { LookWaitSeconds = 1f } }, Plain).Should().Contain(e => e.Contains("LookWaitSeconds"));
    }

    [Fact]
    public void StageLimits_takeTheStricterOfTwoLooks_pointwise()
    {
        var tight = Home with { Fixtures = Home.Fixtures.ToDictionary(kv => kv.Key, kv => kv.Value with { MaxIntensity = 0.25f, Ceiling = 0.20f, MinIntensity = 0.22f }) };
        var lim = StageLimits.Stricter(Home, tight);
        foreach (var name in new[] { "WL", "WR" })
        {
            lim.Fixtures[name].Ceiling.Should().Be(0.20f); lim.Fixtures[name].MaxIntensity.Should().Be(0.25f); lim.Fixtures[name].MinIntensity.Should().Be(0.22f);
        }
        lim.Fixtures["WR"].Coordination.Should().Be(StageCoordination.Independent, "coordination follows the look on stage");
        StageLimits.Stricter(Opposing, tight).Fixtures["WR"].Coordination.Should().Be(StageCoordination.Opposing);

        // A fixture only one look lights keeps that look's rules.
        var extra = Home with { Fixtures = new Dictionary<string, StageFixtureRules>(Home.Fixtures) { ["Spot"] = new StageFixtureRules { Enabled = true, MaxIntensity = 0.5f, Ceiling = 0.5f } } };
        StageLimits.Stricter(Home, extra).Fixtures.Keys.Should().BeEquivalentTo("WL", "WR", "Spot");
    }
}
