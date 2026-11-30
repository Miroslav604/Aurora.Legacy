namespace Aurora.Audio.Bench.Signals;

/// <summary>
/// Drum voices rendered from first principles (sine sweep, shaped noise). Deliberately simple and independent of the
/// detectors: a kick is a decaying low sine sweep, a snare is high-passed noise plus a short tone, a hat is
/// differentiated noise. Each is normalised to a peak of 1.0 and deterministic for a given sample rate.
/// </summary>
public static class Voices
{
    private static readonly Dictionary<(DrumKind, int), float[]> Cache = new();

    public static float[] Get(DrumKind kind, int sampleRate)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue((kind, sampleRate), out var w))
                Cache[(kind, sampleRate)] = w = Render(kind, sampleRate);
            return w;
        }
    }

    private static float[] Render(DrumKind kind, int fs) => kind switch
    {
        DrumKind.Kick  => Kick(fs),
        DrumKind.Snare => Snare(fs),
        _              => Hat(fs),
    };

    private static float[] Kick(int fs)
    {
        var w = new float[(int)(0.30 * fs)];
        double phase = 0;
        for (int i = 0; i < w.Length; i++)
        {
            double t = (double)i / fs;
            double f = 48.0 + 110.0 * Math.Exp(-t / 0.035);
            phase += 2.0 * Math.PI * f / fs;
            double env = Math.Exp(-t / 0.10) * Math.Min(1.0, t / 0.001);
            w[i] = (float)(Math.Sin(phase) * env);
        }
        return Normalise(w);
    }

    private static float[] Snare(int fs)
    {
        var rng = new Prng(0x5EED_0002);
        var w = new float[(int)(0.20 * fs)];
        float lp = 0;
        for (int i = 0; i < w.Length; i++)
        {
            double t = (double)i / fs;
            float n = rng.NextBipolar();
            lp += 0.15f * (n - lp);
            float hp = n - lp;                                   // crude high-pass
            double noise = hp * Math.Exp(-t / 0.05);
            double tone  = 0.5 * Math.Sin(2.0 * Math.PI * 190.0 * t) * Math.Exp(-t / 0.04);
            w[i] = (float)(noise + tone) * (float)Math.Min(1.0, t / 0.0005);
        }
        return Normalise(w);
    }

    private static float[] Hat(int fs)
    {
        var rng = new Prng(0x5EED_0003);
        var w = new float[(int)(0.06 * fs)];
        float prev = 0;
        for (int i = 0; i < w.Length; i++)
        {
            double t = (double)i / fs;
            float n = rng.NextBipolar();
            float d = n - prev; prev = n;                        // first difference: strongly high-passed
            w[i] = (float)(d * Math.Exp(-t / 0.018));
        }
        return Normalise(w);
    }

    private static float[] Normalise(float[] w)
    {
        float peak = 0;
        foreach (var x in w) peak = Math.Max(peak, Math.Abs(x));
        if (peak > 0) for (int i = 0; i < w.Length; i++) w[i] /= peak;
        return w;
    }
}
