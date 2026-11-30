namespace Aurora.Audio;

/// <summary>
/// Raw output from one rhythm detector before fusion. Exposed in <see cref="RhythmState"/>
/// for diagnostics and dashboard display.
/// </summary>
public readonly record struct RhythmDetectorState
{
    /// <summary>BPM candidate from this detector, or 0 when inactive.</summary>
    public float Bpm { get; init; }

    /// <summary>
    /// Detector confidence [0, 1]. Values below 0.40 do not qualify for the
    /// corroboration check in <c>RhythmFusionEngine</c>.
    /// </summary>
    public float Confidence { get; init; }

    /// <summary><c>true</c> once the detector has cleared its warmup period and has a valid estimate.</summary>
    public bool IsActive { get; init; }
}
