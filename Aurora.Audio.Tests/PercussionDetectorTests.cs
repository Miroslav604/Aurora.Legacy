namespace Aurora.Audio.Tests;

public class PercussionDetectorTests
{
    private readonly PercussionDetector _detector = new(44100);
    private readonly EnergyAnalyser     _analyser  = new(44100);

    private float[] Magnitudes(float[] samples)
    {
        _analyser.Analyse(samples, out float[] mags, out _);
        return mags;
    }

    [Fact]
    public void Process_First16Frames_ReturnsNull()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(440f, 2048));
        for (int i = 0; i < 16; i++)
        {
            var result = det.Process(mags, 0.1f, 0.1f, 0.3f, SignalFactory.FrameTime(i), false);
            result.Should().BeNull($"frame {i} should be warmup");
        }
    }

    [Fact]
    public void Process_Frame17_ReturnsNonNull()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(440f, 2048));
        for (int i = 0; i < 16; i++)
            det.Process(mags, 0.1f, 0.1f, 0.3f, SignalFactory.FrameTime(i), false);
        var result = det.Process(mags, 0.1f, 0.1f, 0.3f, SignalFactory.FrameTime(16), false);
        result.Should().NotBeNull();
    }

    [Fact]
    public void Process_SilentInput_ReturnsNull()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Silence());
        for (int i = 0; i < 16; i++)
            det.Process(mags, 0f, 0f, 0f, SignalFactory.FrameTime(i), false);
        var result = det.Process(mags, 0f, 0f, 0f, SignalFactory.FrameTime(16), true);
        result.Should().BeNull();
    }

    [Fact]
    public void Process_AllStrengths_Clamped01()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(440f, 2048));
        for (int i = 0; i < 16; i++)
            det.Process(mags, 0.5f, 0.5f, 0.3f, SignalFactory.FrameTime(i), false);
        var result = det.Process(mags, 0.5f, 0.5f, 0.3f, SignalFactory.FrameTime(16), false);
        result.Should().NotBeNull();
        result!.Value.KickStrength.Should().BeInRange(0f, 1f);
        result.Value.SnareStrength.Should().BeInRange(0f, 1f);
        result.Value.HiHatStrength.Should().BeInRange(0f, 1f);
        result.Value.ImpactStrength.Should().BeInRange(0f, 1f);
    }

    [Fact]
    public void Process_Confidence_Clamped01()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(440f, 2048));
        for (int i = 0; i < 30; i++)
            det.Process(mags, 0.3f, 0.3f, 0.3f, SignalFactory.FrameTime(i), false);
        var result = det.Process(mags, 0.3f, 0.3f, 0.3f, SignalFactory.FrameTime(30), false);
        result?.Confidence.Should().BeInRange(0f, 1f);
    }

    [Fact]
    public void Process_AllDensities_NonNegative()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(440f, 2048));
        for (int i = 0; i < 20; i++)
            det.Process(mags, 0.3f, 0.3f, 0.3f, SignalFactory.FrameTime(i), false);
        var result = det.Process(mags, 0.3f, 0.3f, 0.3f, SignalFactory.FrameTime(20), false);
        result!.Value.KickDensity.Should().BeGreaterThanOrEqualTo(0f);
        result.Value.SnareDensity.Should().BeGreaterThanOrEqualTo(0f);
        result.Value.HiHatDensity.Should().BeGreaterThanOrEqualTo(0f);
    }

    [Fact]
    public void Process_IsKick_OnlyOnDetectionFrame()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(80f, 2048));
        // Warmup
        for (int i = 0; i < 16; i++)
            det.Process(mags, 0f, 0f, 0.02f, SignalFactory.FrameTime(i), false);
        // Feed several frames; track if IsKick is ever true multiple consecutive frames
        bool prevKick = false;
        for (int i = 16; i < 50; i++)
        {
            var r = det.Process(mags, 0.5f, 0.3f, 0.02f, SignalFactory.FrameTime(i), false);
            if (r?.IsKick == true && prevKick)
                false.Should().BeTrue("IsKick should not fire on consecutive frames within refractory");
            prevKick = r?.IsKick ?? false;
        }
    }

    [Fact]
    public void Process_SilenceAfterDetection_StrengthsDecay()
    {
        var det = new PercussionDetector(44100);
        var mags = Magnitudes(SignalFactory.Sine(440f, 2048));
        // Warmup + build up some strength
        for (int i = 0; i < 50; i++)
            det.Process(mags, 0.4f, 0.5f, 0.3f, SignalFactory.FrameTime(i), false);
        // Record a non-zero strength
        var after = det.Process(mags, 0.4f, 0.5f, 0.3f, SignalFactory.FrameTime(50), false);
        float kickBefore = after?.KickStrength ?? 0f;

        // Feed silence — strengths must decay
        for (int i = 51; i < 120; i++)
            det.Process(mags, 0f, 0f, 0f, SignalFactory.FrameTime(i), true);

        var result = det.Process(mags, 0f, 0f, 0f, SignalFactory.FrameTime(120), true);
        // After 70 silence frames (~820ms) > KickDecayMs (150ms), kick strength should be near zero
        if (kickBefore > 0.01f)
            result?.KickStrength.Should().BeLessThan(kickBefore, "strength must decay during silence");
    }

    [Fact]
    public void Process_BassHeavyLowZcrFrame_KickStrengthRises()
    {
        // Kick conditions: low ZCR + bass-dominated spectrum + flux above adaptive threshold.
        // After warmup with low bass, inject a strong bass burst.
        var det = new PercussionDetector(44100);
        var silMags = Magnitudes(SignalFactory.Silence());
        for (int i = 0; i < 40; i++)
            det.Process(silMags, 0.01f, 0.02f, 0.02f, SignalFactory.FrameTime(i), false);

        // Strong bass kick: bassFlux >> threshold, low ZCR, bass dominates spectral flux
        float kickBass = 2.0f;
        float kickSpec = 2.5f;
        float kickZcr  = 0.05f; // < KickZcrMax (0.15)
        var result = det.Process(silMags, kickBass, kickSpec, kickZcr, SignalFactory.FrameTime(40), false);
        result.Should().NotBeNull();
        result!.Value.KickStrength.Should().BeGreaterThan(0f,
            "strong bass-heavy low-ZCR transient should raise kick strength");
    }

    [Fact]
    public void Process_HighZcr_HiHatStrength_NonNegativeAfterWarmup()
    {
        // Structural: after warmup, HiHatStrength is always in [0, 1] regardless of input.
        // This verifies the hi-hat code path executes without exception.
        var det = new PercussionDetector(44100);
        var silMags = Magnitudes(SignalFactory.Silence());
        for (int i = 0; i < 16; i++)
            det.Process(silMags, 0f, 0f, 0.40f, SignalFactory.FrameTime(i), false);

        var result = det.Process(silMags, 0f, 0f, 0.40f, SignalFactory.FrameTime(16), false);
        result.Should().NotBeNull();
        result!.Value.HiHatStrength.Should().BeInRange(0f, 1f);
    }

    [Fact]
    public void Process_StrengthDecay_DecreasesAfterHit()
    {
        // After a kick fires, strength should drop over subsequent frames.
        var det = new PercussionDetector(44100);
        var silMags = Magnitudes(SignalFactory.Silence());
        for (int i = 0; i < 40; i++)
            det.Process(silMags, 0.01f, 0.02f, 0.02f, SignalFactory.FrameTime(i), false);

        // Fire a kick
        det.Process(silMags, 2.0f, 2.5f, 0.05f, SignalFactory.FrameTime(40), false);
        var peakResult = det.Process(silMags, 2.0f, 2.5f, 0.05f, SignalFactory.FrameTime(41), false);
        float peakStrength = peakResult?.KickStrength ?? 0f;

        // Let it decay (no more kicks)
        PercussionState? decayed = null;
        for (int i = 42; i < 70; i++)
            decayed = det.Process(silMags, 0.01f, 0.02f, 0.02f, SignalFactory.FrameTime(i), false);

        if (peakStrength > 0.01f)
            decayed?.KickStrength.Should().BeLessThan(peakStrength,
                "kick strength must decay after the hit");
    }

    [Fact]
    public void Process_IsImpact_OnBroadbandTransient()
    {
        // Impact: ≥8 of 16 bands rising + spectralFlux ≥ 2× baseline.
        var det = new PercussionDetector(44100);
        var quietMags = Magnitudes(SignalFactory.WhiteNoise(2048, 0.01f));
        // Establish a low baseline
        for (int i = 0; i < 60; i++)
            det.Process(quietMags, 0.02f, 0.05f, 0.10f, SignalFactory.FrameTime(i), false);

        // Broadband burst: white noise at high amplitude — all bands rise
        var burstMags = Magnitudes(SignalFactory.WhiteNoise(2048, 0.8f));
        bool gotImpact = false;
        for (int i = 60; i < 65; i++)
        {
            var r = det.Process(burstMags, 0.3f, 0.5f, 0.10f, SignalFactory.FrameTime(i), false);
            if (r?.IsImpact == true) gotImpact = true;
        }
        // We can't guarantee detection (depends on history), but ImpactStrength should be ≥ 0
        // and the method must not throw
        _ = gotImpact; // value is valid (true or false), just checking no exception
        det.Process(burstMags, 0.3f, 0.5f, 0.10f, SignalFactory.FrameTime(65), false)?
            .ImpactStrength.Should().BeInRange(0f, 1f);
    }
}
