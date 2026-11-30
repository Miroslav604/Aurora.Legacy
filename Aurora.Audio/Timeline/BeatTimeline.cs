namespace Aurora.Audio;

/// <summary>
/// The read side of the beat model: holds the current immutable <see cref="BeatGrid"/> (replaced atomically by the
/// analysis thread) and answers position and crossing queries from any thread.
/// </summary>
internal sealed class BeatTimeline : IAudioTimeline
{
    private BeatGrid _grid = BeatGrid.None;

    public BeatGrid Grid => Volatile.Read(ref _grid);

    /// <summary>Writer only.</summary>
    public void Publish(BeatGrid grid) => Volatile.Write(ref _grid, grid);

    public MusicalPosition PositionAt(AudioTime t) => PositionOn(Grid, t);

    internal static MusicalPosition PositionOn(BeatGrid g, AudioTime t)
    {
        var state = g.StateAt(t);
        if (state is GridState.None or GridState.Lost || g.PeriodSeconds <= 0)
            return new MusicalPosition(g.GridEpoch, g.Revision, state, 0, 0, 0, 0, 0, 0, 0, g.BarSource, false, false);

        double pos = g.BeatPositionAt(t);
        long beat = (long)Math.Floor(pos);
        long rel = beat - g.BarAnchorBeat;
        long bar = FloorDiv(rel, g.BeatsPerBar);
        int inBar = (int)(rel - bar * g.BeatsPerBar) + 1;
        return new MusicalPosition(g.GridEpoch, g.Revision, state, pos, beat, pos - beat, inBar, bar, g.Bpm,
            g.ConfidenceAt(t), g.BarSource, state == GridState.Holding, true);
    }

    private static long FloorDiv(long a, long b) { long q = a / b; return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q; }

    public BeatCursor CreateCursor() => default;

    public BeatPollResult Poll(ref BeatCursor cursor, AudioTime now, Span<BeatCrossing> destination, TimeSpan maxLateness)
    {
        var g = Grid;
        if (g.State == GridState.None || g.PeriodSeconds <= 0) return default;

        long nNow = (long)Math.Floor(g.BeatPositionAt(now));
        if (!cursor.Initialised || cursor.GridEpoch != g.GridEpoch)
        {
            bool changed = cursor.Initialised;
            cursor.GridEpoch = g.GridEpoch;
            cursor.LastBeat = nNow;                         // re-seat on the present: nothing historic is replayed
            cursor.Initialised = true;
            return new BeatPollResult(0, 0, changed, false);
        }

        int count = 0, stale = 0;
        bool full = false;
        double limit = maxLateness.TotalSeconds;
        long n = cursor.LastBeat + 1;
        for (; n <= nNow; n++)
        {
            var time = g.BeatAudioTime(n);
            if (g.StateAt(time) == GridState.Lost) continue;         // no predictions beyond the hold limit; the cursor still moves on
            if (count == destination.Length) { full = true; break; }

            double late = now.SecondsSince(time);
            bool isStale = late > limit;
            if (isStale) stale++;
            long rel = n - g.BarAnchorBeat;
            destination[count++] = new BeatCrossing(g.GridEpoch, n, time, late, isStale,
                FloorDiv(rel, g.BeatsPerBar) * g.BeatsPerBar == rel,
                g.StateAt(time) == GridState.Holding, g.ConfidenceAt(time));
        }
        if (n - 1 > cursor.LastBeat) cursor.LastBeat = n - 1;       // never moves backwards: a lowered position cannot re-emit
        return new BeatPollResult(count, stale, false, full);
    }
}
