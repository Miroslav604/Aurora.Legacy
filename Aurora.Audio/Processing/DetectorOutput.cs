namespace Aurora.Audio.Processing;

/// <summary>
/// Standardised output contract from each rhythm detector to <c>RhythmFusionEngine</c>.
/// Detectors B and C produce only this struct; Detector A produces this plus full
/// <see cref="BeatState"/> and <see cref="BpmState"/> (it is also the beat pulse source).
/// </summary>
internal readonly struct DetectorOutput
{
    /// <summary>BPM candidate from this detector. 0 when inactive.</summary>
    public float Bpm { get; init; }

    /// <summary>
    /// Detector confidence [0, 1]. Values below 0.10 are treated as inactive by the fusion engine.
    /// Values below 0.40 do not qualify for the corroboration check for <c>Stable</c> reliability.
    /// </summary>
    public float Confidence { get; init; }

    /// <summary><c>true</c> once the detector has cleared its warmup period and has a valid estimate.</summary>
    public bool IsActive { get; init; }

    /// <summary>
    /// Timestamp of the last frame on which this detector was active.
    /// The fusion engine treats detectors as stale if not updated within 4 seconds.
    /// </summary>
    public DateTimeOffset LastUpdated { get; init; }

    /// <summary>
    /// <c>true</c> when Detector A's PLL is in the Locked state.
    /// Only meaningful for Detector A's output — always <c>false</c> for B and C.
    /// Used by <c>RhythmFusionEngine</c> to derive <see cref="TempoState"/>.
    /// </summary>
    public bool IsLocked { get; init; }
}
