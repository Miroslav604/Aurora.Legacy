namespace Aurora.Show;

/// <summary>One step's result: a [0..1] factor per participant (0 = dark) and which one leads.</summary>
internal readonly record struct WashFrame(float[] Factor, int Lead);

/// <summary>
/// The spatial wash patterns as pure functions of (participant count, step, size, levels, direction).
/// A pattern knows only positions 0..n-1 along the authored order — never a fixture name, a group or a
/// side — so every pattern works over any subset and any order, and each is testable in isolation.
/// Binary patterns produce 0 or 1; the intensity wave produces quantised levels in between.
/// </summary>
internal static class WashPatterns
{
    internal static WashFrame Frame(WashPattern pattern, int n, long step, int size, int levels, ProgressionMode direction)
    {
        var factor = new float[Math.Max(0, n)];
        if (n <= 0) return new WashFrame(factor, 0);

        size = Math.Clamp(size, 1, n);

        int cycle = pattern switch
        {
            WashPattern.PairExchange     => Half(n),
            WashPattern.Ripple           => Half(n),
            WashPattern.BuildRelease     => 2 * Chunks(n, size),
            WashPattern.AlternatingGroups => 2,
            _                            => n,           // Chase, IntensityWave
        };
        int k = Index(step, cycle, direction);

        int lead = 0;
        switch (pattern)
        {
            case WashPattern.PairExchange:
                for (int i = 0; i < n; i++) factor[i] = i / 2 == k ? 1f : 0f;
                lead = Math.Min(n - 1, 2 * k);
                break;

            case WashPattern.Ripple:
                // Ring 0 is the middle one or two fixtures; each further ring is one fixture out.
                for (int i = 0; i < n; i++) factor[i] = (int)MathF.Floor(MathF.Abs(i - (n - 1) / 2f)) == k ? 1f : 0f;
                lead = FirstLit(factor);
                break;

            case WashPattern.BuildRelease:
            {
                int chunks = Chunks(n, size);
                for (int i = 0; i < n; i++)
                    factor[i] = k < chunks
                        ? (i < (k + 1) * size ? 1f : 0f)                 // building: the first (k+1) chunks
                        : (i >= (k - chunks + 1) * size ? 1f : 0f);      // releasing: the earliest chunks go first
                lead = FirstLit(factor);
                break;
            }

            case WashPattern.AlternatingGroups:
                for (int i = 0; i < n; i++) factor[i] = (i / size) % 2 == k ? 1f : 0f;
                lead = FirstLit(factor);
                break;

            case WashPattern.IntensityWave:
                for (int i = 0; i < n; i++)
                    factor[i] = Quantize(MathF.Max(0f, 1f - (float)Mod(k - i, n) / size), levels);
                lead = k;
                break;

            default: // Chase
                for (int i = 0; i < n; i++) factor[i] = Mod(i - k, n) < size ? 1f : 0f;
                lead = k;
                break;
        }
        return new WashFrame(factor, lead);
    }

    /// <summary>
    /// Snaps a [0..1] heat to one of <paramref name="levels"/> evenly spaced intensity levels (2 = on/off).
    /// Anything below half a level is dark.
    /// </summary>
    internal static float Quantize(float heat, int levels)
    {
        levels = Math.Clamp(levels, 2, 16);
        float top = levels - 1;
        return MathF.Round(Math.Clamp(heat, 0f, 1f) * top, MidpointRounding.AwayFromZero) / top;
    }

    /// <summary>Where in its cycle a pattern is, given how many steps have passed and which way it runs.</summary>
    internal static int Index(long step, int cycle, ProgressionMode direction)
    {
        if (cycle <= 1) return 0;

        switch (direction)
        {
            case ProgressionMode.Reverse:
                return (int)((cycle - step % cycle) % cycle);

            case ProgressionMode.PingPong:
            {
                int period = 2 * (cycle - 1);
                int m = (int)(step % period);
                return m < cycle ? m : period - m;
            }
            default:
                return (int)(step % cycle);
        }
    }

    private static int Half(int n) => (n + 1) / 2;
    private static int Chunks(int n, int size) => (n + size - 1) / size;
    private static int Mod(int v, int m) => ((v % m) + m) % m;

    private static int FirstLit(float[] factor)
    {
        for (int i = 0; i < factor.Length; i++)
            if (factor[i] > 0f) return i;
        return 0;
    }
}
