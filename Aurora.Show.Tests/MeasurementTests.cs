using Aurora.Audio;
using Aurora.Show.Tests.Measurement;

namespace Aurora.Show.Tests;

/// <summary>
/// The P0 measurement harness's own arithmetic, synthetic audio and recorder. These pin the instruments, not the lighting: a wrong proxy
/// would make every number in the P0 results meaningless. The 15-minute experiment itself is <see cref="Measurement.P0Runner"/> (opt-in).
/// </summary>
public sealed class MeasurementTests
{
    // ── Colour maths ─────────────────────────────────────────────────────

    [Fact]
    public void SrgbToLinear_andLStar_hitTheirAnchors()
    {
        Perceptual.SrgbToLinear(0f).Should().Be(0f);
        Perceptual.SrgbToLinear(1f).Should().BeApproximately(1f, 1e-5f);
        Perceptual.SrgbToLinear(0.5f).Should().BeApproximately(0.2140f, 1e-3f);
        Perceptual.LStar(0f).Should().Be(0f);
        Perceptual.LStar(1f).Should().BeApproximately(100f, 1e-3f);
        Perceptual.LStar(0.18f).Should().BeApproximately(49.5f, 0.2f, "18 % grey is about L* 50");
        Perceptual.Luma(1f, 1f, 1f).Should().BeApproximately(1f, 1e-4f);
    }

    [Fact]
    public void OkLab_whiteIsNeutral_blackIsZero_andDeltaEIsAMetric()
    {
        var (l, a, b) = Perceptual.OkLab(1f, 1f, 1f);
        (l, a, b).Should().Match<(float, float, float)>(t => Math.Abs(t.Item1 - 1f) < 1e-3f && Math.Abs(t.Item2) < 1e-3f && Math.Abs(t.Item3) < 1e-3f);
        Perceptual.OkLab(0f, 0f, 0f).Should().Be((0f, 0f, 0f));

        var red = Perceptual.OkLab(1f, 0f, 0f);
        var blue = Perceptual.OkLab(0f, 0f, 1f);
        Perceptual.DeltaE(red.L, red.A, red.B, red.L, red.A, red.B).Should().Be(0f);
        Perceptual.DeltaE(red.L, red.A, red.B, blue.L, blue.A, blue.B)
            .Should().BeApproximately(Perceptual.DeltaE(blue.L, blue.A, blue.B, red.L, red.A, red.B), 1e-6f).And.BeGreaterThan(0.4f);
    }

    [Fact]
    public void AThirtyDegreeHueStep_isAboutTheProvisionalColourThreshold()
    {
        // The threshold's definition: ΔE_ok of a 30° hue step at a mid chroma (~0.12).
        float C = 0.12f;
        float step = 2 * C * MathF.Sin(15f * MathF.PI / 180f);
        step.Should().BeApproximately(Thresholds.ColourDeltaE, 0.005f);
    }

    [Fact]
    public void HueHelpers_wrapCorrectly()
    {
        Perceptual.HueDistance(350f, 10f).Should().BeApproximately(20f, 1e-4f);
        Perceptual.HueDistance(10f, 350f).Should().BeApproximately(20f, 1e-4f);
        Perceptual.HueDistance(0f, 180f).Should().BeApproximately(180f, 1e-4f);
        Perceptual.HueDelta(350f, 10f).Should().BeApproximately(20f, 1e-4f);
        Perceptual.HueDelta(10f, 350f).Should().BeApproximately(-20f, 1e-4f);
        Perceptual.HueDegrees(0f, 1f).Should().BeApproximately(90f, 1e-3f);
        Perceptual.HueDegrees(-1f, -1e-6f).Should().BeApproximately(180f, 1e-3f);
    }

    // ── Synthetic audio ──────────────────────────────────────────────────

    [Fact]
    public void Steady120_isAPerfectLock_withBeatsBarsAndPhrases()
    {
        int beats = 0; var barsSeen = new SortedSet<int>(); int lastBeatInBar = 0;
        for (double t = 0.0; t < 20.0; t += 0.025)
        {
            var a = SyntheticAudio.At(AudioCondition.Steady120, t, 0.025)!;
            a.Rhythm.Reliability.Should().Be(RhythmReliability.Stable);
            a.Rhythm.Tempo.Should().Be(TempoState.Locked);
            a.Rhythm.Bpm.Bpm.Should().Be(120f);
            if (a.Rhythm.Beat.IsBeat) { beats++; lastBeatInBar = a.Rhythm.Beat.BeatInBar; }
            barsSeen.Add(a.Rhythm.Beat.BarIndex);
            a.Rhythm.Beat.Phase.Should().BeInRange(0f, 1f);
        }
        beats.Should().BeInRange(39, 40, "120 BPM is two beats a second");
        barsSeen.Max.Should().Be(9, "20 s = 40 beats = bars 0..9");
        SyntheticAudio.At(AudioCondition.Steady120, 33.0, 0.025)!.Rhythm.Beat.Phrase4Index.Should().Be(4, "bar 16 at 33 s → phrase 4");
        lastBeatInBar.Should().BeInRange(1, 4);
    }

    [Fact]
    public void LockLostRegained_dropsTheLock_forSixtySeconds_thenRelocksFromBarZero()
    {
        SyntheticAudio.At(AudioCondition.LockLostRegained, 100.0, 0.025)!.Rhythm.Tempo.Should().Be(TempoState.Locked);
        var lost = SyntheticAudio.At(AudioCondition.LockLostRegained, 260.0, 0.025)!;
        lost.Rhythm.Reliability.Should().Be(RhythmReliability.None);
        lost.Rhythm.Tempo.Should().Be(TempoState.Unlocked);
        var back = SyntheticAudio.At(AudioCondition.LockLostRegained, 300.1, 0.025)!;
        back.Rhythm.Tempo.Should().Be(TempoState.Locked);
        back.Rhythm.Beat.BarIndex.Should().Be(0, "a fresh lock restarts the bar count");
    }

    [Fact]
    public void VariableEnergy_driftsTempo_andMovesEnergy_inside_theirRanges()
    {
        float lo = float.MaxValue, hi = float.MinValue, eLo = float.MaxValue, eHi = float.MinValue;
        for (double t = 0; t < 400; t += 1.0)
        {
            var a = SyntheticAudio.At(AudioCondition.VariableEnergy, t, 0.025)!;
            lo = MathF.Min(lo, a.Rhythm.Bpm.Bpm); hi = MathF.Max(hi, a.Rhythm.Bpm.Bpm);
            eLo = MathF.Min(eLo, a.Energy.Overall); eHi = MathF.Max(eHi, a.Energy.Overall);
        }
        lo.Should().BeGreaterThanOrEqualTo(117.9f); hi.Should().BeLessThanOrEqualTo(126.1f);
        (hi - lo).Should().BeGreaterThan(5f);
        (eHi - eLo).Should().BeGreaterThan(0.4f);
        eLo.Should().BeGreaterThanOrEqualTo(0f); eHi.Should().BeLessThanOrEqualTo(1f);
    }

    [Fact]
    public void NoneIsNull_andSilentReportsSilence()
    {
        SyntheticAudio.At(AudioCondition.None, 5.0, 0.025).Should().BeNull();
        var s = SyntheticAudio.At(AudioCondition.Silent, 5.0, 0.025)!;
        (s.Quiet.IsSilent, s.Quiet.IsQuiet).Should().Be((true, true));
        s.Rhythm.Reliability.Should().Be(RhythmReliability.None);
    }

    // ── Analysis on hand-made records ────────────────────────────────────

    private static RunRecord Record(int samples, int units, Action<int, int, float[], float[]> fill, double interval = 0.25)
    {
        var r = new RunRecord
        {
            Scenario = "t", Audio = "t", SampleInterval = interval, Dt = 0.025, WarmupSeconds = 0, Samples = samples, Units = units,
            UnitNames = [.. Enumerable.Range(0, units).Select(i => $"U{i}")],
            Y = new float[samples * units], Lab = new float[samples * units * 3],
            ColorProgress = new float[samples], StageProgress = new float[samples], Estimate = new float[samples],
            PrimaryHue = new float[samples], SecondaryHue = new float[samples], Handover = new bool[samples],
        };
        for (int s = 0; s < samples; s++)
        {
            var y = new float[units]; var lab = new float[units * 3];
            fill(s, units, y, lab);
            Array.Copy(y, 0, r.Y, s * units, units); Array.Copy(lab, 0, r.Lab, s * units * 3, units * 3);
        }
        return r;
    }

    private static void Lit(float[] y, float[] lab, int k, float level, float hueDeg, float chroma = 0.12f)
    {
        y[k] = level;
        lab[k * 3] = 0.7f; lab[k * 3 + 1] = chroma * MathF.Cos(hueDeg * MathF.PI / 180f); lab[k * 3 + 2] = chroma * MathF.Sin(hueDeg * MathF.PI / 180f);
    }

    [Fact]
    public void Components_isolateColour_brightness_andSpatialChange()
    {
        var r = Record(3, 2, (s, u, y, lab) =>
        {
            switch (s)
            {
                case 0: Lit(y, lab, 0, 0.2f, 30); Lit(y, lab, 1, 0.2f, 30); break;
                case 1: Lit(y, lab, 0, 0.2f, 60); Lit(y, lab, 1, 0.2f, 60); break;    // hue +30°, same level
                case 2: Lit(y, lab, 0, 0.4f, 30); Lit(y, lab, 1, 0.1f, 30); break;    // same hue, different levels
            }
        });

        var hueOnly = Analysis.Components(r, 0, 1);
        hueOnly.Colour.Should().BeApproximately(0.062f, 0.005f);
        hueOnly.Lightness.Should().BeLessThan(1e-4f);
        hueOnly.Spatial.Should().BeLessThan(1e-4f);

        var levels = Analysis.Components(r, 0, 2);
        levels.Colour.Should().BeLessThan(1e-4f);
        levels.Lightness.Should().BeGreaterThan(5f);
        levels.Spatial.Should().BeApproximately(0.5f * (MathF.Abs(0.5f - 0.8f) + MathF.Abs(0.5f - 0.2f)), 1e-4f);
        Analysis.Components(r, 0, 0).Should().Be((0f, 0f, 0f));
    }

    [Fact]
    public void Components_treatADarkFrameAsBrightnessNotColour_andIgnoreSpatialWhenDark()
    {
        var r = Record(2, 2, (s, u, y, lab) => { if (s == 0) { Lit(y, lab, 0, 0.2f, 30); Lit(y, lab, 1, 0.2f, 200); } });
        var c = Analysis.Components(r, 0, 1);
        c.Colour.Should().Be(0f);
        c.Lightness.Should().BeGreaterThan(30f);
        c.Spatial.Should().Be(0f);
    }

    [Fact]
    public void Ripple_isPeakToPeakOverTheMean()
    {
        Analysis.Ripple([1f, 3f, 2f, 2f], 0, 3).Should().BeApproximately(1f, 1e-5f);          // (3−1)/2
        Analysis.Ripple([0f, 0f, 0f], 0, 2).Should().Be(0f);
        Analysis.Ripple([5f, 5f, 5f], 0, 2).Should().Be(0f);
    }

    [Fact]
    public void Windows_countStartsAndGlancePairs_correctly()
    {
        // 100 samples at 4 Hz, 20 s = 80 samples: starts 0..19.
        var r = Record(100, 1, (s, u, y, lab) => Lit(y, lab, 0, 0.2f, 30));
        var (glance, _, _, _, _, _) = Analysis.Windows(r, 0, 20.0);
        glance.Length.Should().Be(100 - 80);
        glance.Should().OnlyContain(x => x < 1e-3f, "a constant scene never changes");

        // Hue steps by 40° every sample after 10: every window straddles a change.
        var moving = Record(200, 1, (s, u, y, lab) => Lit(y, lab, 0, 0.2f, 20f + 5f * s));
        Analysis.Windows(moving, 0, 20.0).Glance.Should().OnlyContain(x => x > 1f);
    }

    [Fact]
    public void Summarise_reportsLongestLowInterval_andCoverage()
    {
        // 600 s: constant for the first 300 s, then a slow hue sweep. Low windows are those whose two ends are both in the constant part.
        int n = 2400;
        var r = Record(n, 1, (s, u, y, lab) => Lit(y, lab, 0, 0.2f, s < 1200 ? 30f : 30f + (s - 1200) * 1.0f));
        var sum = Analysis.Summarise(r);
        sum.M["window.count"].Should().Be(n - 80);
        sum.M["window.longestLowSec"].Should().BeApproximately(((1200 - 80) * 0.25), 20.0, "windows that end before the sweep begins");
        sum.M["window.pctAbove1"].Should().BeGreaterThan(30).And.BeLessThan(60);
        sum.M["compliance.forbiddenActiveTicks"].Should().Be(0);
        sum.M["bright.totalY.maxOverMin"].Should().BeApproximately(1.0, 1e-4, "a scene of constant level");
        sum.M["bright.lstarRange"].Should().BeApproximately(0.0, 1e-3);
    }

    [Fact]
    public void DominantPeriod_findsASineAndRejectsNoise()
    {
        var sine = Enumerable.Range(0, 1200).Select(i => (float)Math.Sin(2 * Math.PI * i * 0.25 / 12.0)).ToArray();
        var (period, strength) = Analysis.DominantPeriod(sine, 0.25, 3.0, 60.0);
        period.Should().BeApproximately(12.0, 0.6);
        strength.Should().BeGreaterThan(0.6);

        var rng = new Random(3);
        var noise = Enumerable.Range(0, 1200).Select(_ => (float)rng.NextDouble() - 0.5f).ToArray();
        Analysis.DominantPeriod(noise, 0.25, 3.0, 60.0).Period.Should().Be(0.0);
    }

    [Fact]
    public void Detrend_removesAConstantAndAnyRamp_butKeepsFastOscillation()
    {
        var c = Analysis.Detrend(Enumerable.Repeat(4f, 200).ToArray(), 40);
        c.Should().OnlyContain(x => Math.Abs(x) < 1e-4f);

        var osc = Enumerable.Range(0, 400).Select(i => 10f + (float)Math.Sin(i * 0.5)).ToArray();
        Analysis.Detrend(osc, 100).Skip(60).Take(200).Max().Should().BeGreaterThan(0.7f);
    }

    [Fact]
    public void Runs_countsBlendsDurationsAndCadence()
    {
        var progress = new float[400];
        foreach (int s in new[] { 40, 140, 240 }) for (int i = 0; i < 20; i++) progress[s + i] = 0.1f;     // 5 s blends starting every 25 s
        Analysis.Runs(progress, 0, 0.25, out var count, out var dur, out var gap);
        (count, dur, gap).Should().Be((3, 5.0, 25.0));
    }

    [Fact]
    public void Pct_andMeanStd_behave()
    {
        var x = new float[] { 1, 2, 3, 4, 5 };
        Analysis.Pct(x, 50).Should().Be(3); Analysis.Pct(x, 0).Should().Be(1); Analysis.Pct(x, 100).Should().Be(5);
        Analysis.Mean(x).Should().Be(3); Analysis.Std(x).Should().BeApproximately(Math.Sqrt(2), 1e-9);
    }

    // ── The recorder ─────────────────────────────────────────────────────

    [Fact]
    public void Recorder_isDeterministic_perSeed()
    {
        var a = Recorder.Run(Scenarios.ImmersiveGlow, AudioCondition.Steady120, 5, durationSeconds: 90, warmupSeconds: 10);
        var b = Recorder.Run(Scenarios.ImmersiveGlow, AudioCondition.Steady120, 5, durationSeconds: 90, warmupSeconds: 10);
        var c = Recorder.Run(Scenarios.ImmersiveGlow, AudioCondition.Steady120, 6, durationSeconds: 90, warmupSeconds: 10);
        a.Hash.Should().Be(b.Hash);
        a.Y.Should().Equal(b.Y);
        a.Hash.Should().NotBe(c.Hash, "a different seed is a different show");
    }

    [Fact]
    public void Measuring_doesNotChangeTheShow()
    {
        // Two directors, same seed and script; one is also asked for BuildStatus and GetCurrentPalette every tick (what the recorder does).
        // Their composed output must be identical.
        var rig = RigDefinition.CreateDefaultRig();
        var plain = new ShowDirector(rig, 9); var observed = new ShowDirector(rig, 9);
        plain.SetVibeFromAnyPhase("ImmersiveGlow"); observed.SetVibeFromAnyPhase("ImmersiveGlow");
        var t0 = new DateTimeOffset(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);

        for (int i = 0; i < 1200; i++)
        {
            double t = i * 0.025;
            var audio = SyntheticAudio.At(AudioCondition.VariableEnergy, t, 0.025);
            var ctx = new ShowContext { Now = t0.AddTicks((long)(t * TimeSpan.TicksPerSecond)), Audio = audio };
            var x = plain.Tick(ctx); var y = observed.Tick(ctx);
            _ = observed.BuildStatus(audio); _ = observed.GetCurrentPalette();
            foreach (var f in rig.Fixtures)
            {
                x.Fixtures[f.Id].Dimmer.Should().Be(y.Fixtures[f.Id].Dimmer, $"tick {i} {f.Name}");
                x.Fixtures[f.Id].Color.Should().Be(y.Fixtures[f.Id].Color);
            }
        }
    }

    [Fact]
    public void EveryControlCandidate_keepsTheLoungeIdentity_andItsFixtureLimits()
    {
        Scenarios.Candidates.Select(c => c.Id).Should().OnlyHaveUniqueItems();
        foreach (var c in Scenarios.Candidates)
        {
            c.Saturation.Should().BeInRange(0.55f, 0.80f, c.Id);
            c.Depth.Should().BeLessThanOrEqualTo(0.35f, c.Id);

            var o = c.ToOverrides();
            o.Stage!.Fixtures.Keys.Should().BeEquivalentTo(new[] { "WL", "WR" }, c.Id);
            o.Stage.Fixtures.Values.Should().OnlyContain(f => f.Enabled && f.MaxIntensity <= ControlConfig.Cap && f.Ceiling <= ControlConfig.Cap);
            o.Stage.Budget.Should().BeNull();
            o.Effects.Should().BeSameAs(EffectsProfiles.Standard);
            o.Transition!.StageCadence.Should().NotBeNull("Colour and Stage always run on independent cadences in the control");
        }
    }

    [Fact]
    public void AControlRun_touchesOnlyWLandWR_activatesNoEffects_andNeverSnaps()
    {
        foreach (var c in new[] { Scenarios.Candidates[0], Scenarios.Candidates.First(x => x.Id == "m-anti"), Scenarios.Candidates.First(x => x.Id == "m-music") })
        {
            var rec = Recorder.Run(c.ToScenario("control", "Control", ""), AudioCondition.VariableEnergy, 1, durationSeconds: 150, warmupSeconds: 30);
            rec.ForbiddenActiveTicks.Should().Be(0, c.Id);
            rec.EffectTicks.Should().Be(0, c.Id);
            rec.MaxDimmer.Should().BeLessThanOrEqualTo(ControlConfig.Cap + 1e-4f, c.Id);
            rec.SnapTicks.Should().Be(0, c.Id);
            var participating = Enumerable.Range(0, rec.Units).Where(k => Enumerable.Range(0, rec.Samples).Any(s => rec.Y[s * rec.Units + k] > 1e-3f)).Select(k => rec.UnitNames[k]);
            participating.Should().BeEquivalentTo(new[] { "WL", "WR" }, c.Id);
        }
    }
}
