namespace Aurora.Audio.Bench.Signals;

/// <summary>A drum pattern for one bar of four beats: (voice, beat within the bar, gain).</summary>
public sealed record Pattern(params (DrumKind Kind, double Beat, float Gain)[] Hits)
{
    public static readonly Pattern FourFloorKick = new((DrumKind.Kick, 0, .9f), (DrumKind.Kick, 1, .9f), (DrumKind.Kick, 2, .9f), (DrumKind.Kick, 3, .9f));
    public static readonly Pattern Backbeat      = new((DrumKind.Snare, 1, .6f), (DrumKind.Snare, 3, .6f));
    public static readonly Pattern OffbeatHats   = new((DrumKind.Hat, .5, .3f), (DrumKind.Hat, 1.5, .3f), (DrumKind.Hat, 2.5, .3f), (DrumKind.Hat, 3.5, .3f));
    public static readonly Pattern EighthHats    = new(Enumerable.Range(0, 8).Select(i => (DrumKind.Hat, i * 0.5, .3f)).ToArray());
    public static readonly Pattern SixteenthHats = new(Enumerable.Range(0, 16).Select(i => (DrumKind.Hat, i * 0.25, .28f)).ToArray());
    public static readonly Pattern BreakKick     = new((DrumKind.Kick, 0, .9f), (DrumKind.Kick, 1.75, .8f), (DrumKind.Kick, 2.5, .85f));
    public static readonly Pattern HalfTimeKick  = new((DrumKind.Kick, 0, .9f), (DrumKind.Kick, 2.75, .8f));
    public static readonly Pattern HalfTimeSnare = new((DrumKind.Snare, 2, .65f));

    public Pattern Plus(Pattern other) => new(Hits.Concat(other.Hits).ToArray());
}

/// <summary>One tempo layer of a score: its own tempo map, start offset and loudness envelope.</summary>
public sealed class Layer
{
    public required TempoMap Tempo { get; init; }
    public double StartSeconds { get; init; }
    public Func<double, float> Envelope { get; init; } = _ => 1f;   // gain as a function of absolute time (s)
    public bool ContributesBeats { get; init; } = true;
}

/// <summary>
/// Renders a score into a mono signal and records exactly what was placed. All truth comes from the score — the
/// builder knows nothing about the detectors.
/// </summary>
public sealed class ScoreBuilder
{
    public int SampleRate { get; }
    public float[] Mix { get; }
    public GroundTruth Truth { get; }

    public ScoreBuilder(int sampleRate, double seconds)
    {
        SampleRate = sampleRate;
        Mix = new float[(int)Math.Round(seconds * sampleRate)];
        Truth = new GroundTruth { SampleRate = sampleRate, TotalSamples = Mix.Length };
    }

    public long ToSample(double seconds) => (long)Math.Round(seconds * SampleRate);

    /// <summary>Places a single hit at an absolute beat of <paramref name="layer"/>.</summary>
    public void Hit(Layer layer, DrumKind kind, double beat, float gain)
    {
        double t = layer.StartSeconds + layer.Tempo.TimeOfBeat(beat);
        long pos = ToSample(t);
        if (pos < 0 || pos >= Mix.Length) return;
        float g = gain * layer.Envelope(t);
        if (g <= 0f) return;
        var w = Voices.Get(kind, SampleRate);
        int n = (int)Math.Min(w.Length, Mix.Length - pos);
        for (int i = 0; i < n; i++) Mix[pos + i] += w[i] * g;
        Truth.Events.Add(new TruthEvent(kind, pos, g));
    }

    /// <summary>Places a pattern for <paramref name="bars"/> bars starting at <paramref name="firstBar"/> (4 beats per bar).</summary>
    public void Bars(Layer layer, int firstBar, int bars, Pattern pattern)
    {
        for (int b = firstBar; b < firstBar + bars; b++)
            foreach (var (kind, beat, gain) in pattern.Hits)
                Hit(layer, kind, b * 4 + beat, gain);
    }

    /// <summary>Records the layer's beat grid (and bar starts) between two beat numbers as reference beats.</summary>
    public void Grid(Layer layer, double firstBeat, double lastBeat, double? fromSeconds = null, double? untilSeconds = null)
    {
        for (double b = Math.Ceiling(firstBeat); b <= lastBeat + 1e-9; b += 1)
        {
            double t = layer.StartSeconds + layer.Tempo.TimeOfBeat(b);
            if (fromSeconds is { } f && t < f) continue;
            if (untilSeconds is { } u && t >= u) continue;
            long pos = ToSample(t);
            if (pos < 0 || pos >= Mix.Length) continue;
            Truth.Beats.Add(pos);
            Truth.BeatBpm.Add(layer.Tempo.BpmAtBeat(b));
            if (((long)Math.Round(b)) % 4 == 0) Truth.Downbeats.Add(pos);
        }
    }

    /// <summary>A sustained, onset-free chord (three sines with a slow tremolo) with soft edges.</summary>
    public void Pad(double fromS, double toS, float level)
    {
        long a = ToSample(fromS), b = Math.Min(ToSample(toS), Mix.Length);
        double[] freqs = { 220.0, 277.18, 329.63 };
        for (long i = a; i < b; i++)
        {
            double t = (double)i / SampleRate;
            double edge = Math.Min(1.0, Math.Min((t - fromS) / 0.5, (toS - t) / 0.5));
            double trem = 0.85 + 0.15 * Math.Sin(2 * Math.PI * 0.25 * t);
            double s = 0;
            foreach (var f in freqs) s += Math.Sin(2 * Math.PI * f * t);
            Mix[i] += (float)(s / 3.0 * trem * Math.Max(0, edge) * level);
        }
    }

    public void WhiteNoise(double fromS, double toS, float level, ulong seed)
    {
        var rng = new Prng(seed);
        long a = ToSample(fromS), b = Math.Min(ToSample(toS), Mix.Length);
        for (long i = a; i < b; i++) Mix[i] += rng.NextBipolar() * level;
    }

    public Scenario Finish(string id, string category, string description, float masterGain, bool noRhythm = false)
    {
        for (int i = 0; i < Mix.Length; i++)
            Mix[i] = Math.Clamp(Mix[i] * masterGain, -1f, 1f);
        Truth.Events.Sort((x, y) => x.Sample.CompareTo(y.Sample));
        Truth.NoRhythm = noRhythm;
        return new Scenario { Id = id, Category = category, Description = description, Samples = Mix, Truth = Truth };
    }
}
