namespace Aurora.Audio;

/// <summary>
/// Coarse music energy section classification produced by <c>EnergyEstimator</c>.
/// </summary>
/// <remarks>
/// Aurora.Audio deliberately does not classify musical structure (builds, drops, breakdowns).
/// Section classification requires genre-specific threshold tuning that never converges reliably.
/// Drop and build responses belong in Aurora.Show: compose <see cref="EnergyState.EnergyDelta"/>,
/// <see cref="EnergyState.BassRatio"/>, <see cref="EnergyState.Transient"/>, and
/// <see cref="EnergyState.Percussion"/> signals through <c>TransitionProfile.MusicSettings</c>.
/// </remarks>
public enum MusicEnergyState
{
    /// <summary>Classification unavailable — pipeline still in warmup or no signal.</summary>
    Unknown   = 0,

    /// <summary>No audible signal; RMS below silence floor (0.015 linear ≈ −36 dB).</summary>
    Silent    = 1,

    /// <summary>Signal present but very low energy (overall RMS &lt; 0.05).</summary>
    LowEnergy = 2,

    /// <summary>Sustained mid-energy: music is playing at normal dance-floor level.</summary>
    Groove    = 3,
}
