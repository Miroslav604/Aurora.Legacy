namespace Aurora.Audio.Bench.Experimental;

// EXPERIMENTAL MODEL — not production code. Demonstrates beat crossings derived from a predictive beat grid and,
// specifically, what happens to them when the grid is revised between two consumer polls.

/// <summary>
/// A linear beat model: beat <c>AnchorBeat</c> occurs at <c>AnchorTime</c>, beats are <c>Period</c> seconds apart.
/// Beat numbers are the stable identity of a beat across revisions within one <c>Epoch</c>.
/// </summary>
public sealed record GridModel(int Revision, int Epoch, double AnchorTime, long AnchorBeat, double Period)
{
    public double PositionAt(double t) => AnchorBeat + (t - AnchorTime) / Period;
    public double TimeOfBeat(long n) => AnchorTime + (n - AnchorBeat) * Period;

    /// <summary>The tracker moves the beat grid by <paramref name="shiftSeconds"/> (positive = beats now occur later). Numbering is kept; position is NOT continuous.</summary>
    public GridModel PhaseCorrected(double shiftSeconds) => this with { Revision = Revision + 1, AnchorTime = AnchorTime + shiftSeconds };

    /// <summary>Tempo revised at <paramref name="at"/>; re-anchored on the next whole beat so that position is continuous at <paramref name="at"/>.</summary>
    public GridModel TempoChanged(double at, double newPeriod)
    {
        double pos = PositionAt(at);
        long n0 = (long)Math.Ceiling(pos);
        return this with { Revision = Revision + 1, Period = newPeriod, AnchorBeat = n0, AnchorTime = at + (n0 - pos) * newPeriod };
    }

    /// <summary>A discontinuity (e.g. the tracker switches octave and renumbers): new epoch, numbering restarts at 0.</summary>
    public GridModel Renumbered(double at, double newPeriod) =>
        new(Revision + 1, Epoch + 1, at, 0, newPeriod);
}

/// <summary>The outcome of asking a crossing strategy for the beats that passed since the last poll.</summary>
public sealed record Crossing(long Beat, int Epoch, double GridTime, double Lateness, bool Stale);

public interface ICrossingStrategy
{
    /// <summary>Beats that have crossed by <paramref name="now"/> according to the grid current at <paramref name="now"/>.</summary>
    IReadOnlyList<Crossing> Poll(GridModel grid, double now);
}

/// <summary>
/// The tempting design: report every beat whose time lies in (previous poll, now] on the current grid. Correct while
/// the grid is stable; a revision between polls moves beats across the poll boundary and causes duplicates and skips.
/// </summary>
public sealed class TimeWindowCrossings : ICrossingStrategy
{
    private double _last = double.NaN;

    public IReadOnlyList<Crossing> Poll(GridModel grid, double now)
    {
        var list = new List<Crossing>();
        if (double.IsNaN(_last)) { _last = now; return list; }
        long first = (long)Math.Floor(grid.PositionAt(_last)) - 1;
        long last  = (long)Math.Ceiling(grid.PositionAt(now)) + 1;
        for (long n = first; n <= last; n++)
        {
            double t = grid.TimeOfBeat(n);
            if (t > _last && t <= now) list.Add(new Crossing(n, grid.Epoch, t, now - t, false));
        }
        _last = now;
        return list;
    }
}

/// <summary>
/// Proposed semantics: a beat is identified by its number; the consumer remembers the last number it was shown and
/// receives every number in (cursor, floor(position(now))] exactly once. A beat the revised grid places in the past
/// is delivered late, with its lateness, and the consumer decides (via <c>maxLateness</c>) whether it is still worth
/// acting on. A new epoch is reported as a discontinuity: the cursor re-seats without emitting.
/// </summary>
public sealed class BeatNumberCursorCrossings : ICrossingStrategy
{
    private readonly double _maxLateness;
    private long _cursor = long.MinValue;
    private int _epoch = -1;

    public int Discontinuities { get; private set; }

    public BeatNumberCursorCrossings(double maxLateness = 0.25) => _maxLateness = maxLateness;

    public IReadOnlyList<Crossing> Poll(GridModel grid, double now)
    {
        var list = new List<Crossing>();
        long nNow = (long)Math.Floor(grid.PositionAt(now));
        if (_cursor == long.MinValue || grid.Epoch != _epoch)
        {
            if (_cursor != long.MinValue) Discontinuities++;
            _cursor = nNow; _epoch = grid.Epoch;
            return list;
        }
        for (long n = _cursor + 1; n <= nNow; n++)
        {
            double t = grid.TimeOfBeat(n);
            double late = now - t;
            list.Add(new Crossing(n, grid.Epoch, t, late, late > _maxLateness));
        }
        if (nNow > _cursor) _cursor = nNow;   // never moves backwards: a revision that lowers position cannot re-emit
        return list;
    }
}
