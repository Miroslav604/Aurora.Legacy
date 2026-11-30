namespace Aurora.Audio;

/// <summary>Complete rhythm analysis result published in each <see cref="AudioSnapshot"/>.</summary>
public readonly record struct RhythmState
{
    /// <summary>Beat timing, phase, bar position, and fused confidence.</summary>
    public BeatState Beat { get; init; }

    /// <summary>Fused BPM, confidence, stability, and active flag.</summary>
    public BpmState Bpm { get; init; }

    /// <summary>Four-tier reliability rating derived from multi-detector agreement.</summary>
    public RhythmReliability Reliability { get; init; }

    /// <summary>
    /// Coarse lock-quality state for Aurora.Show policy decisions.
    /// Derived from Detector A lock state, reliability, and BPM stability.
    /// Use to gate bar/phrase-quantized transitions.
    /// </summary>
    public TempoState Tempo { get; init; }

    /// <summary>Raw output from Detector A (BeatTracker PLL) before fusion.</summary>
    public RhythmDetectorState DetectorA { get; init; }

    /// <summary>Raw output from Detector B (OnsetEnvelopeAutocorrelator) before fusion.</summary>
    public RhythmDetectorState DetectorB { get; init; }

    /// <summary>Raw output from Detector C (EnergyPeriodicityDetector) before fusion.</summary>
    public RhythmDetectorState DetectorC { get; init; }
}
