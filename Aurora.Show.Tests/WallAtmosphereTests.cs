namespace Aurora.Show.Tests;

/// <summary>
/// S5a — Wall Atmosphere inside the real <see cref="ShowDirector"/>: that WL/WR-only holds in the actual RigIntent whatever Vibe it is chosen on,
/// that composition changes force no blends, how overrides and Reset treat a Stage-executing Character, Hold/Next/Auto, and Motion's limits mid-blend.
/// </summary>
public sealed class WallAtmosphereTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static Character Wall => WallAtmosphere.Character;

    private sealed class Sim
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowDirector D { get; }
        internal Sim(int seed = 1, string vibe = "ImmersiveGlow", Character? character = null)
        {
            D = new ShowDirector(Rig, seed);
            D.SetVibeFromAnyPhase(vibe);
            if (character is not null) D.SetProfileOverrides(new ProfileOverrides { Character = character });
        }
        internal RigIntent Tick() { _t = _t.AddMilliseconds(25); return D.Tick(new ShowContext { Now = _t }); }
        internal RigIntent Run(double seconds) { RigIntent last = null!; for (int i = 0; i < (int)(seconds / 0.025); i++) last = Tick(); return last; }
        internal ShowStatus Status => D.BuildStatus();
        internal ConductorDiagnostics? Diag => Status.Conductor;
        internal void RunUntil(Func<ConductorDiagnostics, bool> done, double max = 900) { for (double t = 0; t < max && !(Diag is { } d && done(d)); t += 0.1) Run(0.1); }
    }

    private static IEnumerable<FixtureInstance> Foreign => Rig.Fixtures.Where(f => RoomBrightnessModel.Governs(f) && f.Name is not ("WL" or "WR"));
    private static bool AnyForeignActive(RigIntent i) => Foreign.Any(f => i.Fixtures[f.Id].IsActive && i.Fixtures[f.Id].Dimmer > 0f);

    // ── Isolation, in the actual output ──────────────────────────────────

    [Theory]
    [InlineData("ImmersiveGlow")] [InlineData("ColorContrast")] [InlineData("CurtainSerenity")] [InlineData("MusicalUndercurrent")]
    public void ChosenOnABroaderVibe_everythingButWLAndWRGoesDark_andStaysDark(string vibe)
    {
        var s = new Sim(vibe: vibe);
        s.Run(30);
        AnyForeignActive(s.Tick()).Should().BeTrue($"{vibe} on its own lights more than the two walls, or this test proves nothing");

        s.D.SetProfileOverrides(new ProfileOverrides { Character = Wall });
        s.Run(60);                                                       // the handover blend
        for (int i = 0; i < 24000; i++)                                  // ten minutes
        {
            var intent = s.Tick();
            AnyForeignActive(intent).Should().BeFalse($"{vibe} tick {i}");
            foreach (var n in new[] { "WL", "WR" })
                intent.Fixtures[Rig.Fixtures.Single(f => f.Name == n).Id].Dimmer.Should().BeLessThanOrEqualTo(0.32f + 1e-4f);
        }
    }

    [Fact]
    public void DuringTheHandover_nothingForeignIsEverBrighterThanTheVibeAloneWouldBe()
    {
        var withChar = new Sim(seed: 4); var plain = new Sim(seed: 4);
        withChar.Run(20); plain.Run(20);
        withChar.D.SetProfileOverrides(new ProfileOverrides { Character = Wall });
        for (int i = 0; i < 3000; i++)
        {
            var a = withChar.Tick(); var b = plain.Tick();
            foreach (var f in Foreign)
                (a.Fixtures[f.Id].IsActive ? a.Fixtures[f.Id].Dimmer : 0f).Should().BeLessThanOrEqualTo((b.Fixtures[f.Id].IsActive ? b.Fixtures[f.Id].Dimmer : 0f) + 1e-4f, $"{f.Name} tick {i}");
        }
    }

    [Fact]
    public void NoEffectIsActivated_whateverTheCharacterDoes()
    {
        var s = new Sim(seed: 5, character: Wall); var plain = new Sim(seed: 5);
        for (int i = 0; i < 40000; i++)
        {
            var a = s.Tick(); var b = plain.Tick();
            foreach (var f in Rig.Fixtures.Where(f => f.ProfileId is FixtureProfileStore.LaserProfileId or FixtureProfileStore.AtmosphereProfileId))
            {
                a.Fixtures[f.Id].Laser.Should().Be(b.Fixtures[f.Id].Laser);
                a.Fixtures[f.Id].Atmosphere.Should().Be(b.Fixtures[f.Id].Atmosphere);
            }
            foreach (var f in Rig.Fixtures) { a.Fixtures[f.Id].UV.Should().Be(0f); a.Fixtures[f.Id].Strobe.Should().Be(0f); }
        }
    }

    // ── Nothing is forced during development ─────────────────────────────

    [Fact]
    public void CompositionChanges_forceNoBlend_theHandoverIsTheOnlyOne()
    {
        var s = new Sim(seed: 2, character: Wall);
        s.Run(90);
        int changes = 0; string? last = s.Diag!.ActiveComposition;
        for (int i = 0; i < 36000; i++)                                  // fifteen minutes
        {
            s.Tick();
            if (i % 4 != 0) continue;
            var st = s.Status;
            st.HandoverActive.Should().BeFalse($"tick {i}: a forced blend means the Conductor pushed a change instead of waiting for the ordinary one");
            if (st.Conductor!.ActiveComposition != last) { changes++; last = st.Conductor.ActiveComposition; }
        }
        changes.Should().BeGreaterThanOrEqualTo(3);
    }

    // ── Overrides, Reset and clearing ────────────────────────────────────

    [Fact]
    public void AStageOrMotionOverride_suspendsIt_andTheVibesOwnLayoutComesBack()
    {
        var s = new Sim(seed: 3, character: Wall);
        s.Run(60);
        AnyForeignActive(s.Tick()).Should().BeFalse();

        s.D.SetProfileOverrides(new ProfileOverrides { Character = Wall, Motion = MotionProfiles.CurtainWavePingPong });
        s.Diag!.State.Should().Be(ConductorState.Suspended);
        s.Run(60);
        AnyForeignActive(s.Tick()).Should().BeTrue("suspended, the Vibe's own Stage is back after the handover blend");
    }

    [Fact]
    public void Reset_keepsTheCharacter_resumesFromHomeUnseen_andReturnsToTheTwoWalls()
    {
        var s = new Sim(seed: 3, character: Wall);
        s.Run(60);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Wall, Color = ColorProfiles.SlowAnalogousRich });
        s.Run(60);
        AnyForeignActive(s.Tick()).Should().BeTrue();

        s.D.ClearProfileOverrides();
        var d = s.Diag!;
        d.Character.Should().Be("Wall Atmosphere");
        d.State.Should().Be(ConductorState.Rest); d.Presence.Should().Be(0f); d.ActiveComposition.Should().Be("home");
        d.Establishment.Should().BeOneOf(CompositionEstablishment.Planned, CompositionEstablishment.LooksGenerated, CompositionEstablishment.LooksBecomingActive);

        s.RunUntil(x => x.State == ConductorState.Develop);
        s.Diag!.Presence.Should().Be(1f);
        s.Run(30);
        AnyForeignActive(s.Tick()).Should().BeFalse();
    }

    [Fact]
    public void DroppingTheCharacter_givesTheVibeItsOwnLayoutBack()
    {
        var s = new Sim(seed: 3, character: Wall);
        s.Run(60);
        s.D.SetProfileOverrides(new ProfileOverrides());
        s.Diag.Should().BeNull();
        s.Run(60);
        AnyForeignActive(s.Tick()).Should().BeTrue();
    }

    [Fact]
    public void AnEffectsOverride_doesNotSuspend_andLaserContentStaysTheOperators()
    {
        var s = new Sim(seed: 3, character: Wall);
        s.Run(60);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Wall, Effects = EffectsProfiles.LaserDimension });
        s.Diag!.State.Should().NotBe(ConductorState.Suspended);
        s.Run(60);
        AnyForeignActive(s.Tick()).Should().BeFalse("the Character still owns the layout");
    }

    // ── Hold, Next, Auto ─────────────────────────────────────────────────

    [Fact]
    public void HoldNextAuto_workAgainstARealStageExecutingCharacter()
    {
        var s = new Sim(seed: 6, character: Wall);
        s.RunUntil(d => d.State == ConductorState.Develop);
        s.D.HoldComposition(true).Should().BeTrue();
        s.Run(400);
        s.Diag!.ActiveComposition.Should().Be("home"); s.Diag.Held.Should().BeTrue();

        s.D.NextComposition().Should().BeTrue("Next bypasses Hold");
        s.RunUntil(d => d.State == ConductorState.Develop && d.ActiveComposition != "home");
        s.Diag!.Held.Should().BeTrue("Hold stays on");
        s.D.HoldComposition(false);
        s.Diag!.Held.Should().BeFalse();
    }

    // ── Motion's limits come from the look on stage ──────────────────────

    [Fact]
    public void MotionIsLimitedByTheStricterLook_whileStageBlendsBetweenTwo()
    {
        // A Character whose second Stage look has a lower ceiling (0.20) than Home's (0.32).
        var tight = WallAtmosphere.OpposingStage with
        {
            Name = "tight",
            Fixtures = WallAtmosphere.OpposingStage.Fixtures.ToDictionary(kv => kv.Key, kv => kv.Value with { Ceiling = 0.20f, MaxIntensity = 0.20f, MinIntensity = 0.12f }),
        };
        var ch = Wall with
        {
            Compositions = [Wall.Compositions[3] with { Stage = tight, Dwell = new DwellRange { MinSeconds = 40f, MaxSeconds = 50f } }],
            Home = Wall.Home with { Dwell = new DwellRange { MinSeconds = 20f, MaxSeconds = 25f } },
        };
        CharacterValidator.Validate(ch, VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe).Should().BeEmpty();

        var s = new Sim(seed: 8, character: ch);
        bool sawBlend = false; double lowestCeilingSeen = 1;
        for (int i = 0; i < 80000 && !sawBlend; i++)
        {
            s.Tick();
            if (i % 4 != 0 || s.D.StageLooks is not { Blending: true, Current: { } cur, Next: { } next }) continue;
            if (ReferenceEquals(cur, next)) continue;
            var limits = s.D.MotionLimits();
            foreach (var n in new[] { "WL", "WR" })
            {
                float expectedCeiling = MathF.Min(cur.Fixtures[n].Ceiling, next.Fixtures[n].Ceiling);
                limits.Fixtures[n].Ceiling.Should().Be(expectedCeiling);
                limits.Fixtures[n].MinIntensity.Should().Be(MathF.Max(cur.Fixtures[n].MinIntensity, next.Fixtures[n].MinIntensity));
                lowestCeilingSeen = Math.Min(lowestCeilingSeen, limits.Fixtures[n].Ceiling);
            }
            if (!ReferenceEquals(cur, next) && (cur.Name != next.Name)) sawBlend = cur.Name == "tight" || next.Name == "tight";
        }
        sawBlend.Should().BeTrue("a blend between Home and the tighter look was observed");
        lowestCeilingSeen.Should().BeApproximately(0.20, 1e-6);
    }

    [Fact]
    public void WithNoStageExecuted_MotionStillGetsTheProfileInForce_asBefore()
    {
        var s = new Sim(seed: 1);
        s.Run(5);
        var vibeStage = VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe.Stage;
        s.D.MotionLimits().Should().BeSameAs(vibeStage);
    }
}
