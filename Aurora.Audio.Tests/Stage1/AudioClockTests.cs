using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage1;

public class AudioClockTests
{
    private const int Fs = 48000;

    private static AudioClock Feed(int packetFrames, double seconds, double ppm = 0, double jitterMicros = 0, double baseS = 1000, ulong seed = 3)
    {
        var clock = new AudioClock(Fs);
        var rng = new Prng(seed);
        for (long n = 0; n < seconds * Fs; n += packetFrames)
        {
            double stamp = baseS + n / (double)Fs * (1 + ppm * 1e-6) + (jitterMicros > 0 ? rng.NextGaussian() * jitterMicros * 1e-6 : 0);
            clock.ObserveStamp(n, AudioTime.FromSeconds(stamp));
        }
        return clock;
    }

    private static double ErrorMicros(AudioClock c, long sample, double ppm = 0, double baseS = 1000) =>
        (c.TimeOf(sample).Seconds - (baseS + sample / (double)Fs * (1 + ppm * 1e-6))) * 1e6;

    [Fact]
    public void BeforeAnyHistory_TheNominalRateIsUsed_FromTheFirstStamp()
    {
        var c = new AudioClock(Fs);
        c.ObserveStamp(0, AudioTime.FromSeconds(1000));
        c.TimeOf(48000).Seconds.Should().BeApproximately(1001, 1e-6);
        c.TimeOf(24000).Seconds.Should().BeApproximately(1000.5, 1e-6);
        c.DriftPpm.Should().BeApproximately(0, 1e-6);
        c.Source.Should().Be(ClockSource.PacketTimestamps);
    }

    [Theory]
    [InlineData(480)]     // 10 ms event-driven packets
    [InlineData(2880)]    // 60 ms batches (the polled NAudio pattern)
    [InlineData(4800)]
    public void TimeOf_IsAccurateAcrossPacketBoundaries_RegardlessOfPacketSize(int frames)
    {
        var c = Feed(frames, 30, jitterMicros: 80);
        // positions inside packets, on boundaries and between observations
        foreach (long n in new long[] { 1_000_000, 1_000_001, 1_234_567, 1_439_999 })
            Math.Abs(ErrorMicros(c, n)).Should().BeLessThan(150, $"sample {n}");
        c.ResidualRmsMicros.Should().BeLessThan(120);
    }

    [Fact]
    public void ClockDrift_IsEstimated_AndPredictionDoesNotAccumulateError()
    {
        const double ppm = 120;
        var c = Feed(480, 60, ppm: ppm, jitterMicros: 60);
        c.DriftPpm.Should().BeApproximately(ppm, 10);
        Math.Abs(ErrorMicros(c, 60 * Fs - 1, ppm)).Should().BeLessThan(200);

        // The naive alternative (nominal rate from the first stamp) would be 7.2 ms off by now.
        double naive = (1000 + (60 * Fs - 1) / (double)Fs) - (1000 + (60 * Fs - 1) / (double)Fs * (1 + ppm * 1e-6));
        Math.Abs(naive * 1e3).Should().BeGreaterThan(7);
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-40)]
    [InlineData(40)]
    [InlineData(300)]
    public void DriftEstimate_FollowsEitherDirection(double ppm)
    {
        var c = Feed(480, 40, ppm: ppm, jitterMicros: 50);
        c.DriftPpm.Should().BeApproximately(ppm, 15);
    }

    [Fact]
    public void ADriftBeyondTheSanityLimit_IsRejected_NotFollowed()
    {
        var c = Feed(480, 20, ppm: 2500);
        c.SlopeRejected.Should().BeTrue();
        Math.Abs(c.DriftPpm).Should().BeLessThan(1, "the nominal rate is used instead of an implausible slope");
    }

    [Fact]
    public void Reset_ForgetsEverything()
    {
        var c = Feed(480, 5, ppm: 100);
        c.Reset();
        c.IsEstablished.Should().BeFalse();
        c.Source.Should().Be(ClockSource.None);
        c.ObserveStamp(0, AudioTime.FromSeconds(50));
        c.TimeOf(Fs).Seconds.Should().BeApproximately(51, 1e-6);
    }

    [Fact]
    public void ArrivalFallback_PinsToTheLowerEnvelope_AndStampsOverrideIt()
    {
        var rng = new Prng(8);
        var c = new AudioClock(Fs);
        for (long n = 480; n < 20 * Fs; n += 480)
            c.ObserveArrival(n, AudioTime.FromSeconds(1000 + n / (double)Fs + 0.004 + Math.Abs(rng.NextGaussian()) * 0.003));
        c.Source.Should().Be(ClockSource.ArrivalLowerEnvelope);
        // true end-of-sample time is 1000 + n/fs; the fallback carries the least observed delay (≥ the 4 ms latency) and nothing worse than the jitter
        double err = c.TimeOf(10 * Fs).Seconds - (1000 + 10.0);
        err.Should().BeInRange(0.0035, 0.0075);

        c.ObserveStamp(0, AudioTime.FromSeconds(2000));       // stamps take over and discard arrival history
        c.Source.Should().Be(ClockSource.PacketTimestamps);
        c.ObserveArrival(480, AudioTime.FromSeconds(9999));   // …and arrivals can no longer mix in
        c.TimeOf(Fs).Seconds.Should().BeApproximately(2001, 1e-4);
    }

    [Fact]
    public void ALongEpoch_KeepsFullPrecision()
    {
        // 6 hours of samples: positions of 1e9; the fit uses a local origin so the sums stay small
        var c = new AudioClock(Fs);
        long start = 6L * 3600 * Fs;
        for (long n = start; n < start + 20L * Fs; n += 480)
            c.ObserveStamp(n, AudioTime.FromSeconds(50_000 + n / (double)Fs));
        Math.Abs(c.TimeOf(start + 10L * Fs).Seconds - (50_000 + (start + 10L * Fs) / (double)Fs)).Should().BeLessThan(1e-4);
    }
}
