namespace Aurora.Audio.Processing;

/// <summary>
/// Shared per-hop input consumed by all three rhythm detectors.
/// Assembled in <c>AudioService.ProcessFrame</c> from <c>OnsetDetector</c> and <c>EnergyAnalyser</c> output.
/// No detector accesses raw PCM, FFT magnitudes, or upstream buffers directly.
/// </summary>
internal readonly struct BeatFrame
{
    /// <summary>Wall-clock timestamp of this audio hop.</summary>
    public DateTimeOffset Timestamp { get; init; }

    /// <summary>
    /// <c>true</c> when the onset detector fired for this frame (one-frame delay peak detection).
    /// Used by Detector A (BeatTracker) for IBI tracking and PLL triggering.
    /// </summary>
    public bool IsOnset { get; init; }

    /// <summary>
    /// Continuous ODF (onset detection function) strength [0, 1] — non-zero even between onsets.
    /// Used by Detector B (OnsetEnvelopeAutocorrelator) as its autocorrelation input signal.
    /// </summary>
    public float OnsetStrength { get; init; }

    /// <summary>Half-wave rectified full-spectrum spectral flux (raw, not normalised).</summary>
    public float SpectralFlux { get; init; }

    /// <summary>Half-wave rectified bass-band [20–250 Hz] spectral flux (raw, not normalised).</summary>
    public float BassFlux { get; init; }

    /// <summary>
    /// Bass flux normalised by its rolling 2-second mean.
    /// Values > 1.0 indicate above-average bass activity. Used by Detector A to gate bass-weighted onsets.
    /// </summary>
    public float NormBassFlux { get; init; }

    /// <summary>
    /// Overall linear RMS energy [0, 1] of the raw PCM samples.
    /// Used by Detector C (EnergyPeriodicityDetector) as its autocorrelation input signal.
    /// </summary>
    public float OverallEnergy { get; init; }

    /// <summary>
    /// <c>true</c> when <see cref="OverallEnergy"/> is below 0.015 (≈ −36 dB).
    /// All detectors suppress output and let their envelopes decay during silence.
    /// </summary>
    public bool IsSilent { get; init; }
}
