namespace Aurora.Audio;

/// <summary>
/// Marker interface for all audio pipeline events published via <see cref="IAudioEventBus"/>.
/// </summary>
public interface IAudioEvent
{
    /// <summary>Wall-clock time when the audio frame that produced this event was captured.</summary>
    DateTimeOffset CapturedAt { get; }
}
