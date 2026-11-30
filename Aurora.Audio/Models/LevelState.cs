namespace Aurora.Audio;

/// <summary>Per-frame RMS and peak level in dBFS.</summary>
public readonly record struct LevelState
{
    /// <summary>
    /// RMS level in dBFS. Range: [−96, 0]. −96 dB is used as the noise floor / silence sentinel.
    /// Typical dance-floor listening level is around −18 to −12 dBFS RMS.
    /// </summary>
    public float RmsDb { get; init; }

    /// <summary>
    /// Peak sample magnitude in dBFS. Range: [−96, 0].
    /// Values approaching 0 dBFS indicate risk of clipping in the downstream signal chain.
    /// </summary>
    public float PeakDb { get; init; }

    /// <summary>
    /// <c>true</c> if any sample in the hop exceeded ±1.0 (digital full scale).
    /// Clipping in WASAPI loopback capture indicates the system output is too hot.
    /// </summary>
    public bool IsClipping { get; init; }
}
