namespace Aurora.Audio;

/// <summary>
/// Per-frame energy analysis: spectrum, named bands, ratios, transient, percussion, and section.
/// </summary>
/// <remarks>
/// Produced by <c>EnergyAnalyser</c> (spectrum + named bands + transient), then enriched by
/// <c>PercussionDetector</c>, <c>EnergyEstimator</c> (ratios, delta, section), and
/// <c>EnergyAnalyser</c> again for the transient. All fields are assembled before the
/// snapshot is published.
/// </remarks>
public readonly record struct EnergyState
{
    /// <summary>
    /// 64-band log-spaced spectrum [20 Hz – 20 kHz], each band normalised to [0, 1].
    /// Band 0 is the lowest frequency; band 63 is the highest.
    /// </summary>
    public SpectrumBands Spectrum { get; init; }

    /// <summary>Overall RMS energy [0, 1] of the raw PCM samples in this hop.</summary>
    public float Overall { get; init; }

    /// <summary>RMS energy of the sub-bass band [20–60 Hz], normalised to [0, 1].</summary>
    public float SubBass { get; init; }

    /// <summary>RMS energy of the bass band [60–250 Hz], normalised to [0, 1].</summary>
    public float Bass { get; init; }

    /// <summary>RMS energy of the low-mid band [250–500 Hz], normalised to [0, 1].</summary>
    public float LowMid { get; init; }

    /// <summary>RMS energy of the mid band [500–2000 Hz], normalised to [0, 1].</summary>
    public float Mid { get; init; }

    /// <summary>RMS energy of the high-mid band [2–4 kHz], normalised to [0, 1].</summary>
    public float HighMid { get; init; }

    /// <summary>RMS energy of the high band [4–8 kHz], normalised to [0, 1].</summary>
    public float High { get; init; }

    /// <summary>RMS energy of the air band [8–16 kHz], normalised to [0, 1].</summary>
    public float Air { get; init; }

    /// <summary>
    /// Fraction of total spectral energy in the bass region (SubBass + Bass).
    /// [0, 1]; high values indicate bass-heavy material (kick-heavy EDM, reggae, etc.).
    /// </summary>
    public float BassRatio { get; init; }

    /// <summary>Fraction of total spectral energy in the mid region (LowMid + Mid + HighMid).</summary>
    public float MidRatio { get; init; }

    /// <summary>Fraction of total spectral energy in the high region (High + Air).</summary>
    public float HighRatio { get; init; }

    /// <summary>
    /// Normalised energy change from the previous long-term baseline to the current frame.
    /// Positive = energy rise; negative = energy drop. Clamped to [−1, 1].
    /// Computed as <c>(overall − prevLongTerm) / (prevLongTerm + ε)</c>.
    /// </summary>
    public float EnergyDelta { get; init; }

    /// <summary>
    /// Slow energy envelope — exponential moving average over ~20 s.
    /// Reflects sustained intensity: loud sections stay high, breakdowns gradually decay.
    /// Range [0, 1].
    /// </summary>
    public float EnergySlow { get; init; }

    /// <summary>Coarse music section classification: Unknown, Silent, LowEnergy, or Groove.</summary>
    public MusicEnergyState Section { get; init; }

    /// <summary>Classifier confidence for <see cref="Section"/> [0, 1].</summary>
    public float SectionConfidence { get; init; }

    /// <summary>
    /// Spectral flux transient detection. <see cref="TransientState.IsHit"/> is true when
    /// normalised spectral flux exceeds 0.15 of the rolling peak flux.
    /// </summary>
    public TransientState Transient { get; init; }

    /// <summary>
    /// Per-instrument hit detection (kick, snare, hat, impact), or <c>null</c> during pipeline warmup.
    /// </summary>
    public PercussionState? Percussion { get; init; }
}
