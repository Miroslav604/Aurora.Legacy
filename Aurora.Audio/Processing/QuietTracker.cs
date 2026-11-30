namespace Aurora.Audio.Processing;

/// <summary>
/// Tracks how long the signal has been at or below two energy thresholds (silent, quiet).
/// </summary>
/// <remarks>
/// Two thresholds allow Aurora.Show to treat brief pauses differently from between-song silence:
/// <list type="bullet">
///   <item>Silent (0.02) — no music; triggers should be suppressed immediately.</item>
///   <item>Quiet (0.12) — breakdown or outro; triggers may be suppressed after a short delay
///       (Aurora.Show applies a 0.5 s grace period before suppressing).</item>
/// </list>
/// Duration accumulates while quiet/silent and resets the moment energy rises above the quiet threshold.
/// </remarks>
internal sealed class QuietTracker
{
    // Empirically calibrated against typical DJ monitor levels:
    // 0.02 ≈ −34 dB linear — between tracks, brief cuts to silence.
    private const float SilentThreshold = 0.02f;
    // 0.12 ≈ −18 dB linear — audible but low; intros, breakdowns, fade-outs.
    private const float QuietThreshold  = 0.12f;

    private float _duration;

    /// <summary>Update quiet state for the current hop.</summary>
    /// <param name="intensity">Overall RMS energy [0, 1] from <see cref="EnergyState.Overall"/>.</param>
    /// <param name="deltaSeconds">Elapsed seconds since the previous frame (hop size / sample rate).</param>
    public QuietState Update(float intensity, float deltaSeconds)
    {
        bool isSilent = intensity < SilentThreshold;
        bool isQuiet  = intensity < QuietThreshold;

        if (isQuiet)
            _duration += deltaSeconds;
        else
            _duration = 0f; // energy back above quiet threshold — reset accumulated duration

        return new QuietState
        {
            IsSilent  = isSilent,
            IsQuiet   = isQuiet,
            Intensity = intensity,
            Duration  = _duration,
        };
    }
}
