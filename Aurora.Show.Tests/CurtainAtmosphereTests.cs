namespace Aurora.Show.Tests;

/// <summary>
/// S5b — Curtain Atmosphere inside the real <see cref="ShowDirector"/>: participation on the RigIntent of broader Vibes, that gestures lay over the curtain and
/// never cut it, and how operator events behave while a composition is waiting for a look.
/// </summary>
public sealed class CurtainAtmosphereTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static Character Curtain => CurtainAtmosphere.Character;
    private static FixtureInstance Fx(string name) => Rig.Fixtures.Single(f => f.Name == name);
    private static readonly FixtureInstance Bar = Rig.Fixtures.Single(f => f.ProfileId == FixtureProfileStore.PixelBarProfileId);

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
        internal void RunUntil(Func<ConductorDiagnostics, bool> done, double max = 1500) { for (double t = 0; t < max && !(Diag is { } d && done(d)); t += 0.1) Run(0.1); }
    }

    private static IEnumerable<FixtureInstance> Foreign => Rig.Fixtures.Where(f => RoomBrightnessModel.Governs(f) && f.Name is not ("WL" or "WR" or "Pixel Bar"));
    private static bool AnyForeignActive(RigIntent i) => Foreign.Any(f => i.Fixtures[f.Id].IsActive && i.Fixtures[f.Id].Dimmer > 0f);

    // ── Participation ────────────────────────────────────────────────────

    [Theory]
    [InlineData("ImmersiveGlow")] [InlineData("ColorContrast")] [InlineData("MusicalUndercurrent")] [InlineData("LivingGradient")]
    public void OnlyTheTwoWallsAndTheBarGlow_onAnyVibe(string vibe)
    {
        var s = new Sim(vibe: vibe);
        s.Run(30);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Curtain });
        s.Run(60);
        for (int i = 0; i < 24000; i++)
        {
            var intent = s.Tick();
            AnyForeignActive(intent).Should().BeFalse($"{vibe} tick {i}");
        }
        var final = s.Tick();
        foreach (var n in new[] { "WL", "WR", "Pixel Bar" }) final.Fixtures[Fx(n).Id].IsActive.Should().BeTrue($"{vibe}: {n} is lit");
    }

    [Fact]
    public void AllEightZonesAreUsed_andTheGestureNeverCutsTheCurtainToBlack()
    {
        var s = new Sim(seed: 4, character: Curtain);
        s.Run(60);
        var zonesLit = new bool[8]; float minWall = 1f, minBar = 1f;
        for (int i = 0; i < 36000; i++)
        {
            var intent = s.Tick();
            var bar = intent.Fixtures[Bar.Id];
            bar.IsActive.Should().BeTrue();
            minBar = MathF.Min(minBar, bar.Dimmer);
            for (int z = 0; z < 8; z++) if (bar.SegmentColors is { } seg && RoomBrightnessModel.Luma(seg[z]) > 0.05f) zonesLit[z] = true;
            foreach (var n in new[] { "WL", "WR" }) { var w = intent.Fixtures[Fx(n).Id]; w.IsActive.Should().BeTrue($"{n} tick {i}: Floor background, never a Dark cut"); minWall = MathF.Min(minWall, w.Dimmer); }
        }
        zonesLit.Should().OnlyContain(b => b, "every zone of the bar shows light at some time");
        minWall.Should().BeGreaterThanOrEqualTo(0.18f - 1e-4f, "walls never below their floor");
        minBar.Should().BeGreaterThanOrEqualTo(0.50f - 1e-4f, "the bar never below its floor");
    }

    [Fact]
    public void WithNoGestureVisible_theBarIsExactlyTheRampBetweenTheWallsColours()
    {
        var s = new Sim(seed: 5, character: Curtain);
        int checkedTicks = 0;
        for (int i = 0; i < 40000; i++)
        {
            var intent = s.Tick();
            if (i % 8 != 0 || s.Diag is not { State: ConductorState.Rest, Presence: 0f } d || d.AwaitingLooks != ConductorEngines.None) continue;
            var pal = s.D.GetCurrentPalette()!.Value.Palette;
            var seg = intent.Fixtures[Bar.Id].SegmentColors!;
            for (int z = 0; z < 8; z++)
            {
                var expected = RgbColor.Lerp(pal.Primary, pal.Secondary, z / 7f);
                (MathF.Abs(seg[z].R - expected.R) + MathF.Abs(seg[z].G - expected.G) + MathF.Abs(seg[z].B - expected.B)).Should().BeLessThan(0.03f, $"tick {i} zone {z}");
            }
            checkedTicks++;
        }
        checkedTicks.Should().BeGreaterThan(20, "the check ran at presence 0 several times");
    }

    // ── Operator events while a composition waits for a look ─────────────

    private static bool Waiting(ConductorDiagnostics d) => d.State == ConductorState.Rest && d.AwaitingLooks != ConductorEngines.None;

    private static Sim WaitingForALook(int seed = 6)
    {
        var s = new Sim(seed: seed, character: Curtain);
        s.RunUntil(d => d.State == ConductorState.Develop);
        for (int tries = 0; tries < 12 && !(s.Diag is { } d && Waiting(d) && d.ActiveComposition is "answer" or "gather" or "breath"); tries++)
        {
            s.RunUntil(d => d.State == ConductorState.Develop);
            s.D.NextComposition();
            s.RunUntil(d => Waiting(d) || d.State == ConductorState.Develop, 200);
            if (s.Diag is { } x && x.State == ConductorState.Develop) continue;
        }
        s.Diag!.AwaitingLooks.Should().NotBe(ConductorEngines.None, "reached a composition that waits for a look");
        return s;
    }

    [Fact]
    public void WhileWaiting_NextIsRefused_HoldAppliesAfterwards_andAFreshVibeStartsClean()
    {
        var s = WaitingForALook();
        s.D.NextComposition().Should().BeFalse();
        s.D.HoldComposition(true).Should().BeTrue();
        s.RunUntil(d => d.State == ConductorState.Develop);
        var held = s.Diag!.ActiveComposition;
        s.Run(300);
        s.Diag!.ActiveComposition.Should().Be(held, "held once it arrived");
        s.D.HoldComposition(false);

        var w = WaitingForALook(7);
        w.D.SetVibe("ColorContrast");
        var d2 = w.Diag!;
        d2.ActiveComposition.Should().Be("home"); d2.History.Should().Equal(new[] { "home" }); d2.LookRequested.Should().BeFalse();
        w.Status.ActiveVibeName.Should().Be("ColorContrast");
    }

    [Fact]
    public void AnOverrideWhileWaiting_suspends_andClearingResumesFromHomeWithNoStaleRequest()
    {
        var s = WaitingForALook(8);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Curtain, Motion = MotionProfiles.Pulsation });
        s.Diag!.State.Should().Be(ConductorState.Suspended);
        s.Run(30);
        s.D.ClearProfileOverrides();
        var d = s.Diag!;
        d.State.Should().Be(ConductorState.Rest); d.ActiveComposition.Should().Be("home"); d.Presence.Should().Be(0f); d.LookRequested.Should().BeFalse();
        s.RunUntil(x => x.State == ConductorState.Develop);
        s.Diag!.Presence.Should().Be(1f);
    }

    [Fact]
    public void AnEffectsOverride_neverSuspendsIt_andTheBarStaysOnTheConductor()
    {
        var s = new Sim(seed: 9, character: Curtain);
        s.Run(90);
        s.D.SetProfileOverrides(new ProfileOverrides { Character = Curtain, Effects = EffectsProfiles.LaserDimension });
        s.Run(120);
        s.Diag!.State.Should().NotBe(ConductorState.Suspended);
        AnyForeignActive(s.Tick()).Should().BeFalse();
    }

    // ── The bar's limits come from the look on stage ─────────────────────

    [Fact]
    public void MotionIsLimitedByTheStricterLook_includingTheBar()
    {
        var tightRules = CurtainAtmosphere.OpposingStage.Fixtures.ToDictionary(kv => kv.Key,
            kv => kv.Key == "Pixel Bar" ? kv.Value with { MinIntensity = 0.45f, MaxIntensity = 0.60f, Ceiling = 0.60f } : kv.Value);
        var tight = CurtainAtmosphere.OpposingStage with { Name = "tight", Fixtures = tightRules };
        var breath = Curtain.Compositions.Single(c => c.Id == "breath") with { Stage = tight, Dwell = new DwellRange { MinSeconds = 40f, MaxSeconds = 50f } };
        var ch = Curtain with
        {
            Compositions = [.. Curtain.Compositions.Where(c => c.Id != "breath"), breath],
            Home = Curtain.Home with { Dwell = new DwellRange { MinSeconds = 20f, MaxSeconds = 25f } },
        };
        CharacterValidator.Validate(ch, VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe).Should().BeEmpty("a tighter bar is allowed; a looser one would not be");

        var s = new Sim(seed: 3, character: ch);
        bool sawBlend = false;
        for (int i = 0; i < 120000 && !sawBlend; i++)
        {
            s.Tick();
            if (i % 4 != 0 || s.D.StageLooks is not { Blending: true, Current: { } cur, Next: { } next } || ReferenceEquals(cur, next)) continue;
            if (cur.Name != "tight" && next.Name != "tight") continue;
            var limits = s.D.MotionLimits();
            limits.Fixtures["Pixel Bar"].Ceiling.Should().Be(0.60f);
            limits.Fixtures["Pixel Bar"].MinIntensity.Should().Be(0.50f);
            sawBlend = true;
        }
        sawBlend.Should().BeTrue("a blend between Home and the tighter look was observed");
    }

    [Fact]
    public void TheLoosestBarVariantIsRejected_byTheValidator()
    {
        var loose = CurtainAtmosphere.OpposingStage with
        {
            Name = "loose",
            Fixtures = CurtainAtmosphere.OpposingStage.Fixtures.ToDictionary(kv => kv.Key, kv => kv.Key == "Pixel Bar" ? kv.Value with { Ceiling = 0.9f, MaxIntensity = 0.9f } : kv.Value),
        };
        var ch = Curtain with { Compositions = [Curtain.Compositions[0] with { Stage = loose }, .. Curtain.Compositions.Skip(1)] };
        CharacterValidator.Validate(ch, VibeCatalog.FindAnyPhase("ImmersiveGlow")!.Value.Vibe).Should().Contain(e => e.Contains("Pixel Bar") && e.Contains("exceeds"));
    }
}
