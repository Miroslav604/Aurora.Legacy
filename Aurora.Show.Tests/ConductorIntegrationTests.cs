using System.Text;

namespace Aurora.Show.Tests;

/// <summary>
/// S4a — the Conductor inside <see cref="ShowDirector"/>: precedence (operator override → Conductor → Vibe), whole-Conductor suspension,
/// Effects isolation, Stage ceilings, inactive Color/Stage/Transition choices, and fault isolation.
/// </summary>
public sealed class ConductorIntegrationTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static VibeDefinition Plain => VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe;

    private static Composition Comp(string id, MotionProfile? motion = null) => new()
    {
        Id = id, Motion = motion, Dwell = new DwellRange { MinSeconds = 2f, MaxSeconds = 3f }, EntrySeconds = 1f, ExitSeconds = 1f,
    };

    private static Character Chars(params Composition[] others) => new()
    {
        Name = "t", Home = Comp("home"),
        Compositions = others.Length > 0 ? others : [Comp("wave", MotionProfiles.CurtainWaveForward), Comp("pulse", MotionProfiles.Pulsation), Comp("spark", MotionProfiles.DiscoSparkle)],
        Preferences = new ConductorPreferences { RestMinSeconds = 1f, RestMaxSeconds = 2f },
    };

    private sealed class Sim
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowDirector D { get; }
        internal Sim(ShowDirector d) => D = d;
        internal RigIntent Tick() { _t = _t.AddMilliseconds(25); return D.Tick(new ShowContext { Now = _t }); }
        internal void Run(double seconds) { for (int i = 0; i < (int)(seconds / 0.025); i++) Tick(); }
        internal ConductorDiagnostics? Diag => D.BuildStatus().Conductor;
    }

    private static Sim Start(VibeDefinition vibe, int seed = 1, Func<Character, VibeDefinition, Random, Conductor>? factory = null)
    {
        var d = new ShowDirector(Rig, seed);
        if (factory is not null) d.ConductorFactory = factory;
        d.SetVibeDefinition(vibe);
        return new Sim(d);
    }

    private static string Fingerprint(RigIntent intent)
    {
        var sb = new StringBuilder();
        foreach (var f in Rig.Fixtures)
        {
            var i = intent.Fixtures[f.Id];
            sb.Append(i.IsActive ? 1 : 0).Append(',').Append(i.Dimmer.ToString("R")).Append(',').Append(i.UV.ToString("R")).Append(',').Append(i.Strobe.ToString("R"))
              .Append(',').Append(i.Color.R.ToString("R")).Append('/').Append(i.Color.G.ToString("R")).Append('/').Append(i.Color.B.ToString("R"));
            if (i.SegmentColors is { } s) foreach (var c in s) sb.Append(';').Append(c.R.ToString("R")).Append('/').Append(c.G.ToString("R")).Append('/').Append(c.B.ToString("R"));
            if (i.SpiderMotion is { } m) sb.Append("|t").Append(m.TiltA.ToString("R")).Append('/').Append(m.TiltB.ToString("R"));
            sb.Append(i.Laser is null ? "" : "L").Append(i.Atmosphere is { } a ? $"A{a.Pump}/{a.Fan}" : "").Append('\n');
        }
        return sb.ToString();
    }

    // ── Precedence and suspension ────────────────────────────────────────

    public static IEnumerable<object[]> CreativeOverrides() => [["motion"], ["color"], ["stage"], ["transition"]];

    private static ProfileOverrides Override(string kind) => kind switch
    {
        "motion"     => new ProfileOverrides { Motion = MotionProfiles.CurtainWavePingPong },
        "color"      => new ProfileOverrides { Color = ColorProfiles.SlowAnalogousRich },
        "stage"      => new ProfileOverrides { Stage = Plain.Stage with { Name = "tuned" } },
        _            => new ProfileOverrides { Transition = TransitionProfiles.Meander },
    };

    [Theory]
    [MemberData(nameof(CreativeOverrides))]
    public void AnyCreativeOverride_suspendsTheWholeConductor_andTheOperatorsProfilesWin(string kind)
    {
        var withChar = Start(Plain with { Character = Chars() }, seed: 8);
        var plain    = Start(Plain, seed: 8);
        withChar.Run(10); plain.Run(10);                  // the Conductor is mid-development when the operator steps in
        withChar.D.SetProfileOverrides(Override(kind)); plain.D.SetProfileOverrides(Override(kind));

        withChar.Diag!.State.Should().Be(ConductorState.Suspended);
        for (int i = 0; i < 1500; i++)
        {
            var a = withChar.Tick(); var b = plain.Tick();
            Fingerprint(a).Should().Be(Fingerprint(b), $"tick {i}: with a {kind} override the Vibe runs exactly as it would with no Character");
        }
        withChar.Diag!.State.Should().Be(ConductorState.Suspended);
    }

    [Fact]
    public void AnEffectsOverride_doesNotSuspendTheConductor()
    {
        var s = Start(Plain with { Character = Chars() }, seed: 2);
        s.Run(5);
        s.D.SetProfileOverrides(new ProfileOverrides { Effects = EffectsProfiles.LaserDimension });
        s.Run(10);
        s.Diag!.State.Should().NotBe(ConductorState.Suspended);
        s.Diag.History.Count.Should().BeGreaterThan(0);
    }

    [Fact]
    public void ClearingAnOverride_resumesFromHomeAtZeroPresence_notMidGesture()
    {
        var s = Start(Plain with { Character = Chars() }, seed: 3);
        s.Run(12);                                         // somewhere in the middle of a development
        s.D.SetProfileOverrides(Override("motion"));
        s.Run(5);
        s.D.ClearProfileOverrides();

        var d = s.Diag!;
        d.State.Should().Be(ConductorState.Rest);
        d.ActiveComposition.Should().Be("home"); d.AtHome.Should().BeTrue();
        d.Presence.Should().Be(0f);
        d.History.Should().Equal("home");

        var seen = new List<ConductorState>();
        for (int i = 0; i < 400; i++) { s.Tick(); var st = s.Diag!.State; if (seen.Count == 0 || seen[^1] != st) seen.Add(st); }
        seen.Take(3).Should().Equal(ConductorState.Rest, ConductorState.Enter, ConductorState.Develop);
    }

    [Fact]
    public void OverridesSurviveAVibeChange_andTheNewConductorStartsSuspended()
    {
        var s = Start(Plain, seed: 1);
        s.D.SetProfileOverrides(Override("motion"));
        s.D.SetVibeDefinition(Plain with { Character = Chars() });
        s.Diag!.State.Should().Be(ConductorState.Suspended);
        s.D.ClearProfileOverrides();
        s.Diag!.State.Should().Be(ConductorState.Rest);
    }

    [Fact]
    public void HoldAndNext_workThroughTheDirector_andNextIsRefusedWhileSuspended()
    {
        var s = Start(Plain with { Character = Chars() }, seed: 5);
        s.D.HoldComposition(true).Should().BeTrue();
        s.D.NextComposition().Should().BeTrue();
        s.Diag!.State.Should().Be(ConductorState.Exit);
        s.D.NextComposition().Should().BeFalse();
        s.D.SetProfileOverrides(Override("color"));
        s.D.NextComposition().Should().BeFalse();
    }

    // ── What the Conductor may and may not change ────────────────────────

    [Fact]
    public void ColorStageAndTransitionChoices_areModelledButNeverApplied()
    {
        var altStage = Plain.Stage with { Name = "quieter", Fixtures = Plain.Stage.Fixtures.ToDictionary(kv => kv.Key, kv => kv.Value with { MaxIntensity = kv.Value.MaxIntensity * 0.5f, Ceiling = kv.Value.Ceiling * 0.5f }) };
        var variants = Chars(
            Comp("c") with { Color = ColorProfiles.SlowTriadic },
            Comp("s") with { Stage = altStage },
            Comp("t") with { Transition = Plain.Transition with { Name = "alt" } });
        var s = Start(Plain with { Character = variants }, seed: 4);
        var plain = Start(Plain, seed: 4);

        // Only Motion could differ, and the Vibe's Motion is untouched by these compositions, so the whole show is the plain Vibe's.
        var planned = new HashSet<string>();
        for (int i = 0; i < 4000; i++)
        {
            Fingerprint(s.Tick()).Should().Be(Fingerprint(plain.Tick()), $"tick {i}");
            if (i % 40 == 0) planned.Add(s.Diag!.Planned!.Color + "|" + s.Diag.Planned.Stage + "|" + s.Diag.Planned.Transition);
        }
        planned.Count.Should().BeGreaterThan(1, "the plan did visit the Color/Stage/Transition variants");
        s.Diag!.Executed.Should().Be(ConductorEngines.Motion);
    }

    [Fact]
    public void MotionCompositions_stayInsideStage_neverActivateAnything_andTouchNoEffects()
    {
        var s = Start(Plain with { Character = Chars() }, seed: 7);
        var plain = Start(Plain, seed: 7);
        var stage = Plain.Stage;
        bool gestureSeen = false;
        for (int i = 0; i < 24000; i++)       // ten minutes
        {
            var a = s.Tick(); var b = plain.Tick();
            foreach (var f in Rig.Fixtures)
            {
                var fa = a.Fixtures[f.Id]; var fb = b.Fixtures[f.Id];
                if (fa.IsActive) fb.IsActive.Should().BeTrue($"{f.Name}: Motion may suppress but must not activate (tick {i})");
                if (stage.Fixtures.TryGetValue(f.Name, out var r) && fa.IsActive)
                    fa.Dimmer.Should().BeLessThanOrEqualTo(MathF.Max(fb.Dimmer, MathF.Min(r.MaxIntensity, r.Ceiling)) + 1e-5f);
                if (f.ProfileId is FixtureProfileStore.LaserProfileId or FixtureProfileStore.AtmosphereProfileId)
                {
                    fa.Laser.Should().Be(fb.Laser, $"{f.Name}: Effects are the operator's");
                    fa.Atmosphere.Should().Be(fb.Atmosphere);
                }
                fa.UV.Should().Be(fb.UV); fa.Strobe.Should().Be(fb.Strobe);
            }
            if (Fingerprint(a) != Fingerprint(b)) gestureSeen = true;
        }
        gestureSeen.Should().BeTrue("the Conductor's compositions do change the picture, or this test proves nothing");
    }

    // ── Fault isolation ──────────────────────────────────────────────────

    private sealed class ThrowingConductor(Character c, VibeDefinition v, Random r, int throwOnCall) : Conductor(c, v, r)
    {
        private int _calls;
        internal override void Advance(float scaledDeltaSeconds, AudioSnapshot? audio)
        {
            if (++_calls >= throwOnCall) throw new InvalidOperationException("injected conductor fault");
            base.Advance(scaledDeltaSeconds, audio);
        }
    }

    [Fact]
    public void AConductorFault_fallsBackToTheVibe_recordsWhy_andLeavesTheLightsOn()
    {
        var s = Start(Plain with { Character = Chars() }, seed: 6, (c, v, r) => new ThrowingConductor(c, v, r, throwOnCall: 400));
        var plain = Start(Plain, seed: 6);

        for (int i = 0; i < 2000; i++)
        {
            var a = s.Tick();                              // must not throw
            var b = plain.Tick();
            if (i > 450) Fingerprint(a).Should().Be(Fingerprint(b), $"tick {i}: after the fault the Vibe runs on its own profiles at full presence");
        }
        var d = s.Diag!;
        d.State.Should().Be(ConductorState.Faulted);
        d.Message.Should().Contain("injected");
        s.D.HoldComposition(true).Should().BeFalse();
        s.D.NextComposition().Should().BeFalse();
    }

    [Fact]
    public void AConductorThatCannotBeBuilt_isAFaultToo_andANewVibeRecovers()
    {
        var s = Start(Plain with { Character = Chars() }, seed: 1, (_, _, _) => throw new InvalidOperationException("no conductor today"));
        s.Diag!.State.Should().Be(ConductorState.Faulted);
        s.Run(5);

        s.D.ConductorFactory = (c, v, r) => new Conductor(c, v, r);
        s.D.SetVibeDefinition(Plain with { Character = Chars() });
        s.Diag!.State.Should().Be(ConductorState.Develop);
    }

    [Fact]
    public void ShowService_exposesHoldAndNext_andAVibeWithoutACharacterHasNoConductor()
    {
        var svc = ShowService.Create(Rig);
        svc.Status.Conductor.Should().BeNull();
        svc.HoldComposition(true).Should().BeFalse();
        svc.NextComposition().Should().BeFalse();
    }
}
