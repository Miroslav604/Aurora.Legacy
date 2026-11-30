using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Bench.Experimental;

public sealed record JournalSimResult(
    string Consumer, long Produced, long Delivered, long SkippedStale, long Missed,
    long RetainedProduced, long RetainedDelivered, int Duplicates, bool InOrder, bool InvariantHolds);

public sealed record GridSimResult(
    string Variant, string Strategy, string Consumer, int TrueBeats, int Emitted, int Stale, int Duplicates, int Skipped,
    double EmissionLatencyMedianMs, double EmissionLatencyP95Ms, int Discontinuities, int Revisions);

/// <summary>Simulations of the proposed delivery contracts. Pure and deterministic; no production code involved.</summary>
public static class ContractSim
{
    // ── sequenced journal ──────────────────────────────────────────────────

    public static List<(double Time, string Kind, Retention Retention)> EventsFrom(GroundTruth truth, double detectionDelayS = 0.03, double retainedEveryS = 7)
    {
        var ev = truth.Events.Where(e => e.Gain >= 0.15f)
            .Select(e => (Time: truth.Seconds(e.Sample) + detectionDelayS, Kind: e.Kind.ToString(), Retention.Perishable)).ToList();
        for (double t = retainedEveryS; t < truth.Seconds(truth.TotalSamples); t += retainedEveryS)
            ev.Add((t, "state-change", Retention.Retained));
        ev.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return ev;
    }

    public static JournalSimResult RunJournal(
        ConsumerProfile consumer, IReadOnlyList<(double Time, string Kind, Retention Retention)> events, double duration,
        int capacity = 1024, double maxAge = 0.25)
    {
        var journal = new EventJournal(capacity);
        var cursor = journal.CreateCursor();
        var delivered = new List<JournalEvent>();
        var ticks = ConsumerSim.TickTimes(consumer, duration);

        int next = 0; long produced = 0, retainedProduced = 0;
        long deliveredN = 0, stale = 0, missed = 0, retainedDelivered = 0;
        long lastSeq = -1; bool inOrder = true; var seen = new HashSet<long>(); int dups = 0;

        foreach (double t in ticks)
        {
            while (next < events.Count && events[next].Time <= t)
            {
                var e = events[next++];
                journal.Append(e.Time, e.Kind, e.Retention);
                produced++; if (e.Retention == Retention.Retained) retainedProduced++;
            }
            delivered.Clear();
            var r = journal.Read(ref cursor, delivered, t, maxAge);
            deliveredN += r.Delivered; stale += r.SkippedStale; missed += r.Missed;
            foreach (var d in delivered)
            {
                if (d.Sequence <= lastSeq) inOrder = false;
                lastSeq = d.Sequence;
                if (!seen.Add(d.Sequence)) dups++;
                if (d.Retention == Retention.Retained) retainedDelivered++;
            }
        }
        // anything produced after the last poll has simply not been read yet
        long unread = journal.Head - cursor.Next;
        return new JournalSimResult(consumer.Name, produced, deliveredN, stale, missed, retainedProduced, retainedDelivered, dups, inOrder,
            deliveredN + stale + missed + unread == produced);
    }

    // ── beat grid crossings under revision ─────────────────────────────────

    public enum RevisionStyle { PhaseCorrections, PhaseAndTempo, WithDiscontinuity }

    public static GridSimResult RunGrid(
        RevisionStyle style, Func<ICrossingStrategy> strategyFactory, string strategyName, ConsumerProfile consumer,
        double bpm = 128, double duration = 120, ulong seed = 11, double phaseSigmaS = 0.015, (double Min, double Max)? revisionEvery = null)
    {
        var rng = new Prng(seed);
        double truePeriod = 60.0 / bpm;
        // The tracker's estimate: starts correct, then is revised every 1.5–3 s toward the truth plus noise.
        var grid = new GridModel(0, 0, 0.0, 0, truePeriod);
        var revisions = new List<(double At, GridModel Grid)> { (0, grid) };
        var epochOffset = new Dictionary<int, long> { [0] = 0 };   // true-beat index of beat number 0 in each epoch

        double tr = 2;
        int count = 0;
        while (tr < duration)
        {
            if (style == RevisionStyle.WithDiscontinuity && tr > duration / 2 && grid.Epoch == 0)
            {
                // renumber at the next true beat boundary so identity can be mapped back to truth
                long trueIdx = (long)Math.Ceiling(tr / truePeriod);
                grid = grid.Renumbered(trueIdx * truePeriod, truePeriod);
                epochOffset[1] = trueIdx;
            }
            else
            {
                if (style == RevisionStyle.PhaseAndTempo)
                    grid = grid.TempoChanged(tr, truePeriod * (1 + 0.003 * rng.NextGaussian()));
                double noise = rng.NextDouble() < 0.05 ? (rng.NextDouble() < 0.5 ? -0.08 : 0.08) : rng.NextGaussian() * phaseSigmaS;
                long nRef = (long)Math.Round(grid.PositionAt(tr));
                long trueRef = nRef + epochOffset[grid.Epoch];
                double wanted = trueRef * truePeriod + noise;               // where the tracker now believes beat nRef is
                grid = grid.PhaseCorrected(wanted - grid.TimeOfBeat(nRef));
            }
            revisions.Add((tr, grid));
            count++;
            var (lo, hi) = revisionEvery ?? (1.5, 3.0);
            tr += lo + rng.NextDouble() * (hi - lo);
        }

        var strategy = strategyFactory();
        var ticks = ConsumerSim.TickTimes(consumer, duration);
        var emitted = new List<(long TrueIdx, double Tick, bool Stale)>();
        int ri = 0;
        foreach (double t in ticks)
        {
            while (ri + 1 < revisions.Count && revisions[ri + 1].At <= t) ri++;
            foreach (var c in strategy.Poll(revisions[ri].Grid, t))
                emitted.Add((c.Beat + epochOffset[c.Epoch], t, c.Stale));
        }

        double lastTick = ticks.Count > 0 ? ticks[^1] : 0;
        int trueBeats = (int)Math.Floor((lastTick - 1.0) / truePeriod);     // beats safely before the last poll
        emitted = emitted.Where(e => e.TrueIdx >= 1 && e.TrueIdx <= trueBeats).ToList();   // score only the window every strategy has had time to cover
        var fresh = emitted.Where(e => !e.Stale).ToList();
        var distinct = new HashSet<long>(emitted.Select(e => e.TrueIdx));
        int dups = emitted.Count - distinct.Count;
        int skipped = 0;
        for (long n = 1; n <= trueBeats; n++) if (!distinct.Contains(n)) skipped++;
        var lat = emitted.Where(e => !e.Stale).Select(e => (e.Tick - e.TrueIdx * truePeriod) * 1000).OrderBy(x => x).ToList();
        int disc = strategy is BeatNumberCursorCrossings b ? b.Discontinuities : 0;
        return new GridSimResult(style.ToString(), strategyName, consumer.Name, trueBeats, fresh.Count, emitted.Count(e => e.Stale), dups, skipped,
            Stats.Percentile(lat, 0.5), Stats.Percentile(lat, 0.95), disc, count);
    }
}
