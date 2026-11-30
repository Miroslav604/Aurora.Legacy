namespace Aurora.Audio;

/// <summary>
/// Fired once per bar boundary — every 4th beat in 4/4 time.
/// </summary>
/// <param name="CapturedAt">Timestamp of the audio frame that contained the first beat of the new bar.</param>
/// <param name="BarIndex">Monotonically increasing bar counter derived from total beat count; never resets.</param>
public sealed record BarEvent(
    DateTimeOffset CapturedAt,
    int BarIndex
) : IAudioEvent;
