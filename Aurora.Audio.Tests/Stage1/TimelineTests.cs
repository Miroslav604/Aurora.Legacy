using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

/// <summary>A consumer that polls the production timeline and journal at its own rate, as Show or DMX would.</summary>
internal sealed class PollingConsumer : IReplayConsumer
{
    private readonly ConsumerProfile _profile;
    private readonly TimeSpan _maxLateness;
    private readonly double _lookaheadS;
    private BeatCursor _beats;
    private AudioEventCursor _events;
    private bool _eventsInit;
    public readonly List<BeatCrossing> Crossings = new();
    public readonly List<AudioEvent> Events = new();
    public int EpochChanges, StaleBeats, Polls, EventsSkippedStale, EventsMissed;

    public PollingConsumer(ConsumerProfile profile, double maxLatenessS = 0.25, double lookaheadS = 0)
    { _profile = profile; _maxLateness = TimeSpan.FromSeconds(maxLatenessS); _lookaheadS = lookaheadS; }

    public IReadOnlyList<double> TickTimes(double durationSeconds) => ConsumerSim.TickTimes(_profile, durationSeconds);

    public void OnTick(double virtualSeconds, AudioTime now, IAudioTimeline timeline, IAudioEventStream stream, AudioSnapshot? latest)
    {
        Polls++;
        Span<BeatCrossing> buf = stackalloc BeatCrossing[64];
        BeatPollResult r;
        do
        {
            r = timeline.Poll(ref _beats, now.AddSeconds(_lookaheadS), buf, _maxLateness);
            for (int i = 0; i < r.Count; i++) Crossings.Add(buf[i]);
            StaleBeats += r.Stale;
            if (r.EpochChanged) EpochChanges++;
        } while (r.DestinationFull);

        if (!_eventsInit) { _events = stream.CreateCursorAtOldest(); _eventsInit = true; }
        var ebuf = new AudioEvent[128];
        AudioEventReadResult er;
        do
        {
            er = stream.Read(ref _events, ebuf, now, TimeSpan.FromMilliseconds(250));
            for (int i = 0; i < er.Delivered; i++) Events.Add(ebuf[i]);
            EventsSkippedStale += er.SkippedStale; EventsMissed += er.Missed;
        } while (er.DestinationFull);
    }
}

public class TimelineTests
{
    private static AudioTime T(double s) => AudioTime.FromSeconds(1000 + s);

    private static BeatGrid Grid(double anchorS = 0, long anchorBeat = 0, double period = 0.5, GridState state = GridState.Locked, double evidenceS = 0, int epoch = 1, long barAnchor = 0, double conf = 0.8) =>
        new() { GridEpoch = epoch, AudioEpoch = 1, Revision = 1, State = state, AnchorTime = T(anchorS), AnchorBeat = anchorBeat, PeriodSeconds = period,
                BarAnchorBeat = barAnchor, LastEvidence = T(evidenceS), BaseConfidence = conf };

    // ── position ───────────────────────────────────────────────────────────

    [Fact]
    public void PositionAt_ReturnsOneCoherentBpmPhaseAndBarModel()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(anchorS: 10, anchorBeat: 40, period: 0.46875, evidenceS: 10, barAnchor: 40));
        var p = tl.PositionAt(T(10 + 0.46875 * 2.25));
        p.IsValid.Should().BeTrue();
        p.Beat.Should().Be(42);
        p.Phase.Should().BeApproximately(0.25, 1e-9);
        p.BeatPosition.Should().BeApproximately(42.25, 1e-9);
        p.Bpm.Should().BeApproximately(128, 1e-9);
        p.BeatInBar.Should().Be(3);
        p.Bar.Should().Be(0);
        p.BarSource.Should().Be(BarSource.Counted);
        tl.Grid.Bpm.Should().BeApproximately(60.0 / tl.Grid.PeriodSeconds, 1e-12);
    }

    [Fact]
    public void PositionAt_WorksBeforeTheAnchor_AndForNegativeBars()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(anchorS: 10, anchorBeat: 8, period: 0.5, barAnchor: 8, evidenceS: 10));
        var p = tl.PositionAt(T(10 - 0.75));                        // 1.5 beats earlier
        p.Beat.Should().Be(6);
        p.Phase.Should().BeApproximately(0.5, 1e-9);
        p.BeatInBar.Should().Be(3);
        p.Bar.Should().Be(-1);
    }

    [Fact]
    public void PositionAt_IsDefinedForTheFuture_AndMarksPredictionsAsExtrapolated()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 0));
        tl.PositionAt(T(0.4)).IsExtrapolated.Should().BeFalse();
        var later = tl.PositionAt(T(2.0));                           // > 1.6 beats since the last evidence
        later.State.Should().Be(GridState.Holding);
        later.IsExtrapolated.Should().BeTrue();
        later.IsValid.Should().BeTrue();
        later.Beat.Should().Be(4);
    }

    [Fact]
    public void ConfidenceDecaysWhileHolding_AndTheGridEndsAtTheHoldLimit()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 0, conf: 0.8));
        tl.PositionAt(T(0.3)).Confidence.Should().BeApproximately(0.8, 1e-9);
        double c1 = tl.PositionAt(T(2.0)).Confidence, c2 = tl.PositionAt(T(3.5)).Confidence;
        c1.Should().BeLessThan(0.8); c2.Should().BeLessThan(c1);
        var lost = tl.PositionAt(T(0.5 * BeatGrid.HoldBeats + 0.1));
        lost.State.Should().Be(GridState.Lost);
        lost.IsValid.Should().BeFalse();
        lost.Confidence.Should().Be(0);
    }

    [Fact]
    public void WithNoGrid_PositionIsInvalid_AndPollingEmitsNothing()
    {
        var tl = new BeatTimeline();
        tl.PositionAt(T(5)).IsValid.Should().BeFalse();
        var c = tl.CreateCursor();
        Span<BeatCrossing> buf = stackalloc BeatCrossing[4];
        tl.Poll(ref c, T(5), buf, TimeSpan.FromSeconds(1)).Count.Should().Be(0);
    }

    // ── crossings on a stable grid ─────────────────────────────────────────

    private static List<BeatCrossing> PollAll(BeatTimeline tl, ref BeatCursor c, double nowS, double maxLateness = 0.25, double lookahead = 0)
    {
        var list = new List<BeatCrossing>();
        Span<BeatCrossing> buf = stackalloc BeatCrossing[16];
        BeatPollResult r;
        do { r = tl.Poll(ref c, T(nowS + lookahead), buf, TimeSpan.FromSeconds(maxLateness)); for (int i = 0; i < r.Count; i++) list.Add(buf[i]); } while (r.DestinationFull);
        return list;
    }

    [Fact]
    public void StableGrid_EveryBeatIsReportedExactlyOnce_AtAnyPollingRate()
    {
        foreach (double hz in new[] { 7.0, 30, 44, 200 })
        {
            var tl = new BeatTimeline();
            tl.Publish(Grid(period: 60.0 / 128, evidenceS: 1e6));          // evidence "in the future": the grid never ages in this test
            var c = tl.CreateCursor();
            PollAll(tl, ref c, 0.001);                               // seats the cursor
            var seen = new List<long>();
            for (double t = 0.001; t < 60; t += 1 / hz) seen.AddRange(PollAll(tl, ref c, t, maxLateness: 100).Select(x => x.Beat));
            seen.Should().OnlyHaveUniqueItems($"{hz} Hz");
            seen.Zip(seen.Skip(1)).Should().OnlyContain(p => p.Second == p.First + 1, $"{hz} Hz: no beat skipped");
            seen.Count.Should().BeInRange(126, 128);
        }
    }

    [Fact]
    public void Lookahead_EmitsBeatsEarly_ButNeverTwice()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 1e6));
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01);
        var early = PollAll(tl, ref c, 0.49, lookahead: 0.05);        // beat 1 due at 0.5; asked 50 ms ahead
        early.Should().ContainSingle(x => x.Beat == 1);
        early[0].LatenessSeconds.Should().BeApproximately(0.04, 1e-9);   // due 40 ms before the looked-ahead time of 0.54 s; i.e. 10 ms ahead of the real now
        PollAll(tl, ref c, 0.51).Should().BeEmpty("beat 1 was already shown");
        PollAll(tl, ref c, 1.0).Select(x => x.Beat).Should().Equal(2);
    }

    [Fact]
    public void BarStarts_AreFlagged_FromTheCountedBarAnchor()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 0, barAnchor: -2, state: GridState.Locked));
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.001);
        var list = PollAll(tl, ref c, 4.2, maxLateness: 100);
        list.Where(x => x.IsBarStart).Select(x => x.Beat).Should().Equal(2, 6);
    }

    // ── Appendix C reconciliation, on the production implementation ────────

    [Fact]
    public void ALaterPhaseCorrection_LowersPosition_ButCannotReEmit()
    {
        var tl = new BeatTimeline();
        var g = Grid(period: 0.5, evidenceS: 0);
        tl.Publish(g);
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01);
        PollAll(tl, ref c, 3.05).Select(x => x.Beat).Should().Equal(1, 2, 3, 4, 5, 6);

        tl.Publish(g with { Revision = 2, AnchorTime = T(0.2), LastEvidence = T(0.2) });     // beats now 200 ms later: position goes DOWN
        PollAll(tl, ref c, 3.10).Should().BeEmpty("beat 6 was already shown");
        PollAll(tl, ref c, 3.60).Should().BeEmpty("beat 7 is not due yet on the revised grid");
        PollAll(tl, ref c, 3.75).Select(x => x.Beat).Should().Equal(7);
    }

    [Fact]
    public void AnEarlierPhaseCorrection_DeliversTheBeatLate_WithItsLateness_NeverSkipsIt()
    {
        var tl = new BeatTimeline();
        var g = Grid(period: 0.5, evidenceS: 0);
        tl.Publish(g);
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01);
        PollAll(tl, ref c, 2.40);                                      // beats 1–4 shown
        tl.Publish(g with { Revision = 2, AnchorTime = T(-0.2) });     // beat 5 now due at 2.3 s: already in the past
        var late = PollAll(tl, ref c, 2.45);
        late.Should().ContainSingle();
        late[0].Beat.Should().Be(5);
        late[0].LatenessSeconds.Should().BeApproximately(0.15, 1e-9);
        late[0].IsStale.Should().BeFalse();

        tl.Publish(g with { Revision = 3, AnchorTime = T(-0.45) });    // beat 6 now due 0.45 s ago: too old to act on
        var veryLate = PollAll(tl, ref c, 3.0);
        veryLate.Should().Contain(x => x.Beat == 6 && x.IsStale);
    }

    [Fact]
    public void ATempoChange_KeepsBeatIdentity_AndDoesNotRepeatOrSkip()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 1e6));
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01);
        var seen = new List<long>();
        seen.AddRange(PollAll(tl, ref c, 2.7).Select(x => x.Beat));             // beats 1–5, last at 2.5
        // tempo up to 150 BPM, re-anchored on beat 5 at 2.5 s
        tl.Publish(Grid(anchorS: 2.5, anchorBeat: 5, period: 0.4, evidenceS: 1e6) with { Revision = 2 });
        for (double t = 2.8; t < 10; t += 0.033) seen.AddRange(PollAll(tl, ref c, t).Select(x => x.Beat));
        seen.Should().OnlyHaveUniqueItems();
        seen.Zip(seen.Skip(1)).Should().OnlyContain(p => p.Second == p.First + 1);
        seen.Last().Should().BeGreaterThan(19);
    }

    [Fact]
    public void AGridEpochChange_ReseatsTheCursorWithoutEmitting_AndIsReported()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 0, epoch: 1));
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01); PollAll(tl, ref c, 2.2);

        tl.Publish(Grid(anchorS: 2.3, anchorBeat: 0, period: 0.5, evidenceS: 2.3, epoch: 2));       // renumbered from 0
        Span<BeatCrossing> buf = stackalloc BeatCrossing[8];
        var r = tl.Poll(ref c, T(2.35), buf, TimeSpan.FromSeconds(1));
        r.EpochChanged.Should().BeTrue();
        r.Count.Should().Be(0, "no beat of the old numbering is replayed into the new one");
        c.GridEpoch.Should().Be(2);
        PollAll(tl, ref c, 2.85, maxLateness: 1).Select(x => x.Beat).Should().Equal(1);
    }

    [Fact]
    public void AStalledConsumer_GetsStaleFlags_NotAReplayOfObsoleteTriggers()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 0, state: GridState.Locked));
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01);
        // the consumer was away for 3.2 s; the grid has been extrapolating (Holding) since 0.8 s
        var list = PollAll(tl, ref c, 3.2, maxLateness: 0.25);
        list.Should().HaveCount(6);
        list.Count(x => x.IsStale).Should().Be(5, "all but the freshest beat are too old to act on");
        list.Where(x => !x.IsStale).Select(x => x.Beat).Should().Equal(6);
        list.Where(x => x.Time.SecondsSince(T(0)) > 0.5 * 1.6).Should().OnlyContain(x => x.IsExtrapolated);
        PollAll(tl, ref c, 3.2).Should().BeEmpty("polling again does not repeat them");
    }

    [Fact]
    public void ALostGrid_StopsEmitting_ButTheCursorStillMovesOn()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 0.5, evidenceS: 0));
        var c = tl.CreateCursor(); PollAll(tl, ref c, 0.01);
        var list = PollAll(tl, ref c, 30, maxLateness: 100);
        list.Max(x => x.Beat).Should().BeLessThanOrEqualTo((long)(BeatGrid.HoldBeats));     // nothing predicted past the hold limit
        c.LastBeat.Should().BeGreaterThan(50);
    }

    [Fact]
    public void IndependentConsumers_EachGetTheCompleteSequence_AtDifferentRates()
    {
        var tl = new BeatTimeline();
        tl.Publish(Grid(period: 60.0 / 128, evidenceS: 1e6));
        var fast = tl.CreateCursor(); var slow = tl.CreateCursor();
        PollAll(tl, ref fast, 0.001); PollAll(tl, ref slow, 0.001);
        var a = new List<long>(); var b = new List<long>();
        for (double t = 0.001; t < 20; t += 1 / 44.0) { a.AddRange(PollAll(tl, ref fast, t, 100).Select(x => x.Beat)); if (Math.Abs(t % 0.5) < 0.012) b.AddRange(PollAll(tl, ref slow, t, 100).Select(x => x.Beat)); }
        b.AddRange(PollAll(tl, ref slow, 20, 100).Select(x => x.Beat));
        b.Should().Equal(a, "a consumer polling twice a second still receives every beat, in order");
    }

    [Fact]
    public void RandomRevisions_30And44Hz_WithStalls_NeverDuplicateOrSkip()
    {
        foreach (var profile in new[] { ConsumerProfile.Show30, ConsumerProfile.Dmx44, ConsumerProfile.ShowJittery, new ConsumerProfile("stall", 30, 2, 0, 11, 1.5) })
        foreach (double sigma in new[] { 0.015, 0.060 })
        {
            var rng = new Prng(99);
            const double period = 60.0 / 128;
            var tl = new BeatTimeline();
            var g = Grid(period: period, evidenceS: 0);
            var revisions = new List<(double At, BeatGrid G)> { (0, g) };
            long rev = 1;
            for (double t = 1; t < 100; t += 0.4 + rng.NextDouble() * 0.5)
            {
                long n = (long)Math.Round((t - 0) / period);
                double wanted = n * period + (rng.NextDouble() < 0.05 ? 0.09 : rng.NextGaussian() * sigma);
                g = g with { Revision = ++rev, AnchorTime = T(wanted), AnchorBeat = n, LastEvidence = T(t) };
                revisions.Add((t, g));
            }
            var cursor = tl.CreateCursor();
            var seen = new List<(long Beat, bool Stale)>();
            int ri = 0;
            foreach (double t in ConsumerSim.TickTimes(profile, 99))
            {
                while (ri + 1 < revisions.Count && revisions[ri + 1].At <= t) ri++;
                tl.Publish(revisions[ri].G);
                seen.AddRange(PollAll(tl, ref cursor, t, 0.25).Select(x => (x.Beat, x.IsStale)));
            }
            seen.Select(s => s.Beat).Should().OnlyHaveUniqueItems($"{profile.Name} σ{sigma}");
            seen.Zip(seen.Skip(1)).Should().OnlyContain(p => p.Second.Beat == p.First.Beat + 1, $"{profile.Name} σ{sigma}: nothing skipped");
        }
    }
}
