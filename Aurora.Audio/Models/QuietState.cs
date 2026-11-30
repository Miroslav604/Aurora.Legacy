namespace Aurora.Audio;

/// <summary>
/// Silence and quiet detection state, used by Aurora.Show to suppress triggers during breaks.
/// </summary>
/// <remarks>
/// Two thresholds are applied: silence (very quiet — between songs) and quiet (low but audible —
/// breakdowns, intros). Aurora.Show suppresses beat and energy triggers when either flag is set
/// and sufficient quiet duration has elapsed.
/// </remarks>
public readonly record struct QuietState
{
    /// <summary>
    /// <c>true</c> when overall RMS energy is below 0.02 (≈ −34 dB).
    /// Indicates no music playing — triggers should always be suppressed.
    /// </summary>
    public bool IsSilent { get; init; }

    /// <summary>
    /// <c>true</c> when overall RMS energy is below 0.12 (≈ −18 dB).
    /// Includes silent frames; low-energy breakdowns and fade-outs also qualify.
    /// </summary>
    public bool IsQuiet { get; init; }

    /// <summary>Overall RMS energy [0, 1] that was used to evaluate the thresholds.</summary>
    public float Intensity { get; init; }

    /// <summary>
    /// Continuous duration in seconds that the signal has been at or below the quiet threshold.
    /// Resets to 0 the moment energy rises above the quiet threshold.
    /// Aurora.Show uses this to delay trigger suppression (e.g. suppress only after 0.5 s quiet).
    /// </summary>
    public float Duration { get; init; }
}
