using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

/// <summary>
/// The whole Stage 1 path on real DSP: signal → packets with device stamps → ingest → detectors → grid adapter → journal,
/// read by simulated Show and DMX consumers polling the production timeline and event stream.
/// </summary>
public class ReplayConsumerTests
{
    private static readonly Scenario Full128 = Scenarios.FourOnFloor(128, full: true, seconds: 40);

    private static Scenario Find(string id) =>
        Scenarios.Catalogue().FirstOrDefault(x => x.Id == id)
        ?? (id.StartsWith("full-") ? Scenarios.FourOnFloor(double.Parse(id.Substring(5)), full: true, seconds: 40) : throw new ArgumentException(id));

    private static double SourceTime(Stage1Result r, AudioTime t) => t.Seconds - r.ClockBaseSeconds - r.LeadSeconds;

    private static (double Median, double P95) BeatErrors(Stage1Result r, IEnumerable<BeatCrossing> crossings, GroundTruth truth)
    {
        var tb = truth.Beats.Select(truth.Seconds).ToList();
        var err = new List<double>();
        foreach (var c in crossings)
        {
            double t = SourceTime(r, c.Time);
            int i = tb.BinarySearch(t); if (i < 0) i = ~i;
            double best = double.MaxValue;
            foreach (int k in new[] { i - 1, i }) if (k >= 0 && k < tb.Count) best = Math.Min(best, Math.Abs(t - tb[k]));
            err.Add(best * 1000);
        }
        err.Sort();
        return (Stats.Percentile(err, .5), Stats.Percentile(err, .95));
    }

    private static void AssertEachBeatOnce(IEnumerable<BeatCrossing> crossings, string who)
    {
        foreach (var g in crossings.GroupBy(c => c.GridEpoch))
        {
            var beats = g.Select(c => c.Beat).ToList();
            beats.Should().OnlyHaveUniqueItems($"{who}, grid epoch {g.Key}");
            beats.Zip(beats.Skip(1)).Should().OnlyContain(p => p.Second == p.First + 1, $"{who}: no beat skipped inside epoch {g.Key}");
        }
    }

    [Theory]
    [InlineData("ideal", 512)]
    [InlineData("event10", 480)]
    [InlineData("naudio60", 2880)]
    public void ShowAndDmx_GetEveryBeatOnce_AndTheirTimesMatchTheMusic_WhateverTheCapturePacketisation(string label, int packetFrames)
    {
        var show = new PollingConsumer(ConsumerProfile.Show30);
        var dmx = new PollingConsumer(ConsumerProfile.Dmx44);
        var jit = new PollingConsumer(ConsumerProfile.ShowJittery);
        var plan = new PacketPlan(label, packetFrames, JitterSigmaMs: packetFrames > 512 ? 3 : 0).WithStampJitter(60);
        var r = Stage1Replay.Run(Full128, plan, consumers: new IReplayConsumer[] { show, dmx, jit });

        foreach (var (name, c) in new[] { ("show30", show), ("dmx44", dmx), ("jitter", jit) })
        {
            c.Crossings.Count.Should().BeGreaterThan(60, name);
            AssertEachBeatOnce(c.Crossings, name);
            c.Crossings.Where(x => x.IsStale).Should().BeEmpty($"{name}: a healthy consumer never receives stale beats");
            var (med, p95) = BeatErrors(r, c.Crossings, Full128.Truth);
            med.Should().BeLessThan(12, $"{name}: median beat-time error {med:0.0} ms");
            p95.Should().BeLessThan(30, $"{name}: p95 beat-time error {p95:0.0} ms");
        }
        // both consumers received the same beats, whatever their rates
        var common = show.Crossings.Select(c => c.Beat).Intersect(dmx.Crossings.Select(c => c.Beat)).Count();
        common.Should().BeGreaterThan(show.Crossings.Count - 3);
    }

    [Fact]
    public void TheGridBpm_IsTheBeatModelsOwn_AndMatchesTheObservedBeats()
    {
        var r = Stage1Replay.Run(Full128, PacketPlan.Wasapi10ms);
        var g = r.Timeline.Grid;
        g.Bpm.Should().BeApproximately(128, 1.5);
        g.PeriodSeconds.Should().BeApproximately(60.0 / g.Bpm, 1e-12);
        g.State.Should().BeOneOf(GridState.Locked, GridState.Holding);
        g.PhaseJumpSeconds.Should().BeLessThan(0.02);
        g.BarSource.Should().Be(BarSource.Counted, "bars are counted, never claimed as detected downbeats");
    }

    /// <summary>
    /// The adapter's contract is fidelity to the beats the detector emits, not musical accuracy. Whatever tempo the detector
    /// gets wrong, every beat the grid delivers (outside Holding/extrapolation) must either sit on an observed pulse or be a
    /// whole-period prediction from the newest pulse (bridging a dropout, at most 1.6 periods) — never anything else — and
    /// the grid must not renumber (new grid epoch) on a mere phase slip. See <see cref="GridChecks"/>.
    /// </summary>
    [Theory]
    [InlineData("full-128", 0.95)]
    [InlineData("full-120", 0.95)]
    [InlineData("ramp-120-140", 0.95)]
    [InlineData("step-120-150", 0.95)]
    [InlineData("full-124", 0.40)]       // the detector's pulses drop out for ~2 s at a time; unanswered pulses are those during Holding
    public void GridBeats_AreFaithfulToTheObservedPulses_WhateverTheDetectorGetsWrong(string id, double minAnswered)
    {
        var sc = Find(id);
        var consumer = new PollingConsumer(ConsumerProfile.Dmx44);
        var r = Stage1Replay.Run(sc, PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { consumer });
        const double hop = 512.0 / 48000;

        var pulses = r.Replay.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat)
            .Select(f => f.Snapshot.AudioTime.Seconds - GridAdapter.DetectionDelayHops * hop).ToList();
        pulses.Count.Should().BeGreaterThan(10, id);

        AssertEachBeatOnce(consumer.Crossings, id);
        var rep = GridChecks.Verify(pulses, consumer.Crossings);
        rep.Beats.Should().BeGreaterThan(10, id);
        rep.Violations.Should().BeEmpty($"{id}: every delivered beat is a pulse or a whole-period bridge from the newest pulse");
        rep.Confirmed.Should().BeGreaterThan(rep.Bridged, id);
        rep.GridEpochs.Should().Be(1, $"{id}: phase slips and dropouts are revisions, not renumbering");
        r.Replay.Frames.Select(f => f.Snapshot.Epoch).Distinct().Should().HaveCount(1, $"{id}: grid revisions and rebuilds never reset the audio epoch (capture continuity is separate from beat numbering)");
        ((double)rep.PulsesAnswered / rep.Pulses).Should().BeGreaterThan(minAnswered, $"{id}: pulses answered {rep.PulsesAnswered}/{rep.Pulses}");

        r.Timeline.Grid.Revision.Should().BeGreaterThan(0);
        r.Timeline.Grid.Bpm.Should().BeApproximately(60.0 / r.Timeline.Grid.PeriodSeconds, 1e-9);
    }

    /// <summary>
    /// KNOWN LIMITATION (characterization, not acceptance): the legacy detector pulses at half time for 120 BPM (and is
    /// irregular at 124), so the grid — which is faithful to the pulses — is half time too. Stage 1 deliberately does not
    /// fix BPM/octave detection. These expectations are the accuracy scenarios preserved for the rhythm redesign: when the
    /// detector is replaced they must be flipped to assert the true tempo (120 / 124 BPM).
    /// </summary>
    [Fact]
    public void KnownLimitation_Full120_IsTrackedAtHalfTime_BecauseTheDetectorPulsesAtHalfTime()
    {
        var r = Stage1Replay.Run(Scenarios.Catalogue().First(x => x.Id == "full-120"), PacketPlan.Wasapi10ms);
        r.Timeline.Grid.Bpm.Should().BeApproximately(60, 2.5, "half of the true 120 BPM; see Specs.Reference/Audio/09-Stage1-Foundation.md, limitations");
        r.Timeline.Grid.PublishedBpm.Should().BeApproximately(60, 3, "the detector's own fused BPM agrees with its pulses");
    }

    [Fact]
    public void KnownLimitation_Full124_PulsesDropOut_SoTheGridBridgesThenReanchorsWithoutRenumbering()
    {
        var c = new PollingConsumer(ConsumerProfile.Show30);
        var r = Stage1Replay.Run(Find("full-124"), PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { c });
        c.Crossings.Select(x => x.GridEpoch).Distinct().Should().HaveCount(1, "a phase slip after a dropout is re-anchored as a revision");
        c.Crossings.Max(x => x.Beat).Should().BeGreaterThan(25, "beat numbering continues through the re-anchors");
        c.Crossings.Count(x => x.IsExtrapolated).Should().BeGreaterThan(5, "during dropouts the grid is Holding and its beats are flagged extrapolated");
        r.Timeline.Grid.Bpm.Should().BeInRange(75, 90, "the detector's pulses are ~1.5 beats apart, so the tempo is wrong; not fixed in Stage 1");
        AssertEachBeatOnce(c.Crossings, "full-124");
    }

    [Fact]
    public void Position_AtArbitraryTimes_AgreesWithTheMusic()
    {
        var r = Stage1Replay.Run(Full128, PacketPlan.Wasapi10ms.WithStampJitter(60));
        var truth = Full128.Truth;
        var tb = truth.Beats.Select(truth.Seconds).ToList();
        var errors = new List<double>();
        var g = r.Timeline.Grid;
        // The final grid is a model of the whole steady run: evaluate it at times throughout the last part of the music.
        for (double t = 25; t < 36; t += 0.0137)
        {
            var pos = BeatTimeline.PositionOn(g, AudioTime.FromSeconds(r.ClockBaseSeconds + r.LeadSeconds + t));
            if (!pos.IsValid) continue;
            int i = tb.BinarySearch(t); if (i < 0) i = ~i;
            int prev = Math.Max(0, i - 1);
            double truePhase = (t - tb[prev]) / (tb[Math.Min(tb.Count - 1, prev + 1)] - tb[prev]);
            double d = pos.Phase - truePhase;
            if (d > 0.5) d -= 1; if (d < -0.5) d += 1;
            errors.Add(Math.Abs(d) * Full128.Truth.BeatBpm[0] > 0 ? Math.Abs(d) * 60000.0 / 128 : 0);
        }
        errors.Should().NotBeEmpty();
        errors.Sort();
        Stats.Percentile(errors, 0.5).Should().BeLessThan(12, "median phase error as time (ms)");
        Stats.Percentile(errors, 0.95).Should().BeLessThan(30);
    }

    [Fact]
    public void ConsumerStalls_ProduceStaleFlags_NotReplays_AndNoDuplicates()
    {
        var stalling = new PollingConsumer(new ConsumerProfile("stalls", 30, 2, 0, 9, 1.5));
        var r = Stage1Replay.Run(Full128, PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { stalling });
        AssertEachBeatOnce(stalling.Crossings, "stalling");
        stalling.StaleBeats.Should().BeGreaterThan(3, "beats that fell due during a 1.5 s stall are reported as too old");
        stalling.Crossings.Where(c => !c.IsStale).Should().OnlyContain(c => c.LatenessSeconds <= 0.25 + 1e-9);

        // the journal agrees: obsolete percussion is skipped (counted), not replayed
        stalling.EventsSkippedStale.Should().BeGreaterThan(0);
        stalling.Events.Where(e => e.Retention == AudioEventRetention.Perishable)
            .Should().OnlyContain(e => e.ProducedAt.SecondsSince(e.EventTime) < 0.25);
    }

    [Fact]
    public void Journal_DeliversKickEvents_WithEventTimeNearTheTrueOnset_AndSeparateFromPublicationTime()
    {
        var c = new PollingConsumer(ConsumerProfile.Show30);
        var r = Stage1Replay.Run(Full128, PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { c });
        var kicks = c.Events.Where(e => e.Kind == AudioEventKind.Kick).ToList();
        kicks.Select(e => e.Sequence).Should().OnlyHaveUniqueItems().And.BeInAscendingOrder();
        kicks.Count.Should().BeGreaterThan(25);

        var truth = Full128.Truth.EventSeconds(DrumKind.Kick).ToList();
        int matched = 0; var errs = new List<double>();
        foreach (var k in kicks)
        {
            double t = SourceTime(r, k.EventTime);
            var nearest = truth.OrderBy(x => Math.Abs(x - t)).First();
            if (Math.Abs(nearest - t) < 0.05) { matched++; errs.Add((t - nearest) * 1000); }
            k.ProducedAt.Ticks.Should().NotBe(k.EventTime.Ticks);
        }
        matched.Should().Be(kicks.Count, "no kick event is invented");
        Math.Abs(Stats.Median(errs)).Should().BeLessThan(8, "event time is the hop centre: within about half a hop of the onset");
    }

    [Fact]
    public void AfterMusicStops_TheGridHoldsThenEnds_AndEachStateChangeIsJournalled()
    {
        var groove = Scenarios.FourOnFloor(128, full: true, seconds: 14).Samples;
        var all = groove.Concat(new float[48000 * 10]).ToArray();
        var consumer = new PollingConsumer(ConsumerProfile.Show30);
        var r = Stage1Replay.Run("stop", all, 48000, PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { consumer });

        var states = consumer.Events.Where(e => e.Kind == AudioEventKind.GridStateChanged).Select(e => (GridState)e.Detail).ToList();
        states.Should().ContainInOrder(GridState.Holding, GridState.Lost);
        states.Should().Contain(s => s == GridState.Locked || s == GridState.Acquiring);
        r.Timeline.Grid.StateAt(AudioTime.FromSeconds(r.ClockBaseSeconds + 24 + r.LeadSeconds)).Should().Be(GridState.Lost);

        // confidence degrades while holding, and nothing is predicted once lost
        var g = r.Timeline.Grid;
        var last = g.LastEvidence;
        g.ConfidenceAt(last.AddSeconds(g.PeriodSeconds * 3)).Should().BeLessThan(g.ConfidenceAt(last.AddSeconds(0.1)));
        g.ConfidenceAt(last.AddSeconds(g.PeriodSeconds * 20)).Should().Be(0);
        consumer.Crossings.Where(c => c.IsExtrapolated).Should().NotBeEmpty("a holding grid keeps predicting for a while");
        AssertEachBeatOnce(consumer.Crossings, "stop");
    }

    [Fact]
    public void ALongInterruption_StartsNewEpochs_AndConsumersReseatWithoutReplay()
    {
        var groove = Scenarios.FourOnFloor(128, full: true, seconds: 40);
        var consumer = new PollingConsumer(ConsumerProfile.Show30);
        var plan = PacketPlan.Wasapi10ms.WithInterruptions(new Interruption(14, 3));
        var r = Stage1Replay.Run(groove, plan, consumers: new IReplayConsumer[] { consumer });

        r.Ingest.Epochs.Should().Be(2);
        r.Replay.Frames.Select(f => f.Snapshot.Epoch).Distinct().Should().Equal(1, 2);
        r.Replay.Frames.Where(f => f.Snapshot.Epoch == 1 && f.ArrivalSeconds > 14.5).Should().OnlyContain(f => (f.Snapshot.Flags & FrameFlags.Synthetic) != 0 || f.ArrivalSeconds < 15.2);
        consumer.EpochChanges.Should().BeGreaterThanOrEqualTo(1);
        AssertEachBeatOnce(consumer.Crossings, "interruption");

        var buf = new AudioEvent[512];
        var cur = r.Events.CreateCursorAtOldest();
        int n = r.Events.Read(ref cur, buf, AudioTime.FromSeconds(r.ClockBaseSeconds + 100), TimeSpan.Zero).Delivered;
        buf.Take(n).Where(e => e.Kind == AudioEventKind.EpochChanged).Select(e => e.Detail).Should().Equal(1, 2);
    }

    [Fact]
    public void ALargeTempoStep_NeverDuplicatesOrSkipsBeats_WhateverTheDetectorsDo()
    {
        var consumer = new PollingConsumer(ConsumerProfile.Show30);
        Stage1Replay.Run(Scenarios.Step(120, 150), PacketPlan.Wasapi10ms, consumers: new IReplayConsumer[] { consumer });
        AssertEachBeatOnce(consumer.Crossings, "step 120→150");
        consumer.Crossings.Count.Should().BeGreaterThan(30);
    }
}
