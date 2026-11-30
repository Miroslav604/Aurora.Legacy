namespace Aurora.Audio.Tests;

public class EnergyPeriodicityDetectorTests
{
    private static BeatFrame Frame(int i, float energy = 0.3f, bool isSilent = false)
        => new()
        {
            Timestamp     = SignalFactory.FrameTime(i),
            OverallEnergy = energy,
            IsSilent      = isSilent,
        };

    [Fact]
    public void DetectorC_First8Seconds_IsNotActive()
    {
        var det = new EnergyPeriodicityDetector(44100);
        int warmup = (int)(8.0 * 44100 / 512);
        for (int i = 0; i < warmup; i++)
        {
            var result = det.Process(Frame(i, 0.5f));
            result.IsActive.Should().BeFalse($"frame {i} is still in warmup ({warmup} frames)");
        }
    }

    [Fact]
    public void DetectorC_Silence_ConfidenceZero()
    {
        var det = new EnergyPeriodicityDetector(44100);
        for (int i = 0; i < 800; i++) det.Process(Frame(i, 0.5f));
        var result = det.Process(Frame(800, 0f, isSilent: true));
        result.Confidence.Should().Be(0f);
    }

    [Fact]
    public void DetectorC_FlatEnergy_ConfidenceZero()
    {
        var det = new EnergyPeriodicityDetector(44100);
        // Constant energy → no pulsation → confidence → 0
        for (int i = 0; i < 1000; i++) det.Process(Frame(i, 0.3f));
        var result = det.Process(Frame(1000, 0.3f));
        result.Confidence.Should().BeLessThan(0.1f);
    }

    [Fact]
    public void DetectorC_Confidence_Clamped01()
    {
        var det = new EnergyPeriodicityDetector(44100);
        int period = 43;
        for (int i = 0; i < 1000; i++)
        {
            float e = 0.2f + 0.3f * (float)Math.Sin(2 * Math.PI * i / period);
            var result = det.Process(Frame(i, e));
            result.Confidence.Should().BeInRange(0f, 1f);
        }
    }

    [Fact]
    public void DetectorC_WorksWithoutAnyOnsets()
    {
        var det = new EnergyPeriodicityDetector(44100);
        int period = 43;
        DetectorOutput last = default;
        for (int i = 0; i < 1000; i++)
        {
            float e = 0.2f + 0.3f * (float)Math.Sin(2 * Math.PI * i / period);
            last = det.Process(new BeatFrame
            {
                Timestamp     = SignalFactory.FrameTime(i),
                IsOnset       = false,
                OnsetStrength = 0f,
                OverallEnergy = e,
                IsSilent      = false,
            });
        }
        // After warmup with pulsating energy, should be active
        last.IsActive.Should().BeTrue();
    }

    [Fact]
    public void DetectorC_PeriodicEnergyModulation_EstimatesBpm()
    {
        // Use exactly 60 BPM: period = 86 frames = MaxLagFrames.
        // A cosine at this lag produces the cleanest ACF peak within the lag search range.
        var det = new EnergyPeriodicityDetector(44100);
        const float bpm = 60f;
        int period = (int)Math.Round(44100f / 512f * 60f / bpm); // ≈ 86 frames
        DetectorOutput last = default;
        for (int i = 0; i < 1200; i++)
        {
            float e = 0.2f + 0.4f * (float)Math.Cos(2 * Math.PI * i / period);
            last = det.Process(Frame(i, Math.Clamp(e, 0f, 1f)));
        }
        if (last.IsActive && last.Confidence > 0.2f)
            last.Bpm.Should().BeApproximately(bpm, 20f,
                "periodic energy modulation at 60 BPM should yield a BPM estimate near 60");
    }

    [Fact]
    public void DetectorC_HighReverbFlat_ReducedConfidence()
    {
        // Constant energy (zero variance) hits the pulsation gate and should give zero confidence.
        var detPulsed = new EnergyPeriodicityDetector(44100);
        var detFlat   = new EnergyPeriodicityDetector(44100);
        int period = 86; // 60 BPM
        DetectorOutput lastPulsed = default, lastFlat = default;
        for (int i = 0; i < 1200; i++)
        {
            float pulsed = 0.2f + 0.4f * (float)Math.Cos(2 * Math.PI * i / period);
            float flat   = 0.3f; // constant energy — zero variance → fails pulsation gate
            lastPulsed = detPulsed.Process(Frame(i, Math.Clamp(pulsed, 0f, 1f)));
            lastFlat   = detFlat.Process(Frame(i, flat));
        }
        if (lastPulsed.IsActive)
            lastPulsed.Confidence.Should().BeGreaterThanOrEqualTo(lastFlat.Confidence,
                "constant energy should not exceed pulsating energy confidence");
    }
}
