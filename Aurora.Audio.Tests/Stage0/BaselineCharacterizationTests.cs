using System.Reflection;
using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;
using Aurora.Audio.Processing;

namespace Aurora.Audio.Tests.Stage0;

/// <summary>
/// BASELINE CHARACTERIZATION of the defects found in the Audio audit, measured through the production pipeline.
/// These tests pass today because they assert the CURRENT (defective) behaviour. They exist to make each defect
/// reproducible and to fail loudly — at which point they should be flipped, not deleted — the moment a fix changes
/// the behaviour. Each carries the trait Stage0=Characterization and says what to change when it is fixed.
/// </summary>
[Trait("Stage0", "Characterization")]
public class BaselineCharacterizationTests
{
    private static readonly Scenario Full128 = Scenarios.FourOnFloor(128, full: true, seconds: 25);

    // ── D1: shared-array corruption ────────────────────────────────────────

    [Fact]
    public void D1_SnareHatAndImpact_NeverFire_ThroughTheProductionPipeline()
    {
        // FLIP WHEN FIXED: snare and hat recall should be high; assert Snares > 0 and Hats > 0.
        var r = ReplayRunner.Run(Full128, PacketPlan.Ideal);
        int kicks = r.Frames.Count(f => f.Snapshot.Energy.Percussion?.IsKick == true);
        int snares = r.Frames.Count(f => f.Snapshot.Energy.Percussion?.IsSnare == true);
        int hats = r.Frames.Count(f => f.Snapshot.Energy.Percussion?.IsHiHat == true);
        int impacts = r.Frames.Count(f => f.Snapshot.Energy.Percussion?.IsImpact == true);

        Full128.Truth.Events.Count(e => e.Kind == DrumKind.Snare).Should().BeGreaterThan(20);
        Full128.Truth.Events.Count(e => e.Kind == DrumKind.Hat).Should().BeGreaterThan(20);
        kicks.Should().BeGreaterThan(5, "the kick path does not use the aliased array");
        snares.Should().Be(0);
        hats.Should().Be(0);
        impacts.Should().Be(0);
    }

    [Fact]
    public void D1_Cause_PercussionDetectorKeepsAReferenceToTheAnalysersBuffer()
    {
        // The detector's own logic works when each frame arrives in a fresh array...
        int snareFresh = RunSnareBursts(shareBuffer: false);
        // ...and never fires when, as in production, every frame is the same buffer that EnergyAnalyser rewrites in place.
        int snareShared = RunSnareBursts(shareBuffer: true);

        snareFresh.Should().BeGreaterThan(3, "with distinct arrays the mid-band bursts are detected as snares");
        snareShared.Should().Be(0, "previous-frame magnitudes are the same array as the current ones, so mid/high flux is always 0");
    }

    private static int RunSnareBursts(bool shareBuffer)
    {
        const int fs = 48000;
        var det = new PercussionDetector(fs, 2048, 512);
        var shared = new float[1024];
        int snares = 0;
        for (int i = 0; i < 120; i++)
        {
            var mags = shareBuffer ? shared : new float[1024];
            Array.Fill(mags, 0.001f);
            if (i % 10 == 5)                                   // a broadband mid-band burst every 10 frames (~107 ms)
                for (int b = 43; b < 172; b++) mags[b] = 0.5f;
            var res = det.Process(mags, bassFlux: 0.01f, spectralFlux: 0.5f, zcrRate: 0.3f, timestamp: ReplayResult.T0 + TimeSpan.FromSeconds(i * 512.0 / fs), isSilent: false);
            if (res?.IsSnare == true) snares++;
        }
        return snares;
    }

    // ── D2: one-frame flags versus polling consumers ───────────────────────

    [Fact]
    public void D2_OneFrameFlags_AreMostlyMissedByPollingConsumers_ButCountersAreNot()
    {
        // FLIP WHEN FIXED: the future contract must deliver 100% to a sequenced consumer at any rate.
        var kick = Scenarios.FourOnFloor(128, full: false, seconds: 30);
        var run = ReplayRunner.Run(kick, PacketPlan.Ideal);

        var show = ConsumerSim.Observe(ConsumerProfile.Show30, run);
        var dmx = ConsumerSim.Observe(ConsumerProfile.Dmx44, run);
        double showBeat = show.Flags.First(f => f.Flag == "Beat.IsBeat").SeenPct;
        double dmxBeat = dmx.Flags.First(f => f.Flag == "Beat.IsBeat").SeenPct;

        showBeat.Should().BeLessThan(0.45, "a 30 Hz poller reads about one hop in three");
        dmxBeat.Should().BeLessThan(0.70);
        dmxBeat.Should().BeGreaterThan(showBeat);
        show.BeatCountDeltaSeenPct.Should().BeGreaterThan(0.95, "BeatCount is cumulative and loses nothing");
    }

    [Fact]
    public void D2_UnderBatchedCapture_OnlyTheLastHopOfACallbackIsEverVisible()
    {
        var run = ReplayRunner.Run(Full128, PacketPlan.NaudioDefault);
        var show = ConsumerSim.Observe(ConsumerProfile.Show30, run);
        show.Flags.First(f => f.Flag == "Beat.IsBeat").SeenPct.Should().BeLessThan(0.30);
        show.Flags.First(f => f.Flag == "Beat.IsBarBoundary").SeenPct.Should().BeLessThan(0.30);
    }

    // ── D3: published BPM versus the emitted beat grid ─────────────────────

    [Fact]
    public void D3_PublishedBpm_DisagreesWithTheBeatsActuallyEmitted_WhileTheTempoChanges()
    {
        // FLIP WHEN FIXED: Mismatch should be ~0 whenever Reliability >= Approximate.
        var s = Scenarios.Ramp(120, 140);
        var m = Metrics.Evaluate(s, ReplayRunner.Run(s, PacketPlan.Ideal));
        m.Bpm.ImpliedVsPublishedMismatchPct.Should().BeGreaterThan(0.20);
    }

    [Fact]
    public void D3_PhaseWrapsWithoutAnIsBeat_ExistDuringBreakdowns()
    {
        // Show's MusicalClock fires a beat on any phase decrease; these are beats Audio did not report.
        var s = Scenarios.Breakdown(hatsContinue: false);
        var m = Metrics.Evaluate(s, ReplayRunner.Run(s, PacketPlan.Ideal));
        m.Bpm.PhaseWrapsWithoutBeat.Should().BeGreaterThan(5);
    }

    // ── D4: reacquisition ──────────────────────────────────────────────────

    [Theory]
    [InlineData(120, 150)]
    [InlineData(128, 174)]
    [InlineData(128, 100)]
    public void D4_AfterAnAbruptLargeTempoChange_TheNewTempoIsNeverPublished(double from, double to)
    {
        // FLIP WHEN FIXED: re-acquisition should complete within seconds.
        var s = Scenarios.Step(from, to);
        var m = Metrics.Evaluate(s, ReplayRunner.Run(s, PacketPlan.Ideal));
        m.Bpm.Reacquisition.Should().ContainSingle();
        m.Bpm.Reacquisition[0].ReacquireS.Should().BeNull($"{from} → {to}: no sustained correct tempo within {s.Seconds - m.Bpm.Reacquisition[0].AtS:0} s");
    }

    // ── D5: stale snapshots ────────────────────────────────────────────────

    [Fact]
    public void D5_AfterACaptureInterruption_LatestKeepsTheLastSnapshot_WithNoSignalThatItIsStale()
    {
        // Baseline (legacy ingestion) of the defect. Stage 1 FLIPPED the last assertion: the members now exist (AudioSnapshot.Availability/Epoch/ProducedAt,
        // AudioStatus.Availability/Epoch). The behaviour of the new ingestion across the same interruption is tested in Stage1/.
        var run = ReplayRunner.Run(Full128, PacketPlan.Ideal.WithInterruptions(new Interruption(12, 5)));
        run.Frames.Count(f => f.ArrivalSeconds > 12.05 && f.ArrivalSeconds < 17).Should().Be(0, "nothing is published during the interruption");

        var consumer = ConsumerSim.Observe(new ConsumerProfile("Show", 30), run);
        consumer.MaxSnapshotAgeMs.Should().BeGreaterThan(4500, "the consumer keeps reading a ~5 s old snapshot");

        var names = typeof(AudioSnapshot).GetProperties().Select(p => p.Name)
            .Concat(typeof(QualityState).GetProperties().Select(p => p.Name))
            .Concat(typeof(AudioStatus).GetProperties().Select(p => p.Name)).ToList();
        names.Should().Contain("Availability").And.Contain("Epoch").And.Contain("ProducedAt");
    }

    // ── D6: spectral window ────────────────────────────────────────────────

    [Fact]
    public void D6_TheAnalysisWindowIsOneHopWide_NotTheStated2048Samples()
    {
        // FLIP WHEN FIXED: production width should approach the reference width; two tones 60 Hz apart should resolve.
        var r = FftProbe.Measure(48000);
        r.ProductionPeakWidthHz.Should().BeGreaterThan(3 * r.ReferencePeakWidthHz);
        r.ReferencePeaksFor100And160Hz.Should().Be(2);
        r.ProductionPeaksFor100And160Hz.Should().Be(1, "a 10.7 ms window cannot separate 100 Hz and 160 Hz");
        r.Production80HzSubBass.Should().BeGreaterThan(r.Production80HzBass, "an 80 Hz tone is attributed more to the 20-60 Hz band than to 60-250 Hz");
        r.Production1kHzMid.Should().BeLessThan(0.1, "named-band values are nowhere near the documented 'full-scale sine = 1.0'");
    }

    // ── D7: callback timestamps ────────────────────────────────────────────

    [Fact]
    public void D7_HopsShareTheCallbackTimestamp_AndBeatTimingDegradesWithBatching()
    {
        // FLIP WHEN FIXED: timestamps derive from sample positions; timing should not depend on packetisation.
        var ideal = ReplayRunner.Run(Full128, PacketPlan.Ideal);
        var batched = ReplayRunner.Run(Full128, PacketPlan.NaudioDefault);

        int shared = 0;
        for (int i = 1; i < batched.Frames.Count; i++)
            if (batched.Frames[i].Snapshot.CapturedAt == batched.Frames[i - 1].Snapshot.CapturedAt) shared++;
        (shared / (double)(batched.Frames.Count - 1)).Should().BeGreaterThan(0.70);

        var mi = Metrics.Evaluate(Full128, ideal);
        var mb = Metrics.Evaluate(Full128, batched);
        mb.Beat.ResidualMadMs.Should().BeGreaterThan(3 * mi.Beat.ResidualMadMs);
        mb.Kinds[0].TimestampOffsetMedianMs.Should().BeGreaterThan(15, "events are reported on average a callback late");
    }

    // ── other measured weaknesses ──────────────────────────────────────────

    [Fact]
    public void WhiteNoise_IsReportedAsRhythmic()
    {
        // FLIP WHEN FIXED: stationary noise has no rhythm; Reliability should stay below Approximate.
        var s = Scenarios.Noise();
        var m = Metrics.Evaluate(s, ReplayRunner.Run(s, PacketPlan.Ideal));
        m.Quiet!.ReliabilityApproxOrBetterPct.Should().BeGreaterThan(50);
        m.Quiet.Beats.Should().BeGreaterThan(10);
    }

    [Fact]
    public void QuietMusic_At_Minus40dB_IsTreatedAsSilence()
    {
        // The silence threshold is an absolute RMS (0.015 ≈ −36 dBFS): a quiet but perfectly clean mix yields no analysis.
        var s = Scenarios.LowVolume();
        var r = ReplayRunner.Run(s, PacketPlan.Ideal);
        r.Frames.Count(f => f.Snapshot.Rhythm.Bpm.IsActive).Should().Be(0);
        r.Frames.Count(f => f.Snapshot.Energy.Percussion?.IsKick == true).Should().Be(0);
    }

    [Fact]
    public void QuietTracker_HasNoHysteresis_SoSteadyDrumsFlickerSilent()
    {
        var run = ReplayRunner.Run(Scenarios.FourOnFloor(128, full: true, seconds: 25), PacketPlan.Ideal);
        var groove = run.Frames.Where(f => f.ArrivalSeconds > 10).ToList();
        double silent = groove.Count(f => f.Snapshot.Quiet.IsSilent) / (double)groove.Count;
        silent.Should().BeGreaterThan(0.05, "between hits the mix falls below the silence threshold on individual frames");
        // transitions in and out of silence inside a steady groove
        int flips = 0;
        for (int i = 1; i < groove.Count; i++) if (groove[i].Snapshot.Quiet.IsSilent != groove[i - 1].Snapshot.Quiet.IsSilent) flips++;
        flips.Should().BeGreaterThan(20);
    }

    [Fact]
    public void Tempo_AtHalfAndDoubleTime_IsPublishedAtTheFeltRate_NotTheGrid()
    {
        var half = Scenarios.HalfTime(140);
        var m = Metrics.Evaluate(half, ReplayRunner.Run(half, PacketPlan.Ideal));
        (m.Bpm.HalfPct + m.Bpm.OtherPct).Should().BeGreaterThan(0.8, "no sustained 'exact' tempo for the notated 140 grid");
        m.Bpm.ExactPct.Should().BeLessThan(0.2);
    }
}
