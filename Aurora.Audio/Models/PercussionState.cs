namespace Aurora.Audio;

/// <summary>
/// Per-instrument percussion detection state for the current hop.
/// <c>null</c> in <see cref="EnergyState.Percussion"/> during the first 16 warmup frames.
/// </summary>
public readonly record struct PercussionState
{
    /// <summary>
    /// Kick drum envelope strength [0, 1]. Rises instantly on a kick hit (5 ms attack),
    /// decays exponentially with τ ≈ 150 ms. Non-zero between hits.
    /// </summary>
    public float KickStrength { get; init; }

    /// <summary>Snare/backbeat envelope strength [0, 1]. Decay τ ≈ 100 ms.</summary>
    public float SnareStrength { get; init; }

    /// <summary>Hi-hat/cymbal envelope strength [0, 1]. Decay τ ≈ 60 ms.</summary>
    public float HiHatStrength { get; init; }

    /// <summary>
    /// Broad-spectrum impact envelope strength [0, 1]. Fires on drops and stabs.
    /// Decay τ ≈ 200 ms; refractory period 400 ms prevents rapid re-triggering.
    /// </summary>
    public float ImpactStrength { get; init; }

    /// <summary><c>true</c> for exactly one frame when a kick is detected.</summary>
    public bool IsKick { get; init; }

    /// <summary><c>true</c> for exactly one frame when a snare is detected.</summary>
    public bool IsSnare { get; init; }

    /// <summary><c>true</c> for exactly one frame when a hi-hat is detected.</summary>
    public bool IsHiHat { get; init; }

    /// <summary><c>true</c> for exactly one frame when a broad-spectrum impact is detected.</summary>
    public bool IsImpact { get; init; }

    /// <summary>Kick density in hits/second over the last 2 seconds.</summary>
    public float KickDensity { get; init; }

    /// <summary>Snare density in hits/second over the last 2 seconds.</summary>
    public float SnareDensity { get; init; }

    /// <summary>Hi-hat density in hits/second over the last 2 seconds.</summary>
    public float HiHatDensity { get; init; }

    /// <summary>
    /// Detector confidence [0, 1] based on the coefficient of variation of bass, mid, and high flux.
    /// High CV (noisy signal) → low confidence. Low CV (steady groove) → high confidence.
    /// </summary>
    public float Confidence { get; init; }
}
