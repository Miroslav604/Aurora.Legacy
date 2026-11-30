namespace Aurora.Audio;

/// <summary>
/// Fired when the fused BPM changes by more than 2 BPM from the previously published value.
/// Not fired on every frame — only on meaningful tempo shifts.
/// </summary>
/// <param name="CapturedAt">Timestamp of the frame where the change was detected.</param>
/// <param name="PreviousBpm">Fused BPM before the change.</param>
/// <param name="NewBpm">Fused BPM after the change.</param>
public sealed record BpmChangedEvent(
    DateTimeOffset CapturedAt,
    float PreviousBpm,
    float NewBpm
) : IAudioEvent;

/// <summary>
/// Fired when fused rhythm confidence drops below the reliable threshold.
/// Aurora.Show should treat this as a signal to fall back to energy or timer triggers.
/// </summary>
public sealed record BeatConfidenceLostEvent(
    DateTimeOffset CapturedAt,
    float Confidence
) : IAudioEvent;

/// <summary>Fired when fused rhythm confidence recovers above the reliable threshold.</summary>
public sealed record BeatConfidenceRestoredEvent(
    DateTimeOffset CapturedAt,
    float Confidence
) : IAudioEvent;
