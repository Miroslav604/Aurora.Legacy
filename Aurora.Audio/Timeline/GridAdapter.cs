namespace Aurora.Audio;

/// <summary>
/// Builds the authoritative <see cref="BeatGrid"/> from the existing rhythm detectors' output, without changing them.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it trusts.</b> The detectors publish a fused BPM (a confidence-weighted blend of three estimators) and a
/// beat pulse with phase that comes from only one of them; the two can disagree (Stage 0, defect D3). The adapter
/// therefore trusts neither as a model: it uses only the <i>observed beats</i> — the <c>IsBeat</c> pulses, which are
/// what Show would act on — and fits the grid to them. The period is the median of the recent observed beat intervals
/// (each divided by the whole number of beats it spans), the phase is the latest observed beat. The fused BPM is kept
/// as a diagnostic (<see cref="BeatGrid.PublishedBpm"/>) and never enters the model.
/// </para>
/// <para>
/// <b>Observation time.</b> The onset detector confirms a peak one frame late, so a beat flagged on a hop was heard
/// on the hop before it: the observed beat time is the flagged hop's end minus <see cref="DetectionDelayHops"/> hops.
/// This is a property of the detector (documented in <c>OnsetDetector</c>) and was measured in Stage 0 (flagged beats
/// arrive +16.5 ms after the true beat with ideal timestamps); it is unrelated to the device timestamp semantics.
/// </para>
/// <para>
/// <b>Numbering.</b> Beats are numbered by the grid, not taken from the detector's counter (which does not advance for
/// a missed beat): an observation that is <i>k</i> periods after the previous one is beat number +<i>k</i>. Extra
/// pulses closer than half a period are ghosts and are ignored; pulses that do not fall on the grid are ignored until
/// four in a row do not, at which point the grid is abandoned and rebuilt (new grid epoch) — unless the off-grid pulses
/// agree with each other at whole periods, in which case the music's phase has slipped and the grid is re-anchored as an
/// ordinary revision (same grid epoch, numbering continues).
/// </para>
/// <para>
/// <b>Limitations.</b> The grid is only as good as the pulses; it inherits the detectors' octave and re-acquisition
/// problems (Stage 0: no re-acquisition after large tempo steps, half-time publication). Bars are counted, not
/// detected. This is an adapter for Stage 1, to be replaced when the rhythm algorithms are.
/// </para>
/// </remarks>
internal sealed class GridAdapter
{
    public const double DetectionDelayHops = 1.5;
    private const double GhostFraction = 0.5;          // closer than this many periods → not a beat of the grid
    private const double OnGridTolerance = 0.30;       // allowed fractional-period error of an on-grid observation
    private const int MaxSkippedBeats = 8;             // a longer silence is a re-acquisition, not a gap
    private const int RebuildAfterInconsistent = 4;
    private const double SlipTolerance = 0.15;        // how well off-grid observations must agree with each other to count as a phase slip
    private const int IntervalWindow = 8;

    private readonly BeatTimeline _timeline;
    private readonly Action<GridState, AudioTime>? _onState;

    private BeatGrid _grid = BeatGrid.None;
    private int _gridEpoch;
    private bool _epochHasGrid;
    private int _audioEpoch;
    private readonly List<double> _intervals = new();
    private readonly List<double> _recent = new();      // recent raw observation times (seconds), bootstrap + rebuild
    private int _inconsistent;
    private readonly List<double> _offGrid = new();      // consecutive observations that missed the grid, for phase-slip detection
    private GridState _reported = GridState.None;

    public long Observations { get; private set; }
    public long GhostsIgnored { get; private set; }
    public long OffGridIgnored { get; private set; }
    public long Rebuilds { get; private set; }

    public GridAdapter(BeatTimeline timeline, Action<GridState, AudioTime>? onStateChange = null, int startGridEpoch = 0)
    {
        _gridEpoch = startGridEpoch;
        _timeline = timeline;
        _onState = onStateChange;
    }

    /// <summary>A new audio epoch began: numbering restarts, nothing carries over.</summary>
    public void ResetForEpoch(int audioEpoch, AudioTime at)
    {
        _audioEpoch = audioEpoch;
        _gridEpoch++;
        _epochHasGrid = false;
        _grid = BeatGrid.None with { GridEpoch = _gridEpoch, AudioEpoch = audioEpoch };
        _intervals.Clear(); _recent.Clear(); _inconsistent = 0; _offGrid.Clear();
        _timeline.Publish(_grid);
        Report(GridState.None, at);
    }

    /// <summary>Called for every processed hop, after the snapshot is built.</summary>
    public void Observe(AudioSnapshot s, AudioTime hopEnd, double hopSeconds)
    {
        if (s.Rhythm.Beat.IsBeat) AddObservation(s, hopEnd.AddSeconds(-DetectionDelayHops * hopSeconds));
        Report(_grid.StateAt(hopEnd), hopEnd);
    }

    private void Report(GridState state, AudioTime at)
    {
        if (state == _reported) return;
        _reported = state;
        _onState?.Invoke(state, at);
    }

    private static GridState StateFor(AudioSnapshot s) =>
        s.Rhythm.Tempo == TempoState.Locked && s.Rhythm.Reliability >= RhythmReliability.Approximate ? GridState.Locked : GridState.Acquiring;

    private void AddObservation(AudioSnapshot s, AudioTime time)
    {
        Observations++;
        double t = time.Seconds;
        _recent.Add(t);
        if (_recent.Count > 8) _recent.RemoveAt(0);

        bool usable = _grid.State is not (GridState.None or GridState.Lost) && _grid.StateAt(time) != GridState.Lost;
        if (!usable) { TryBuild(s, time); return; }

        double p = _grid.PeriodSeconds;
        double dt = t - _grid.LastEvidence.Seconds;
        long k = (long)Math.Round(dt / p);
        if (dt < GhostFraction * p || k < 1) { GhostsIgnored++; return; }
        if (k > MaxSkippedBeats) { TryBuild(s, time); return; }

        double err = dt - k * p;
        double sample = dt / k;
        if (Math.Abs(err) > OnGridTolerance * p)
        {
            OffGridIgnored++;
            _offGrid.Add(t); if (_offGrid.Count > RebuildAfterInconsistent) _offGrid.RemoveAt(0);
            if (PhaseSlipped(p, out double slipSample)) sample = slipSample;      // consistent among themselves: the beats moved, the grid follows
            else
            {
                if (++_inconsistent >= RebuildAfterInconsistent) { Rebuilds++; _grid = _grid with { State = GridState.Lost }; TryBuild(s, time); }
                return;
            }
        }
        _inconsistent = 0; _offGrid.Clear();

        _intervals.Add(sample);
        if (_intervals.Count > IntervalWindow) _intervals.RemoveAt(0);
        double period = Median(_intervals);
        long beat = _grid.AnchorBeat + k;
        double jump = t - _grid.BeatTime(beat);          // how far the previous prediction was from this observation

        Publish(_grid with
        {
            Revision = _grid.Revision + 1, State = StateFor(s),
            AnchorTime = time, AnchorBeat = beat, PeriodSeconds = period,
            LastEvidence = time, PhaseJumpSeconds = jump,
            BaseConfidence = Math.Clamp(s.Rhythm.Beat.Confidence, 0f, 1f), PublishedBpm = s.Rhythm.Bpm.Bpm,
        }, time);
    }

    /// <summary>
    /// The last three observations all missed the grid but agree with <i>each other</i> at whole multiples of the period:
    /// the music's phase has slipped (a detector re-phasing after a dropout, a DJ nudge), it is not noise. The grid is
    /// then re-anchored on the newest observation as an ordinary revision (same grid epoch, beat numbers continue) instead
    /// of waiting to be abandoned and rebuilt, which would renumber and cost several beats of wrong phase.
    /// </summary>
    private bool PhaseSlipped(double p, out double intervalSample)
    {
        intervalSample = 0;
        int n = _offGrid.Count;
        if (n < 3) return false;
        double d1 = _offGrid[n - 2] - _offGrid[n - 3], d2 = _offGrid[n - 1] - _offGrid[n - 2];
        long k1 = (long)Math.Round(d1 / p), k2 = (long)Math.Round(d2 / p);
        if (k1 < 1 || k2 < 1 || k1 > MaxSkippedBeats || k2 > MaxSkippedBeats) return false;
        if (Math.Abs(d1 - k1 * p) > SlipTolerance * p || Math.Abs(d2 - k2 * p) > SlipTolerance * p) return false;
        intervalSample = d2 / k2;
        return true;
    }

    private void TryBuild(AudioSnapshot s, AudioTime time)
    {
        if (_recent.Count < 3) return;
        double i1 = _recent[^1] - _recent[^2], i2 = _recent[^2] - _recent[^3];
        if (i1 < 0.2 || i1 > 1.6 || i2 < 0.2 || i2 > 1.6) return;
        if (Math.Abs(i1 - i2) > 0.2 * Math.Max(i1, i2)) return;

        if (_epochHasGrid) _gridEpoch++;
        _epochHasGrid = true;
        _intervals.Clear(); _intervals.Add(i2); _intervals.Add(i1);
        _inconsistent = 0; _offGrid.Clear();
        int inBar = s.Rhythm.Beat.BeatInBar is >= 1 and <= 4 ? s.Rhythm.Beat.BeatInBar : 1;

        Publish(new BeatGrid
        {
            GridEpoch = _gridEpoch, AudioEpoch = _audioEpoch, Revision = _grid.Revision + 1, State = StateFor(s),
            AnchorTime = time, AnchorBeat = 0, PeriodSeconds = Median(_intervals),
            BarAnchorBeat = -(inBar - 1), BarSource = BarSource.Counted,
            LastEvidence = time, PhaseJumpSeconds = 0,
            BaseConfidence = Math.Clamp(s.Rhythm.Beat.Confidence, 0f, 1f), PublishedBpm = s.Rhythm.Bpm.Bpm,
        }, time);
    }

    private void Publish(BeatGrid g, AudioTime at)
    {
        _grid = g;
        _timeline.Publish(g);
        Report(g.StateAt(at), at);
    }

    private static double Median(List<double> v)
    {
        var a = v.OrderBy(x => x).ToArray();
        return a.Length % 2 == 1 ? a[a.Length / 2] : 0.5 * (a[a.Length / 2 - 1] + a[a.Length / 2]);
    }
}
