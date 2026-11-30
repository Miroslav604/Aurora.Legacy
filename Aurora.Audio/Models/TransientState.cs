namespace Aurora.Audio;

/// <summary>Spectral flux transient detection result for the current hop.</summary>
public readonly record struct TransientState
{
    /// <summary>
    /// <c>true</c> when normalised spectral flux exceeds 0.15 of the rolling peak flux.
    /// Fires on kick drums, crashes, drops, and other broad-spectrum energy rises.
    /// </summary>
    public bool IsHit { get; init; }

    /// <summary>
    /// Normalised spectral flux [0, 1] — current frame flux relative to the rolling maximum.
    /// The rolling maximum decays at 0.995/frame (~0.5% per hop) to track long-term signal level.
    /// </summary>
    public float Strength { get; init; }
}
