using Aurora.Audio;

namespace Aurora.Show.Tests;

/// <summary>
/// Sunset V1 after its first physical review: the quiet-suppression defect that froze every Timer-mode Vibe in a
/// quiet room, and the corrections to the Vibes whose fixtures did not tell one story. Runs with seed 1 and a
/// 33 ms tick, like <see cref="CatalogV1Tests"/>.
/// </summary>
public sealed class SunsetRefinementTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    // A room with nobody playing music: what the live audio service reports on a quiet afternoon.
    private static readonly AudioSnapshot SilentRoom =
        new() { Quiet = new QuietState { IsSilent = true, IsQuiet = true, Duration = 60f } };

    private static FixtureInstance Fx(string name) => Rig.Fixtures.Single(f => f.Name == name);

    private static ShowDirector Start(string vibe)
    {
        var d = new ShowDirector(Rig, 1);
        d.SetVibeFromAnyPhase(vibe);
        return d;
    }

    private static IEnumerable<RigIntent> Run(ShowDirector d, int ticks, AudioSnapshot? audio = null, int from = 0)
    {
        for (int i = from; i < from + ticks; i++)
            yield return d.Tick(new ShowContext { Now = T0.AddMilliseconds(i * 33L), Audio = audio });
    }

    private static float Luma(RgbColor c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;

    /// <summary>Total variation of one fixture's colour over a run — zero means the colour never moved.</summary>
    private static float ColourTravel(ShowDirector d, string fixture, int ticks, AudioSnapshot? audio, int from)
    {
        var id = Fx(fixture).Id;
        RgbColor? last = null;
        float travel = 0f;
        foreach (var intent in Run(d, ticks, audio, from))
        {
            var c = intent.Fixtures[id].Color;
            if (last is { } l) travel += Math.Abs(l.R - c.R) + Math.Abs(l.G - c.G) + Math.Abs(l.B - c.B);
            last = c;
        }
        return travel;
    }

    private static ulong Fingerprint(RigIntent intent)
    {
        ulong h = 14695981039346656037UL;
        void Mix(float f) { h ^= (ulong)BitConverter.SingleToInt32Bits(f) & 0xFFFFFFFFUL; h *= 1099511628211UL; }
        foreach (var fixture in Rig.Fixtures)
        {
            var fi = intent.Fixtures[fixture.Id];
            Mix(fi.IsActive ? 1f : 0f); Mix(fi.Dimmer); Mix(fi.Color.R); Mix(fi.Color.G); Mix(fi.Color.B);
            if (fi.SegmentColors is { } seg) foreach (var c in seg) { Mix(c.R); Mix(c.G); Mix(c.B); }
        }
        return h;
    }

    // ── Quiet suppression (shared engine) ───────────────────────────────────────

    [Theory]
    [InlineData("ImmersiveGlow")]
    [InlineData("ColorContrast")]
    [InlineData("LivingGradient")]
    [InlineData("IslandsOfLight")]
    [InlineData("BreathingAtmosphere")]
    [InlineData("CurtainSerenity")]
    [InlineData("TheInvitation")]
    public void TimerVibes_keepMoving_inASilentRoom(string vibe)
    {
        // Once the quiet window (3 s) had passed, a silent input used to stop every Timer look from starting.
        var quiet = Start(vibe);
        var open  = Start(vibe);
        var a = Run(quiet, 3000, SilentRoom).Select(Fingerprint).ToList();
        var b = Run(open,  3000, null).Select(Fingerprint).ToList();
        a.Should().Equal(b, "silence changes nothing for a profile that needs no music");
    }

    [Fact]
    public void TimerVibe_actuallyEvolves_inASilentRoom()
    {
        var d = Start("ImmersiveGlow");
        _ = Run(d, 60 * 30, SilentRoom).Last();   // past the handover blend
        ColourTravel(d, "WL", 600 * 30, SilentRoom, 60 * 30).Should().BeGreaterThan(0.5f);
    }

    [Fact]
    public void MusicVibe_stillHolds_whenTheMusicStops()
    {
        // Quiet suppression is a music rule: Musical Undercurrent keeps its look in a silent room.
        var d = Start("MusicalUndercurrent");
        _ = Run(d, 60 * 30, SilentRoom).Last();
        ColourTravel(d, "WL", 600 * 30, SilentRoom, 60 * 30).Should().Be(0f);
    }

    [Fact]
    public void ATimerProfile_clearsAHoldLeftByAMusicProfile()
    {
        var engine = new TransitionEngine(new Random(1));
        var music  = TransitionProfiles.Undertow;
        engine.SetProfile(music);
        for (int i = 0; i < 300; i++) engine.Evaluate(music, SilentRoom, 0.033f, 1f);   // held

        var timer = TransitionProfiles.Meander;
        engine.SetProfile(timer);
        bool began = false;
        for (int i = 0; i < 3000 && !began; i++)
        {
            engine.Evaluate(timer, SilentRoom, 0.033f, 1f);
            began = engine.IsTransitioning;
        }
        began.Should().BeTrue("the Timer profile is not bound by the earlier Music hold");
    }

    // ── Sunset corrections ───────────────────────────────────────────────────────

    [Fact]
    public void ImmersiveGlow_turnsColourOver_fasterThanTide_butStillSlowly()
    {
        var meander = TransitionProfiles.Meander;
        meander.Mode.Should().Be(TransitionTriggerMode.Timer);
        meander.Timer.MinSeconds.Should().BeLessThan(TransitionProfiles.Tide.Timer.MinSeconds);
        meander.Timer.MinSeconds.Should().BeGreaterThanOrEqualTo(20f, "a lounge look still holds for a while");
        meander.StageCadence.Should().NotBeNull();
        meander.StageCadence!.Timer.MinSeconds.Should().Be(TransitionProfiles.Tide.StageCadence!.Timer.MinSeconds);
        SunsetVibes.All.Single(v => v.Name == "ImmersiveGlow").Transition.Should().BeSameAs(meander);
    }

    [Fact]
    public void LivingGradient_barIsAnchoredToWlAndWr_throughoutTheEvolution()
    {
        // WL wears Primary, WR Secondary; the bar is a still Primary→Secondary ramp, so its ends are theirs. (Zone 1 is
        // assumed to be the bar's left end; that orientation is a Pass A calibration question.)
        var d   = Start("LivingGradient");
        var wl  = Fx("WL").Id; var wr = Fx("WR").Id; var bar = Fx("Pixel Bar").Id;
        int sampled = 0, i = 0;
        foreach (var intent in Run(d, 400 * 30))
        {
            if (++i % 450 != 0) continue;
            var seg = intent.Fixtures[bar].SegmentColors!;
            Near(seg[0], intent.Fixtures[wl].Color);
            Near(seg[7], intent.Fixtures[wr].Color);
            sampled++;
        }
        sampled.Should().BeGreaterThan(20);

        static void Near(RgbColor a, RgbColor b)
        {
            Math.Abs(a.R - b.R).Should().BeLessThan(0.02f);
            Math.Abs(a.G - b.G).Should().BeLessThan(0.02f);
            Math.Abs(a.B - b.B).Should().BeLessThan(0.02f);
        }
    }

    [Fact]
    public void LivingGradient_barRampIsStill_soTheOnlyMovementIsTheEvolvingPalette()
    {
        MotionProfiles.GradientSpan.PixelBar!.Base.DriftSeconds.Should().Be(0f);
        MotionProfiles.GradientSpan.PixelBar!.Base.RoleC.Should().BeNull("a third colour belongs to no wash");
    }

    [Fact]
    public void CurtainSerenity_isLedByTheBar_theOnlyFixtureThatLightsTheCurtain()
    {
        var d = Start("CurtainSerenity");
        _ = Run(d, 3000).Last();
        var last = Run(d, 30, from: 3000).Last();
        float bar = last.Fixtures[Fx("Pixel Bar").Id].Dimmer;
        float wl  = last.Fixtures[Fx("WL").Id].Dimmer;
        float wr  = last.Fixtures[Fx("WR").Id].Dimmer;
        bar.Should().BeGreaterThan(wl * 2f);
        bar.Should().BeGreaterThan(wr * 2f);
        wl.Should().BeGreaterThan(0f, "the side walls are kept from going black");
    }

    [Fact]
    public void TheInvitation_spotIsTheFocalPoint_andTheTBarsOnlySupportIt()
    {
        var d = Start("TheInvitation");
        _ = Run(d, 3000).Last();
        float spotMin = 9f, spotMax = 0f, tbarMax = 0f;
        foreach (var intent in Run(d, 60 * 30, from: 3000))
        {
            float spot = intent.Fixtures[Fx("Spot").Id].Dimmer;
            spotMin = Math.Min(spotMin, spot); spotMax = Math.Max(spotMax, spot);
            foreach (var n in new[] { "L1", "L2", "R1", "R2" })
                tbarMax = Math.Max(tbarMax, intent.Fixtures[Fx(n).Id].Dimmer);
            intent.Fixtures[Fx("WL").Id].Dimmer.Should().BeLessThan(0.1f, "the backdrop recedes");
        }
        spotMin.Should().BeGreaterThan(tbarMax, "the Spot, even at the bottom of its swell, is above every T-bar");
        (spotMax - spotMin).Should().BeGreaterThan(0.08f, "the swell reaches the Spot too");
    }

    [Fact]
    public void BreathingAtmosphere_tBarsBreatheInAntiphase_andNoLouderThanTheBackdrop()
    {
        var d = Start("BreathingAtmosphere");
        _ = Run(d, 3000).Last();
        var wl = new List<float>(); var l1 = new List<float>(); var l1Luma = new List<float>(); var wlLuma = new List<float>();
        foreach (var intent in Run(d, 18 * 30, from: 3000))
        {
            var w = intent.Fixtures[Fx("WL").Id]; var t = intent.Fixtures[Fx("L1").Id];
            wl.Add(w.Dimmer); l1.Add(t.Dimmer);
            wlLuma.Add(w.Dimmer * Luma(w.Color)); l1Luma.Add(t.Dimmer * Luma(t.Color));
        }
        Correlation(wl, l1).Should().BeLessThan(-0.95f);
        (wl.Max() - wl.Min()).Should().BeGreaterThan(0.15f, "depth survives the Stage band");
        l1Luma.Average().Should().BeLessThanOrEqualTo(wlLuma.Average() * 1.15f,
            "the paler Secondary on the T-bars is not allowed to out-shine the Primary backdrop");

        static float Correlation(List<float> a, List<float> b)
        {
            float ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
            for (int i = 0; i < a.Count; i++) { sab += (a[i] - ma) * (b[i] - mb); saa += (a[i] - ma) * (a[i] - ma); sbb += (b[i] - mb) * (b[i] - mb); }
            return sab / MathF.Sqrt(saa * sbb);
        }
    }
}
