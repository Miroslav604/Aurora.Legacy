namespace Aurora.Audio;

/// <summary>
/// Fired when the music energy section classification transitions to a new state.
/// Not fired on every frame — only when <see cref="NewState"/> differs from the previous published state.
/// </summary>
/// <param name="CapturedAt">Timestamp of the frame where the transition was detected.</param>
/// <param name="PreviousState">Section classification before this transition.</param>
/// <param name="NewState">Section classification after this transition.</param>
/// <param name="SectionConfidence">
/// Classifier confidence [0, 1] for <paramref name="NewState"/>.
/// Low values indicate an ambiguous or transitional moment.
/// </param>
public sealed record EnergyStateChangedEvent(
    DateTimeOffset   CapturedAt,
    MusicEnergyState PreviousState,
    MusicEnergyState NewState,
    float            SectionConfidence
) : IAudioEvent;
