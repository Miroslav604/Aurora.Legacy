namespace Aurora.Audio.Processing;

/// <summary>
/// Computes spectral band ratios, the energy delta, and a coarse music section classification.
/// </summary>
/// <remarks>
/// Section classification intentionally emits only Silent, LowEnergy, and Groove.
/// Structural classification (builds, drops, breakdowns) requires genre-specific threshold
/// tuning that does not generalise. Drop and build responses are handled in Aurora.Show
/// by composing EnergyDelta, BassRatio, Transient, and Percussion signals.
/// </remarks>
internal sealed class EnergyEstimator
{
    // Long-term EMA: α = 0.998 → τ ≈ 500 frames (~5.8 s). Stable baseline for delta normalisation.
    private const float LongTermAlpha  = 0.998f;

    // Slow EMA: α = 0.9994 → τ ≈ 1667 frames (~19.4 s at 86 Hz). Tracks sustained intensity.
    private const float SlowAlpha = 0.9994f;

    // Below this overall RMS the signal is treated as low-energy regardless of spectral content.
    private const float LowEnergyThreshold = 0.05f;
    private const float Eps = 1e-9f;

    private float _longTermEnergy;
    private float _slowEnergy;
    private int   _frameCount;

    /// <summary>
    /// Update energy estimates and return derived values for the current hop.
    /// </summary>
    /// <param name="energy">Energy state from <c>EnergyAnalyser</c> for this frame.</param>
    /// <param name="deltaSeconds">Elapsed seconds since the previous frame.</param>
    /// <returns>
    /// Band ratios (bass/mid/high), energy delta, section classification, and section confidence.
    /// </returns>
    public (float bassRatio, float midRatio, float highRatio,
            float energyDelta, float energySlow,
            MusicEnergyState section, float sectionConfidence)
        Update(EnergyState energy, float deltaSeconds)
    {
        _frameCount++;

        // Fractional energy by spectral region; sums to ~1.0
        float total     = energy.SubBass + energy.Bass + energy.LowMid + energy.Mid
                        + energy.HighMid + energy.High + energy.Air + Eps;
        float bassRatio = (energy.SubBass + energy.Bass) / total;
        float midRatio  = (energy.LowMid + energy.Mid + energy.HighMid) / total;
        float highRatio = (energy.High + energy.Air) / total;

        // Energy delta: how much has the signal jumped relative to the long-term baseline?
        // Using prev (before update) isolates the current frame's contribution from the EMA.
        float prev = _longTermEnergy;
        _longTermEnergy = LongTermAlpha * _longTermEnergy + (1f - LongTermAlpha) * energy.Overall;
        float energyDelta = Math.Clamp(
            (energy.Overall - prev) / (prev + Eps), -1f, 1f);

        // Slow envelope: ~20 s EMA. Reflects sustained intensity rather than transient spikes.
        _slowEnergy = SlowAlpha * _slowEnergy + (1f - SlowAlpha) * energy.Overall;

        var (section, sectionConf) = ClassifySection(energy, energyDelta);
        return (bassRatio, midRatio, highRatio, energyDelta, _slowEnergy, section, sectionConf);
    }

    private (MusicEnergyState, float) ClassifySection(EnergyState energy, float energyDelta)
    {
        bool isSilent = energy.Overall < 0.015f;

        if (isSilent)
            return (MusicEnergyState.Silent, 1f);

        if (energy.Overall < LowEnergyThreshold)
            return (MusicEnergyState.LowEnergy, 1f);

        // Discard the first 20 frames while EMAs converge
        if (_frameCount < 20)
            return (MusicEnergyState.Unknown, 0f);

        // MVP: anything above low-energy threshold is Groove.
        // Confidence nudged upward by a positive energy delta (rising energy = more confident groove).
        float conf = Math.Clamp(0.6f + energyDelta * 0.3f, 0.3f, 1f);
        return (MusicEnergyState.Groove, conf);
    }
}
