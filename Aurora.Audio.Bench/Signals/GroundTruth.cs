namespace Aurora.Audio.Bench.Signals;

public enum DrumKind { Kick, Snare, Hat }

/// <summary>A percussion hit placed in the signal. <see cref="Sample"/> is the sample index of the hit's onset.</summary>
public readonly record struct TruthEvent(DrumKind Kind, long Sample, float Gain);

public readonly record struct Interval(long Start, long End)
{
    public bool Contains(long sample) => sample >= Start && sample < End;
}

/// <summary>
/// Sample-accurate annotations of a reference signal. Produced by the generator from the score it renders (or
/// loaded from a human annotation for real music) — never derived from the detectors under test.
/// </summary>
public sealed class GroundTruth
{
    public int SampleRate { get; init; }
    public long TotalSamples { get; set; }

    /// <summary>Percussion onsets, ascending by sample.</summary>
    public List<TruthEvent> Events { get; } = new();

    /// <summary>The reference beat grid (dominant tempo layer), sample index of each beat, ascending.</summary>
    public List<long> Beats { get; } = new();

    /// <summary>Instantaneous reference tempo of the beat interval that starts at <see cref="Beats"/>[i].</summary>
    public List<double> BeatBpm { get; } = new();

    /// <summary>Bar starts (every fourth beat of the dominant layer).</summary>
    public List<long> Downbeats { get; } = new();

    public List<Interval> Silence { get; } = new();

    /// <summary>Spans where the kick is deliberately absent but the grid continues (breakdowns).</summary>
    public List<Interval> KicklessSpans { get; } = new();

    /// <summary>Spans where two tempo layers overlap (DJ transition).</summary>
    public List<Interval> Transitions { get; } = new();

    /// <summary>Abrupt reference-tempo changes: sample at which the grid switches from one tempo to another.</summary>
    public List<TempoStep> TempoSteps { get; } = new();

    /// <summary>True when the signal contains no musical rhythm at all (silence, noise, a sustained pad).</summary>
    public bool NoRhythm { get; set; }

    public double Seconds(long sample) => (double)sample / SampleRate;

    /// <summary>Reference tempo at <paramref name="sample"/>, or 0 when there is no beat grid there.</summary>
    public double BpmAt(long sample)
    {
        if (Beats.Count < 2) return 0;
        int i = Beats.BinarySearch(sample);
        if (i < 0) i = ~i - 1;
        if (i < 0) return 0;
        if (i >= BeatBpm.Count) i = BeatBpm.Count - 1;
        return BeatBpm[i];
    }

    public IEnumerable<double> EventSeconds(DrumKind kind, float minGain = 0.15f) =>
        Events.Where(e => e.Kind == kind && e.Gain >= minGain).Select(e => Seconds(e.Sample));
}

public readonly record struct TempoStep(long Sample, double FromBpm, double ToBpm);

/// <summary>A synthetic reference: the rendered signal and what is truly in it.</summary>
public sealed class Scenario
{
    public required string Id { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public required float[] Samples { get; init; }
    public required GroundTruth Truth { get; init; }
    public int SampleRate => Truth.SampleRate;
    public double Seconds => Truth.Seconds(Samples.Length);
}
