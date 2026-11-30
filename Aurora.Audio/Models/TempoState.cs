namespace Aurora.Audio;

/// <summary>
/// Coarse lock-quality classification for Aurora.Show policy decisions.
/// Derived from Detector A lock state, <see cref="RhythmReliability"/>, and BPM stability.
/// Consumed by TransitionEngine and MotionEngine to gate bar/phrase-quantized transitions.
/// </summary>
public enum TempoState
{
    /// <summary>
    /// Detector A is in Unlocked state. No bar counting; BarIndex is reset to 0.
    /// Timer fallback only — no bar/phrase quantization.
    /// </summary>
    Unlocked,

    /// <summary>
    /// Detector A is acquiring (Candidate state). BPM estimate exists but not yet stable.
    /// Use for subtle pulses only; do not trigger structural look changes.
    /// </summary>
    Locking,

    /// <summary>
    /// Detector A is Locked, reliability is Approximate or Stable, and BPM stability ≥ 0.60.
    /// Bar and phrase boundaries are trustworthy for quantized transitions.
    /// </summary>
    Locked,

    /// <summary>
    /// Was Locked but BPM stability or reliability dropped below threshold.
    /// Clock is held; avoid starting new quantized transitions.
    /// Reverts to Locking after a hold period (~4 s) if not recovered.
    /// </summary>
    Unstable,
}
