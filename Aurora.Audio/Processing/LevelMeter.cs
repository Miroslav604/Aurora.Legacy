namespace Aurora.Audio.Processing;

/// <summary>
/// Measures RMS and peak level of a PCM hop and reports in dBFS.
/// </summary>
internal sealed class LevelMeter
{
    // −96 dB is the conventional noise floor for 16-bit audio; used as a silence sentinel
    // so that dB values are always finite and displayable.
    private const float MinDb = -96f;

    /// <summary>
    /// Compute RMS level, peak level (dBFS), and clipping flag for a single hop of mono PCM.
    /// </summary>
    /// <param name="samples">Mono float PCM in [-1, 1]. Values outside this range indicate clipping.</param>
    public LevelState Measure(float[] samples)
    {
        if (samples.Length == 0)
            return new LevelState { RmsDb = MinDb, PeakDb = MinDb, IsClipping = false };

        float sumSq   = 0f;
        float peak    = 0f;
        bool clipping = false;

        foreach (float s in samples)
        {
            float abs = Math.Abs(s);
            sumSq += s * s;
            if (abs > peak) peak = abs;
            if (abs > 1.0f) clipping = true; // strictly above 1.0 = digital clipping
        }

        float rms   = (float)Math.Sqrt(sumSq / samples.Length);
        float rmsDb = rms  > 0f ? Math.Max(MinDb, 20f * (float)Math.Log10(rms))  : MinDb;
        float pkDb  = peak > 0f ? Math.Max(MinDb, 20f * (float)Math.Log10(peak)) : MinDb;

        return new LevelState
        {
            RmsDb      = rmsDb,
            PeakDb     = pkDb,
            IsClipping = clipping,
        };
    }
}
