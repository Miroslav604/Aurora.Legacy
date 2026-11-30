namespace Aurora.Audio;

/// <summary>Fused BPM estimate published in each <see cref="AudioSnapshot"/>.</summary>
public readonly record struct BpmState
{
    /// <summary>
    /// Fused BPM, clamped to [60, 180]. 120 before any active detector output is available.
    /// Rate-limited to 0.5 BPM/frame for small unconfirmed drift; snaps immediately on
    /// gate-accepted changes to preserve beat-sync accuracy.
    /// </summary>
    public float Bpm { get; init; }

    /// <summary>Fused confidence [0, 1]. See <see cref="RhythmReliability"/> for tier thresholds.</summary>
    public float Confidence { get; init; }

    /// <summary>
    /// BPM stability [0, 1] — computed from stddev of last 30 fused BPM values.
    /// 1.0 = perfectly constant tempo over the last ~350 ms; 0.0 = stddev ≥ 5 BPM.
    /// </summary>
    public float Stability { get; init; }

    /// <summary>True when at least one detector is active and contributing a BPM estimate.</summary>
    public bool IsActive { get; init; }
}
