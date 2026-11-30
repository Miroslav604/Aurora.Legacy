namespace Aurora.Audio;

/// <summary>
/// Fired when overall energy drops below the silence threshold and stays there.
/// Aurora.Show should suppress beat and energy triggers while silent.
/// </summary>
/// <param name="CapturedAt">Timestamp of the frame where silence began.</param>
public sealed record SilenceStartedEvent(
    DateTimeOffset CapturedAt
) : IAudioEvent;

/// <summary>
/// Fired when overall energy rises above the silence threshold after a silent period.
/// </summary>
/// <param name="CapturedAt">Timestamp of the frame where audio resumed.</param>
/// <param name="SilenceDuration">Duration of the preceding silence in seconds.</param>
public sealed record SilenceEndedEvent(
    DateTimeOffset CapturedAt,
    float          SilenceDuration
) : IAudioEvent;
