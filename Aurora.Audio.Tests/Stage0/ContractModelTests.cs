using Aurora.Audio.Bench.Experimental;
using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage0;

/// <summary>
/// The proposed delivery contracts, demonstrated on isolated experimental models (nothing here is production code):
/// sequenced events with independent cursors, and beat crossings derived from a revisable grid.
/// </summary>
public class ContractModelTests
{
    private static readonly GroundTruth Truth = Scenarios.FourOnFloor(128, full: true, seconds: 40).Truth;
    private static readonly List<(double Time, string Kind, Retention Retention)> Events = ContractSim.EventsFrom(Truth);
    private static readonly double Duration = Truth.Seconds(Truth.TotalSamples);

    // ── event journal ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(30, 0, 0, 0, 0)]       // Show 30 Hz
    [InlineData(44, 0, 0, 0, 0)]       // DMX 44 Hz
    [InlineData(30, 6, 0.1, 0, 0)]     // jitter + dropped ticks
    [InlineData(30, 2, 0, 5, 0.4)]     // periodic stalls
    public void Journal_DeliversEverythingExactlyOnceAndInOrder_ToAnyPollingRate(double hz, double jitter, double drop, double stallEvery, double stall)
    {
        var r = ContractSim.RunJournal(new ConsumerProfile("c", hz, jitter, drop, stallEvery, stall), Events, Duration);
        r.InvariantHolds.Should().BeTrue();
        r.Duplicates.Should().Be(0);
        r.InOrder.Should().BeTrue();
        r.Missed.Should().Be(0);
        r.RetainedDelivered.Should().Be(r.RetainedProduced, "retained state changes are never lost");
        (r.Delivered + r.SkippedStale).Should().BeGreaterThan(r.Produced - 10);
    }

    [Fact]
    public void Journal_AfterALongStall_DoesNotReplayOldPerishableEvents_ButStillDeliversRetainedOnes()
    {
        var journal = new EventJournal(1024);
        var cursor = journal.CreateCursor();
        // 3 s of activity the consumer did not read: 30 perishable events and 2 retained state changes
        for (int i = 0; i < 30; i++) journal.Append(i * 0.1, "kick", Retention.Perishable);
        journal.Append(1.0, "silence-start", Retention.Retained);
        journal.Append(2.0, "silence-end", Retention.Retained);
        journal.Append(2.95, "kick", Retention.Perishable);     // fresh

        var got = new List<JournalEvent>();
        var r = journal.Read(ref cursor, got, now: 3.0, maxAge: 0.25);

        got.Where(e => e.Retention == Retention.Perishable).Should().OnlyContain(e => 3.0 - e.Time <= 0.25);
        got.Count(e => e.Retention == Retention.Retained).Should().Be(2);
        r.SkippedStale.Should().BeGreaterThan(25);
        (r.Delivered + r.SkippedStale + r.Missed).Should().Be(33);
        got.Select(e => e.Sequence).Should().BeInAscendingOrder();
    }

    [Fact]
    public void Journal_ConsumersHaveIndependentCursors()
    {
        var journal = new EventJournal(256);
        var fast = journal.CreateCursor(); var slow = journal.CreateCursor();
        var gotFast = new List<JournalEvent>(); var gotSlow = new List<JournalEvent>();
        for (int i = 0; i < 100; i++)
        {
            journal.Append(i * 0.01, "k", Retention.Perishable);
            journal.Read(ref fast, gotFast, i * 0.01, 1.0);
            if (i % 25 == 24) journal.Read(ref slow, gotSlow, i * 0.01, 1.0);
        }
        gotFast.Should().HaveCount(100);
        gotSlow.Should().HaveCount(100);
        gotFast.Select(e => e.Sequence).Should().Equal(gotSlow.Select(e => e.Sequence));
    }

    [Fact]
    public void Journal_ARingOverrun_IsReportedAsMissed_NotSilentlyLost()
    {
        var journal = new EventJournal(16);
        var cursor = journal.CreateCursor();
        for (int i = 0; i < 100; i++) journal.Append(i * 0.01, "k", Retention.Perishable);
        var got = new List<JournalEvent>();
        var r = journal.Read(ref cursor, got, now: 1.0, maxAge: 10);
        r.Missed.Should().Be(84);
        r.Delivered.Should().Be(16);
        got.First().Sequence.Should().Be(84);
    }

    [Fact]
    public void Journal_ReportsAnEpochChange_ToTheConsumerThatCrossesIt()
    {
        var journal = new EventJournal(16);
        var c = journal.CreateCursor(epoch: 0);
        journal.Append(0.0, "k", Retention.Perishable, epoch: 0);
        journal.Append(0.1, "device-restart", Retention.Retained, epoch: 1);
        var got = new List<JournalEvent>();
        journal.Read(ref c, got, 0.15, 1.0).EpochChanged.Should().BeTrue();
    }

    [Fact]
    public void Journal_InvariantHolds_EvenWhenTheRingOverruns()
    {
        var r = ContractSim.RunJournal(new ConsumerProfile("stall", 30, 0, 0, 20, 8), Events, Duration, capacity: 16);
        r.Missed.Should().BeGreaterThan(0);
        r.InvariantHolds.Should().BeTrue();
        r.Duplicates.Should().Be(0);
    }

    // ── beat crossings under grid revision ─────────────────────────────────

    private static GridSimResult Grid(ContractSim.RevisionStyle style, Func<ICrossingStrategy> f, string name, ConsumerProfile? c = null, double sigma = 0.015, (double, double)? every = null) =>
        ContractSim.RunGrid(style, f, name, c ?? new ConsumerProfile("Show 30 Hz", 30, 2), phaseSigmaS: sigma, revisionEvery: every);

    [Fact]
    public void Crossings_OnAStableGrid_AreExactForBothStrategies()
    {
        // A grid that is never revised: every beat is reported exactly once, whatever the strategy.
        foreach (var f in new Func<ICrossingStrategy>[] { () => new TimeWindowCrossings(), () => new BeatNumberCursorCrossings() })
        {
            var s = f();
            var grid = new GridModel(0, 0, 0.0, 0, 60.0 / 128);
            var seen = new List<long>();
            for (double t = 0; t < 30; t += 1.0 / 30) seen.AddRange(s.Poll(grid, t).Select(c => c.Beat));
            seen.Should().OnlyHaveUniqueItems();
            seen.Should().Equal(Enumerable.Range(1, seen.Count).Select(i => (long)i).ToArray().AsEnumerable());
        }
    }

    [Fact]
    public void Crossings_TimeWindow_DuplicatesAndSkipsBeats_WhenTheGridIsRevisedBetweenPolls()
    {
        var r = Grid(ContractSim.RevisionStyle.PhaseCorrections, () => new TimeWindowCrossings(), "time window", sigma: 0.05, every: (0.4, 0.8));
        (r.Duplicates + r.Skipped).Should().BeGreaterThan(0, "a revision moves a beat across the poll boundary");
    }

    [Theory]
    [InlineData(ContractSim.RevisionStyle.PhaseCorrections)]
    [InlineData(ContractSim.RevisionStyle.PhaseAndTempo)]
    [InlineData(ContractSim.RevisionStyle.WithDiscontinuity)]
    public void Crossings_BeatNumberCursor_NeverDuplicatesOrSkips_AcrossRevisions(ContractSim.RevisionStyle style)
    {
        var r = Grid(style, () => new BeatNumberCursorCrossings(), "cursor", sigma: 0.05, every: (0.4, 0.8));
        r.Duplicates.Should().Be(0);
        r.Skipped.Should().Be(0);
        r.Stale.Should().Be(0);
        if (style == ContractSim.RevisionStyle.WithDiscontinuity) r.Discontinuities.Should().Be(1);
    }

    [Fact]
    public void Crossings_Cursor_NeverMovesBackwards_WhenACorrectionLowersPosition()
    {
        var s = new BeatNumberCursorCrossings();
        var grid = new GridModel(0, 0, 0.0, 0, 0.5);
        s.Poll(grid, 0.1);                                         // seat the cursor
        var first = s.Poll(grid, 3.05);                            // beats 1..6
        first.Select(c => c.Beat).Should().Equal(1, 2, 3, 4, 5, 6);

        var later = grid.PhaseCorrected(+0.2);                     // the tracker decides beats are 200 ms later: position goes DOWN
        s.Poll(later, 3.10).Should().BeEmpty("beat 6 was already reported; a later revision must not re-emit it");
        s.Poll(later, 3.60).Should().Equal(new Crossing[0], "position has not yet reached beat 7 on the revised grid");
        s.Poll(later, 3.75).Select(c => c.Beat).Should().Equal(new long[] { 7 });
    }

    [Fact]
    public void Crossings_Cursor_DeliversALateBeat_WithItsLateness_WhenARevisionMovesItIntoThePast()
    {
        var s = new BeatNumberCursorCrossings(maxLateness: 0.25);
        var grid = new GridModel(0, 0, 0.0, 0, 0.5);
        s.Poll(grid, 0.05);
        s.Poll(grid, 2.40);                                        // beats 1..4 shown
        var earlier = grid.PhaseCorrected(-0.2);                   // beat 5 now occurs at 2.3 s: already in the past
        var late = s.Poll(earlier, 2.45);
        late.Should().ContainSingle();
        late[0].Beat.Should().Be(5);
        late[0].Lateness.Should().BeApproximately(0.15, 1e-9);
        late[0].Stale.Should().BeFalse();

        var veryLate = s.Poll(grid.PhaseCorrected(-0.45), 3.00);   // beat 6 now due 0.45 s ago: too old to act on
        veryLate.Should().Contain(c => c.Beat == 6 && c.Stale);
    }

    [Fact]
    public void Crossings_AfterAConsumerStall_AreMarkedTooOldInsteadOfReplayed()
    {
        var r = ContractSim.RunGrid(ContractSim.RevisionStyle.PhaseCorrections, () => new BeatNumberCursorCrossings(0.25), "cursor",
            new ConsumerProfile("one 8 s stall", 30, 0, 0, 40, 8));
        r.Stale.Should().BeGreaterThan(20, "the beats that passed during the stall are reported as too old to act on");
        r.Duplicates.Should().Be(0);
        r.Skipped.Should().Be(0);
        r.EmissionLatencyP95Ms.Should().BeLessThan(100, "beats acted on were never replayed seconds late");

        var naive = ContractSim.RunGrid(ContractSim.RevisionStyle.PhaseCorrections, () => new TimeWindowCrossings(), "time window",
            new ConsumerProfile("one 8 s stall", 30, 0, 0, 40, 8));
        naive.EmissionLatencyP95Ms.Should().BeGreaterThan(1000, "the time-window strategy replays an 8 s burst of obsolete beats");
    }

    [Fact]
    public void Grid_RevisionKinds_HaveTheDocumentedGeometry()
    {
        var g = new GridModel(0, 0, 1.0, 10, 0.5);
        g.PositionAt(1.0).Should().Be(10);
        g.PositionAt(2.0).Should().BeApproximately(12, 1e-12);
        g.TimeOfBeat(14).Should().BeApproximately(3.0, 1e-12);

        var shifted = g.PhaseCorrected(0.1);
        shifted.TimeOfBeat(10).Should().BeApproximately(1.1, 1e-12);
        shifted.PositionAt(2.0).Should().BeLessThan(g.PositionAt(2.0), "a later phase lowers the position");

        var tempo = g.TempoChanged(at: 2.2, newPeriod: 0.4);
        tempo.PositionAt(2.2).Should().BeApproximately(g.PositionAt(2.2), 1e-9, "a tempo revision is position-continuous at its effective time");

        var renum = g.Renumbered(5.0, 0.5);
        renum.Epoch.Should().Be(1);
        renum.AnchorBeat.Should().Be(0);
    }
}
