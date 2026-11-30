using System.Reflection;

namespace Aurora.Show.Tests;

/// <summary>
/// S4b — experimental Characters selected through <see cref="ProfileOverrides.Character"/>: activation without touching Phase, Vibe or the
/// catalogue; how the selection interacts with the five engine overrides, Reset and Vibe/Phase changes; safety against Stage and Effects;
/// and <see cref="ProfileSource"/> export of a Character.
/// </summary>
public sealed class CharacterOverrideTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static Character Demo => ExperimentalCharacters.ConductorDemo;

    private sealed class Sim
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowDirector D { get; }
        internal Sim(int seed = 1, string vibe = "ImmersiveGlow") { D = new ShowDirector(Rig, seed); D.SetVibeFromAnyPhase(vibe); }
        internal RigIntent Tick() { _t = _t.AddMilliseconds(25); return D.Tick(new ShowContext { Now = _t }); }
        internal void Run(double seconds) { for (int i = 0; i < (int)(seconds / 0.025); i++) Tick(); }
        internal ShowStatus Status => D.BuildStatus();
        internal ConductorDiagnostics? Diag => Status.Conductor;
    }

    private static Character Tiny(string name = "tiny") => new()
    {
        Name = name, Home = new Composition { Id = "home" },
        Compositions = [new Composition { Id = "a", Motion = MotionProfiles.Pulsation }],
        Preferences = new ConductorPreferences { RestMinSeconds = 1f, RestMaxSeconds = 2f },
    };

    // ── Activation ───────────────────────────────────────────────────────

    [Fact]
    public void SelectingACharacter_startsAConductor_withoutChangingPhaseOrVibe()
    {
        var s = new Sim();
        var before = s.Status;
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        s.Run(2);

        s.Diag.Should().NotBeNull();
        s.Diag!.State.Should().Be(ConductorState.Develop);
        s.Diag.Character.Should().Be("Conductor Demo");
        s.Status.ActivePhase.Should().Be(before.ActivePhase);
        s.Status.ActiveVibeName.Should().Be(before.ActiveVibeName);
    }

    [Fact]
    public void ClearingTheSelection_removesTheConductor_andAnotherSelectionReplacesIt()
    {
        var s = new Sim();
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        s.Run(30);
        s.Diag!.History.Count.Should().BeGreaterThan(0);

        var other = Tiny();
        s.D.SetProfileOverrides(new ProfileOverrides { Character = other });
        s.Diag!.Character.Should().Be("tiny");
        s.Diag.History.Should().Equal(new[] { "home" }, "a new selection starts from Home, with no stale composition names");
        s.Diag.ActiveComposition.Should().Be("home");

        s.D.SetProfileOverrides(new ProfileOverrides());
        s.Diag.Should().BeNull();
    }

    [Fact]
    public void ResettingTheSameSelection_doesNotRestartTheConductor()
    {
        var s = new Sim();
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        s.Run(10);
        var before = s.Diag!;
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo, Effects = EffectsProfiles.LaserDimension });
        s.Diag!.PhaseElapsedSeconds.Should().Be(before.PhaseElapsedSeconds);
        s.Diag.ElapsedDwellSeconds.Should().Be(before.ElapsedDwellSeconds);
    }

    [Fact]
    public void AnInvalidCharacter_failsSafely_andTheVibeRunsAsIfItHadNone()
    {
        var bad = Tiny() with { Compositions = [new Composition { Id = "x" }, new Composition { Id = "x" }] };
        var s = new Sim(seed: 3); var plain = new Sim(seed: 3);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = bad });
        s.Diag!.State.Should().Be(ConductorState.Invalid);
        s.Diag.Character.Should().Be("tiny");
        s.Diag.Message.Should().Contain("Duplicate");
        for (int i = 0; i < 600; i++)
        {
            var a = s.Tick(); var b = plain.Tick();
            foreach (var f in Rig.Fixtures) a.Fixtures[f.Id].Should().Be(b.Fixtures[f.Id], $"tick {i} {f.Name}");
        }
    }

    [Fact]
    public void TheSelectionSurvivesVibeAndPhaseChanges_andIsRevalidatedAgainstTheNewVibe()
    {
        var s = new Sim();
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        s.D.SetVibe("ColorContrast");
        s.Diag!.Character.Should().Be("Conductor Demo");
        s.Status.ActiveVibeName.Should().Be("ColorContrast");
        s.D.SetPhase(PartyPhase.Moonlight);
        s.Diag!.Character.Should().Be("Conductor Demo");
        s.Diag.State.Should().Be(ConductorState.Develop);
        s.Diag.History.Should().Equal(new[] { "home" }, "a new Vibe restarts the Conductor at Home");
    }

    [Fact]
    public void EveryRegisteredCharacter_isValidOnEveryCatalogueVibe_andNoVibeGainsOne()
    {
        ExperimentalCharacters.All.Should().NotBeEmpty();
        foreach (var phase in Enum.GetValues<PartyPhase>())
        foreach (var vibe in VibeCatalog.GetVibesForPhase(phase))
        {
            vibe.Character.Should().BeNull("experimental Characters occupy no catalogue slot");
            foreach (var c in ExperimentalCharacters.All)
                CharacterValidator.Validate(c, vibe).Should().BeEmpty($"{c.Name} on {vibe.Name}");
        }
        ShowService.Create(Rig).GetExperimentalCharacters().Should().BeEquivalentTo(ExperimentalCharacters.All);
    }

    // ── Overrides ────────────────────────────────────────────────────────

    [Fact]
    public void ACharacterSelection_doesNotSuspend_aCreativeOverrideDoes_anEffectsOverrideDoesNot()
    {
        var s = new Sim();
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        s.Diag!.State.Should().Be(ConductorState.Develop, "choosing a Character does not suspend it");

        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo, Effects = EffectsProfiles.LaserDimension });
        s.Diag!.State.Should().NotBe(ConductorState.Suspended);

        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo, Motion = MotionProfiles.CurtainWavePingPong });
        s.Diag!.State.Should().Be(ConductorState.Suspended);
        s.Diag.Character.Should().Be("Conductor Demo");
    }

    [Fact]
    public void ClearProfileOverrides_keepsTheCharacter_andResumesTheConductorFromHome()
    {
        var s = new Sim();
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo, Color = ColorProfiles.SlowAnalogousRich });
        s.Run(5);
        s.Diag!.State.Should().Be(ConductorState.Suspended);

        s.D.ClearProfileOverrides();
        var d = s.Diag!;
        d.Character.Should().Be("Conductor Demo", "Reset is not the end of the experiment");
        d.State.Should().Be(ConductorState.Rest);
        d.ActiveComposition.Should().Be("home"); d.Presence.Should().Be(0f);
    }

    [Fact]
    public void ClearProfileOverrides_withNoCharacter_leavesNoConductor()
    {
        var s = new Sim();
        s.D.SetProfileOverrides(new ProfileOverrides { Motion = MotionProfiles.Pulsation });
        s.D.ClearProfileOverrides();
        s.Diag.Should().BeNull();
    }

    [Fact]
    public void ACharacterSelection_isNotATuning()
    {
        new ProfileOverrides { Character = Demo }.HasAny.Should().BeFalse();
    }

    // ── Safety ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("ImmersiveGlow")] [InlineData("ColorContrast")] [InlineData("CurtainSerenity")]
    public void AnExperimentalCharacter_activatesNothingBeyondTheVibesStage_andTouchesNoEffects(string vibe)
    {
        var s = new Sim(seed: 5, vibe); var plain = new Sim(seed: 5, vibe);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        var stage = VibeCatalog.FindAnyPhase(vibe)!.Value.Vibe.Stage;
        bool changed = false;
        for (int i = 0; i < 24000; i++)
        {
            var a = s.Tick(); var b = plain.Tick();
            foreach (var f in Rig.Fixtures)
            {
                var fa = a.Fixtures[f.Id]; var fb = b.Fixtures[f.Id];
                if (fa.IsActive) fb.IsActive.Should().BeTrue($"{f.Name} tick {i}");
                if (fa.IsActive && stage.Fixtures.TryGetValue(f.Name, out var r))
                    fa.Dimmer.Should().BeLessThanOrEqualTo(MathF.Max(fb.Dimmer, MathF.Min(r.MaxIntensity, r.Ceiling)) + 1e-5f);
                fa.Laser.Should().Be(fb.Laser); fa.Atmosphere.Should().Be(fb.Atmosphere);
                fa.UV.Should().Be(fb.UV); fa.Strobe.Should().Be(fb.Strobe);
            }
            if (!changed && a.Fixtures.Any(kv => kv.Value != b.Fixtures[kv.Key])) changed = true;
        }
        changed.Should().BeTrue();
    }

    private static bool Same(FixtureIntent a, FixtureIntent b) =>
        a.IsActive == b.IsActive && a.Dimmer == b.Dimmer && a.Color == b.Color && a.UV == b.UV && a.Strobe == b.Strobe && a.SpiderMotion == b.SpiderMotion
        && (a.SegmentColors ?? []).SequenceEqual(b.SegmentColors ?? []);

    [Fact]
    public void TheConductorsOutputIsDeterministic_forAnExperimentalCharacter()
    {
        var a = new Sim(seed: 9); var b = new Sim(seed: 9);
        a.D.SetProfileOverrides(new ProfileOverrides { Character = Demo }); b.D.SetProfileOverrides(new ProfileOverrides { Character = Demo });
        for (int i = 0; i < 4000; i++)
        {
            var x = a.Tick(); var y = b.Tick();
            foreach (var f in Rig.Fixtures) Same(x.Fixtures[f.Id], y.Fixtures[f.Id]).Should().BeTrue($"tick {i} {f.Name}");
        }
    }

    // ── Export ───────────────────────────────────────────────────────────

    private static Character Rich() => new()
    {
        Name = "rich", Description = "a \"quoted\" description",
        Home = new Composition { Id = "home", Description = "h", Dwell = new DwellRange { MinSeconds = 10f, MaxSeconds = 20f }, Weight = 2f, EntrySeconds = 5f, ExitSeconds = 6f, Successors = ["a"] },
        Compositions =
        [
            new Composition
            {
                Id = "a", Description = "all four", Color = ColorProfiles.SlowTriadic, Stage = StageProfiles.CurtainField, Motion = MotionProfiles.CurtainWaveForward,
                Transition = TransitionProfiles.Meander, Dwell = new DwellRange { MinSeconds = 12.5f, MaxSeconds = 33f }, Weight = 0.25f,
                Successors = ["home", "b"], EntrySeconds = 1.5f, ExitSeconds = 2.5f,
            },
            new Composition { Id = "b", Motion = MotionProfiles.Pulsation, Successors = ["a"] },
        ],
        Preferences = new ConductorPreferences { RestMinSeconds = 3f, RestMaxSeconds = 9f, HomeWeightBoost = 1.25f, MaxAwayCompositions = 2, HistoryDepth = 4, RecencyPenalty = 0.75f, Alignment = MusicAlignment.FourBars, AlignmentGraceSeconds = 12f },
    };

    [Fact]
    public void EmittedCharacter_referencesCatalogueProfiles_andCarriesEveryField()
    {
        var src = ProfileSource.Emit(Rich());

        src.Should().Contain("Character TODO = new()");
        foreach (var r in new[] { "ColorProfiles.SlowTriadic", "StageProfiles.CurtainField", "MotionProfiles.CurtainWaveForward", "TransitionProfiles.Meander", "MotionProfiles.Pulsation" })
            src.Should().Contain(r);
        foreach (var v in new[] { "\"rich\"", "\\\"quoted\\\"", "Id", "\"home\"", "\"a\"", "\"b\"", "12.5f", "33.0f", "0.25f", "[\"home\", \"b\"]", "[\"a\"]", "1.5f", "2.5f", "MusicAlignment.FourBars", "1.25f", "0.75f", "RestMaxSeconds" })
            src.Should().Contain(v);

        // No property of any of the four types is dropped: every settable, non-null property is named in the output.
        foreach (var (type, instance) in new (Type, object)[]
                 { (typeof(Character), Rich()), (typeof(Composition), Rich().Compositions[0]), (typeof(DwellRange), Rich().Compositions[0].Dwell), (typeof(ConductorPreferences), Rich().Preferences) })
            foreach (var p in type.GetProperties().Where(p => p.SetMethod is not null && p.GetValue(instance) is not null))
                src.Should().Contain(p.Name, $"{type.Name}.{p.Name} must be exported");
    }

    [Fact]
    public void EmittedCharacter_hasNoWayToExposeEffects()
    {
        var src = ProfileSource.Emit(Rich());
        src.Should().NotContain("Effects").And.NotContain("Laser").And.NotContain("Uv").And.NotContain("Haze");
        ProfileSource.Emit(Demo).Should().NotContain("Effects");
    }

    [Fact]
    public void ATunedProfileInsideAComposition_isFlaggedNotInvented()
    {
        var tuned = Tiny() with { Compositions = [new Composition { Id = "a", Motion = MotionProfiles.Pulsation with { Name = "tuned-here" } }] };
        ProfileSource.Emit(tuned).Should().Contain("MotionProfiles.TODO").And.Contain("not a catalog profile");
    }

    [Fact]
    public void EmittedCharacter_balancesItsBraces_andListsEveryComposition()
    {
        var src = ProfileSource.Emit(Rich());
        src.Count(c => c == '{').Should().Be(src.Count(c => c == '}'));
        src.Count(c => c == '[').Should().Be(src.Count(c => c == ']'));
        src.Split("new Composition").Length.Should().Be(1 + 3, "Home plus two compositions");
    }

    [Fact]
    public void AVibeWithACharacter_keepsItInItsEmittedSource()
    {
        var vibe = VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe;
        ProfileSource.Emit(vibe).Should().NotContain("Character");
        ProfileSource.Emit(vibe with { Character = Demo }).Should().Contain("ExperimentalCharacters.ConductorDemo");
        ProfileSource.Emit(vibe with { Character = Rich() }).Should().Contain("ExperimentalCharacters.TODO").And.Contain("not registered");
    }
}
