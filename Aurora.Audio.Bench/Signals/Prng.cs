namespace Aurora.Audio.Bench.Signals;

/// <summary>
/// Small deterministic generator (xorshift64*). Owned here rather than using <see cref="Random"/> so that a given
/// seed produces the same signal on every runtime version — the synthetic fixtures must be bit-for-bit repeatable.
/// </summary>
public sealed class Prng
{
    private ulong _s;

    public Prng(ulong seed) => _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

    public ulong NextU64()
    {
        _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
        return _s * 0x2545F4914F6CDD1DUL;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double NextDouble() => (NextU64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Uniform in [-1, 1).</summary>
    public float NextBipolar() => (float)(NextDouble() * 2.0 - 1.0);

    /// <summary>Standard normal (Box–Muller).</summary>
    public double NextGaussian()
    {
        double u1 = Math.Max(NextDouble(), 1e-12), u2 = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
