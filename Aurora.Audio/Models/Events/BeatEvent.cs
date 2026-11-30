namespace Aurora.Audio;

/// <summary>
/// Fired once per detected beat. Source is exclusively Detector A (BeatTracker PLL) —
/// the fusion engine never synthesises beat events from Detectors B or C.
/// </summary>
/// <param name="CapturedAt">Timestamp of the audio frame in which the beat was detected.</param>
/// <param name="Bpm">Fused BPM at the moment of the beat.</param>
/// <param name="Confidence">Fused rhythm confidence [0, 1] at the moment of the beat.</param>
/// <param name="Phase">Beat phase [0, 1) — distance through the current beat interval.</param>
/// <param name="BeatInBar">Beat position within the bar: 1–4 in 4/4 time.</param>
/// <param name="IsBarBoundary"><c>true</c> when <paramref name="BeatInBar"/> == 1 (first beat of a new bar).</param>
public sealed record BeatEvent(
    DateTimeOffset CapturedAt,
    float Bpm,
    float Confidence,
    float Phase,
    int   BeatInBar,
    bool  IsBarBoundary
) : IAudioEvent;
