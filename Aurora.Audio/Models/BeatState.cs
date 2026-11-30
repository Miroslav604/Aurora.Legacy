namespace Aurora.Audio;

/// <summary>Beat timing and bar position published in each <see cref="AudioSnapshot"/>.</summary>
/// <remarks>
/// Beat events originate exclusively from Detector A (BeatTracker PLL).
/// The fusion engine may hold phase and BeatCount frozen when Detector A is inactive —
/// consumers should check <see cref="IsBeat"/> rather than inferring beats from phase transitions.
/// </remarks>
public readonly record struct BeatState
{
    /// <summary>
    /// <c>true</c> for exactly one frame per detected beat.
    /// Always <c>false</c> when Detector A is not active (Unlocked state).
    /// </summary>
    public bool IsBeat { get; init; }

    /// <summary>
    /// Monotonically increasing beat counter. Never decrements; not reset on lock-loss.
    /// Frozen (not incremented) while Detector A is inactive.
    /// </summary>
    public long BeatCount { get; init; }

    /// <summary>Fused rhythm confidence [0, 1]. See <see cref="RhythmReliability"/> for tier thresholds.</summary>
    public float Confidence { get; init; }

    /// <summary>
    /// BPM stability [0, 1] — stddev of the last 30 fused BPM values, normalised.
    /// 1.0 = perfectly constant; 0.0 = stddev ≥ 5 BPM.
    /// </summary>
    public float Stability { get; init; }

    /// <summary>
    /// Beat phase [0, 1): 0 at the beat, advancing toward 1 over the beat interval.
    /// Driven by Detector A's PLL when active; held by a fused-BPM accumulator when inactive.
    /// 0 when Detector A is in Unlocked state.
    /// </summary>
    public float Phase { get; init; }

    /// <summary>
    /// Beat position within the bar: 1–4 in 4/4 time.
    /// 0 before the first confirmed beat in the current session.
    /// </summary>
    public int BeatInBar { get; init; }

    /// <summary><c>true</c> on the frame where <see cref="BeatInBar"/> == 1 (first beat of a new bar).</summary>
    public bool IsBarBoundary { get; init; }

    /// <summary>
    /// Bars counted since tracking started (or since the last Unlocked reset).
    /// 0 when Detector A is in Unlocked state.
    /// </summary>
    public int BarIndex { get; init; }

    /// <summary><see cref="BarIndex"/> / 4 — increments every 4 bars.</summary>
    public int Phrase4Index { get; init; }

    /// <summary><see cref="BarIndex"/> / 8 — increments every 8 bars.</summary>
    public int Phrase8Index { get; init; }

    /// <summary><see cref="BarIndex"/> / 16 — increments every 16 bars.</summary>
    public int Phrase16Index { get; init; }
}
