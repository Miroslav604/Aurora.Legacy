namespace Aurora.Audio;

/// <summary>
/// Composite quality scores for operator display and diagnostic purposes.
/// Not used by Aurora.Show for artistic decisions.
/// </summary>
public readonly record struct QualityState
{
    /// <summary>
    /// Composite signal quality [0, 1]. Starts at 1.0 and takes penalties:
    /// −0.3 for silence, −0.3 for clipping, −0.2 for pipeline warmup.
    /// Useful as a quick "is the audio feed healthy?" indicator.
    /// </summary>
    public float SignalQuality { get; init; }

    /// <summary>Fused rhythm confidence [0, 1], mirroring <see cref="BpmState.Confidence"/>.</summary>
    public float RhythmConfidence { get; init; }
}
