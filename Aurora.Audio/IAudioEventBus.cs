namespace Aurora.Audio;

/// <summary>
/// Typed publish-subscribe bus for audio pipeline events.
/// </summary>
/// <remarks>
/// Events are dispatched asynchronously on a dedicated background thread so that handler latency
/// does not stall the audio capture thread. Handlers that throw are silently swallowed —
/// the bus must not crash due to a misbehaving subscriber. If the internal channel is full,
/// the event is dropped and <see cref="DroppedEventCount"/> is incremented.
/// </remarks>
public interface IAudioEventBus
{
    /// <summary>Register a handler for events of type <typeparamref name="T"/>.</summary>
    void Subscribe<T>(Action<T> handler) where T : IAudioEvent;

    /// <summary>Remove a previously registered handler. No-op if the handler is not registered.</summary>
    void Unsubscribe<T>(Action<T> handler) where T : IAudioEvent;

    /// <summary>
    /// Total number of events dropped because the dispatch queue was full.
    /// Non-zero values indicate the subscriber is processing too slowly.
    /// </summary>
    long DroppedEventCount { get; }
}
