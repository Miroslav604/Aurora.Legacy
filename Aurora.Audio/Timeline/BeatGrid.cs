namespace Aurora.Audio;

/// <summary>Whether the stream is delivering usable audio. Distinguishes genuine silence from missing audio.</summary>
public enum AudioAvailability
{
    /// <summary>Started; no audio and no verdict yet.</summary>
    Starting,
    /// <summary>Audio with signal is arriving.</summary>
    Live,
    /// <summary>The capture is healthy but there is no signal: genuine digital silence, the device's silent flag, or no packets because nothing is playing. Distinguish with <see cref="AudioStatus.SilenceSource"/>.</summary>
    Silent,
    /// <summary>The capture failed or is being re-established; the samples being processed are synthetic.</summary>
    Interrupted,
    /// <summary>Not running.</summary>
    Stopped,
}

/// <summary>Why the stream reports <see cref="AudioAvailability.Silent"/>.</summary>
public enum SilenceSource
{
    None,
    /// <summary>The device flagged its packets as silent.</summary>
    DeviceFlag,
    /// <summary>Packets of (near-)zero samples were delivered.</summary>
    DigitalZeros,
    /// <summary>No packets arrived: nothing is rendering. The samples being processed are synthetic.</summary>
    NoPackets,
}

public enum GridState
{
    /// <summary>No grid: no rhythm has been established in this epoch.</summary>
    None,
    /// <summary>Beats are being observed but the underlying tempo estimate is not locked.</summary>
    Acquiring,
    /// <summary>Beats are being observed and the underlying estimate reports a lock.</summary>
    Locked,
    /// <summary>No beat has been observed for a while; the grid is extrapolating at its last period with decaying confidence.</summary>
    Holding,
    /// <summary>The hold limit passed with no evidence. The grid is kept only so late consumers can see what ended; it makes no predictions.</summary>
    Lost,
}

/// <summary>How the bar position of a grid was obtained. Never presented as more than it is.</summary>
public enum BarSource
{
    /// <summary>Beats modulo four from an arbitrary starting beat. Not a detected downbeat.</summary>
    Counted,
    /// <summary>Inferred from accent evidence (not produced by this stage).</summary>
    Inferred,
    /// <summary>Detected downbeat (not produced by this stage).</summary>
    Detected,
}

/// <summary>
/// One authoritative, immutable beat model: beat number <see cref="AnchorBeat"/> occurs at <see cref="AnchorTime"/>
/// and beats follow every <see cref="PeriodSeconds"/>. BPM and phase are the same object, so they cannot disagree.
/// </summary>
/// <remarks>
/// <para><b>Identity.</b> A beat is identified by its number within a <see cref="GridEpoch"/>. A revision changes
/// <i>when</i> a beat occurs, never which beat it is. When numbering has to restart (new audio epoch, re-acquisition
/// after the grid was lost, an incompatible tempo change), <see cref="GridEpoch"/> changes.</para>
/// <para><b>Revisions.</b> Every observed beat produces a new revision. <see cref="PhaseJumpSeconds"/> says how far
/// the previous grid's prediction was from the observation (positive: the beat arrived later than predicted).</para>
/// <para><b>State and confidence evolve with time</b> without republishing: use <see cref="StateAt"/> and
/// <see cref="ConfidenceAt"/>. After <see cref="LastEvidence"/> the grid is extrapolating.</para>
/// </remarks>
public sealed record BeatGrid
{
    public int GridEpoch { get; init; }
    /// <summary>The audio epoch this grid was built in.</summary>
    public int AudioEpoch { get; init; }
    public long Revision { get; init; }
    public GridState State { get; init; }

    public AudioTime AnchorTime { get; init; }
    public long AnchorBeat { get; init; }
    public double PeriodSeconds { get; init; }
    public double Bpm => PeriodSeconds > 0 ? 60.0 / PeriodSeconds : 0;
    public int BeatsPerBar { get; init; } = 4;
    /// <summary>Beat number whose position in the bar is 1 (counted from an arbitrary starting beat).</summary>
    public long BarAnchorBeat { get; init; }
    public BarSource BarSource { get; init; } = BarSource.Counted;

    /// <summary>The last time a beat was observed.</summary>
    public AudioTime LastEvidence { get; init; }
    public double PhaseJumpSeconds { get; init; }
    public double BaseConfidence { get; init; }

    /// <summary>The tempo the underlying detectors published when the revision was made. Diagnostic only: this grid's period comes from observed beats.</summary>
    public double PublishedBpm { get; init; }

    public const double HoldBeats = 8;
    public const double HoldAfterBeats = 1.6;           // beats of silence before Holding
    public const double ConfidenceDecaySeconds = 4.0;

    public double BeatTime(long beat) => AnchorTime.Seconds + (beat - AnchorBeat) * PeriodSeconds;
    public AudioTime BeatAudioTime(long beat) => AudioTime.FromSeconds(BeatTime(beat));
    public double BeatPositionAt(AudioTime t) => AnchorBeat + (t.Seconds - AnchorTime.Seconds) / PeriodSeconds;

    public GridState StateAt(AudioTime t)
    {
        if (State is GridState.None or GridState.Lost || PeriodSeconds <= 0) return State;
        double silent = t.SecondsSince(LastEvidence);
        if (silent > HoldBeats * PeriodSeconds) return GridState.Lost;
        if (silent > HoldAfterBeats * PeriodSeconds) return GridState.Holding;
        return State;
    }

    public double ConfidenceAt(AudioTime t)
    {
        var s = StateAt(t);
        if (s is GridState.None or GridState.Lost) return 0;
        double silent = Math.Max(0, t.SecondsSince(LastEvidence) - HoldAfterBeats * PeriodSeconds);
        return BaseConfidence * Math.Exp(-silent / ConfidenceDecaySeconds);
    }

    public static BeatGrid None { get; } = new() { State = GridState.None };
}

/// <summary>A point on the musical timeline.</summary>
public readonly record struct MusicalPosition(
    int GridEpoch,
    long Revision,
    GridState State,
    /// <summary>Continuous beat position (whole part = current beat number).</summary>
    double BeatPosition,
    long Beat,
    /// <summary>Fraction of the current beat elapsed, [0, 1).</summary>
    double Phase,
    /// <summary>1–<c>BeatsPerBar</c>, counted from an arbitrary starting beat (<see cref="BarSource"/>).</summary>
    int BeatInBar,
    long Bar,
    double Bpm,
    double Confidence,
    BarSource BarSource,
    /// <summary>True when the query time is later than the last observed beat by more than the grid's hold threshold, i.e. the position is a prediction.</summary>
    bool IsExtrapolated,
    bool IsValid);

/// <summary>A consumer's position in the beat sequence. Independent per consumer.</summary>
public struct BeatCursor
{
    public int GridEpoch;
    /// <summary>The highest beat number already shown to this consumer.</summary>
    public long LastBeat;
    internal bool Initialised;
}

/// <summary>A beat that has crossed according to the grid current at the time of the poll.</summary>
public readonly record struct BeatCrossing(
    int GridEpoch,
    long Beat,
    /// <summary>When the beat occurs (or occurred) on the current grid.</summary>
    AudioTime Time,
    /// <summary>How long before the poll time the beat was due. A revision can place a not-yet-shown beat in the past.</summary>
    double LatenessSeconds,
    /// <summary>Lateness exceeded the consumer's limit: the beat is reported so the count stays honest but is too old to act on.</summary>
    bool IsStale,
    bool IsBarStart,
    /// <summary>The beat is a prediction (no beat was observed near it).</summary>
    bool IsExtrapolated,
    double Confidence);

public readonly record struct BeatPollResult(
    int Count,
    int Stale,
    /// <summary>The grid epoch changed since the cursor's last poll; the cursor was re-seated without emitting.</summary>
    bool EpochChanged,
    /// <summary>The destination filled before all due beats were written; call again.</summary>
    bool DestinationFull);

/// <summary>The beat timeline: one coherent model of tempo, phase and bar position.</summary>
public interface IAudioTimeline
{
    BeatGrid Grid { get; }

    /// <summary>The musical position at an arbitrary monotonic time (past or future). Pure; may step backwards when the grid is revised — use <see cref="Poll"/> for triggers.</summary>
    MusicalPosition PositionAt(AudioTime t);

    BeatCursor CreateCursor();

    /// <summary>
    /// The beats that have crossed since <paramref name="cursor"/> as of <paramref name="now"/> (pass a later time to look ahead).
    /// Each beat number is returned at most once per cursor: a revision that lowers the position cannot re-emit, a revision that
    /// puts an unshown beat in the past delivers it late (flagged stale beyond <paramref name="maxLateness"/>), and a change of
    /// grid epoch re-seats the cursor without emitting.
    /// </summary>
    BeatPollResult Poll(ref BeatCursor cursor, AudioTime now, Span<BeatCrossing> destination, TimeSpan maxLateness);
}
