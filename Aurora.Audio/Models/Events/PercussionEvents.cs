namespace Aurora.Audio;

/// <summary>
/// Fired when the percussion detector identifies a kick drum transient.
/// </summary>
/// <param name="CapturedAt">Timestamp of the audio frame containing the kick.</param>
/// <param name="Strength">Kick strength [0, 1]; exponential-decay envelope value at the moment of detection.</param>
public sealed record KickEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

/// <summary>
/// Fired when the percussion detector identifies a snare or backbeat transient.
/// </summary>
/// <param name="Strength">Snare strength [0, 1].</param>
public sealed record SnareEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

/// <summary>
/// Fired when the percussion detector identifies a hi-hat or cymbal transient.
/// </summary>
/// <param name="Strength">Hat strength [0, 1].</param>
public sealed record HatEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

/// <summary>
/// Fired when a broad-spectrum energy impact is detected — e.g. a full-mix drop or stab.
/// Requires simultaneous flux rises in at least 8 of 16 equal-width spectral bands,
/// with total flux at least 2× the rolling baseline.
/// </summary>
/// <param name="Strength">Impact strength [0, 1].</param>
public sealed record ImpactEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;
