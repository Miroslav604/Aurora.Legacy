namespace Aurora.Audio;

/// <summary>
/// Four-tier confidence rating for the fused rhythm estimate, derived by <c>RhythmFusionEngine</c>.
/// Aurora.Show uses this to select its trigger strategy.
/// </summary>
public enum RhythmReliability
{
    /// <summary>
    /// No usable rhythm signal. Fused confidence below 0.25, or no detectors above the
    /// minimum threshold. Aurora.Show falls back to timer-driven triggers.
    /// </summary>
    None,

    /// <summary>
    /// Transient energy is detectable but no stable BPM has been established.
    /// Fused confidence 0.25–0.44, or Detector A is inactive.
    /// Aurora.Show may use energy-rise triggers but not beat-sync.
    /// </summary>
    TransientOnly,

    /// <summary>
    /// BPM is estimated but not fully corroborated. Fused confidence 0.45–0.64,
    /// or only one detector is contributing. Tempo-driven lighting effects are safe
    /// but tight beat-sync (e.g. strobe on beat) may drift.
    /// </summary>
    Approximate,

    /// <summary>
    /// BPM is stable and corroborated by at least two detectors (or by one detector with
    /// sustained high confidence and stability). Beat-sync lighting is reliable.
    /// </summary>
    Stable,
}
