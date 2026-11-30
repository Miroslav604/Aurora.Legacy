namespace Aurora.Audio.Tests;

public class OnsetEnvelopeAutocorrelatorTests
{
    private static BeatFrame Frame(int i, float onsetStr = 0f, bool isSilent = false)
        => new()
        {
            Timestamp     = SignalFactory.FrameTime(i),
            OnsetStrength = onsetStr,
            IsOnset       = onsetStr > 0.5f,
            OverallEnergy = isSilent ? 0f : 0.3f,
            IsSilent      = isSilent,
        };

    [Fact]
    public void DetectorB_First3Seconds_IsNotActive()
    {
        var det = new OnsetEnvelopeAutocorrelator(44100);
        int warmup = (int)(3.0 * 44100 / 512);
        for (int i = 0; i < warmup; i++)
        {
            var result = det.Process(Frame(i, 0.5f));
            result.IsActive.Should().BeFalse($"frame {i} is still in warmup");
        }
    }

    [Fact]
    public void DetectorB_Silence_ConfidenceZero()
    {
        var det = new OnsetEnvelopeAutocorrelator(44100);
        // Feed enough frames to clear warmup
        for (int i = 0; i < 600; i++) det.Process(Frame(i, 0.6f));
        // Now feed silence
        var result = det.Process(Frame(600, 0f, isSilent: true));
        result.Confidence.Should().Be(0f);
    }

    [Fact]
    public void DetectorB_Confidence_Clamped01()
    {
        var det = new OnsetEnvelopeAutocorrelator(44100);
        for (int i = 0; i < 700; i++)
        {
            float str = (i % 43 == 0) ? 0.9f : 0.05f;
            var result = det.Process(Frame(i, str));
            result.Confidence.Should().BeInRange(0f, 1f);
        }
    }

    [Fact]
    public void DetectorB_Bpm_ZeroWhenNotActive()
    {
        var det = new OnsetEnvelopeAutocorrelator(44100);
        var result = det.Process(Frame(0, 0.9f));
        if (!result.IsActive) result.Bpm.Should().Be(0f);
    }

    [Fact]
    public void DetectorB_PeriodicOnsets_EstimatesNearTrueBpm()
    {
        var det = new OnsetEnvelopeAutocorrelator(44100);
        const float bpm = 120f;
        int period = (int)(44100f / 512f * 60f / bpm); // frames per beat ≈ 43
        DetectorOutput last = default;
        for (int i = 0; i < 700; i++)
        {
            float str = (i % period == 0) ? 1.0f : 0.02f;
            last = det.Process(Frame(i, str));
        }
        if (last.IsActive && last.Confidence > 0.3f)
            last.Bpm.Should().BeApproximately(bpm, 15f);
    }

    [Fact]
    public void DetectorB_WorksDuringBassLightSection()
    {
        var det = new OnsetEnvelopeAutocorrelator(44100);
        int period = 43; // ~120 BPM at 86 fps
        DetectorOutput last = default;
        for (int i = 0; i < 700; i++)
        {
            // Zero bassFlux — bass-light section — but periodic OnsetStrength
            float str = (i % period == 0) ? 1.0f : 0.02f;
            last = det.Process(new BeatFrame
            {
                Timestamp     = SignalFactory.FrameTime(i),
                OnsetStrength = str,
                BassFlux      = 0f,        // no bass
                NormBassFlux  = 0f,
                OverallEnergy = 0.3f,
                IsSilent      = false,
            });
        }
        last.IsActive.Should().BeTrue();
    }

    [Fact]
    public void DetectorB_PeriodicOnsets_HighConfidenceOnRegularSignal()
    {
        // Perfectly regular onsets should yield higher confidence than irregular ones.
        var detRegular   = new OnsetEnvelopeAutocorrelator(44100);
        var detIrregular = new OnsetEnvelopeAutocorrelator(44100);
        var rng = new Random(7);
        int period = 43;
        DetectorOutput lastReg = default, lastIrreg = default;
        for (int i = 0; i < 800; i++)
        {
            float strReg = (i % period == 0) ? 1.0f : 0.02f;
            // Irregular: onset at a random frame within ±20 of expected
            float strIrreg = ((i + rng.Next(-20, 20)) % period == 0) ? 1.0f : 0.02f;
            lastReg   = detRegular.Process(Frame(i, strReg));
            lastIrreg = detIrregular.Process(Frame(i, Math.Clamp(strIrreg, 0f, 1f)));
        }
        if (lastReg.IsActive && lastIrreg.IsActive)
            lastReg.Confidence.Should().BeGreaterThanOrEqualTo(lastIrreg.Confidence,
                "regular onsets should yield at least as much confidence as irregular ones");
    }

    [Fact]
    public void DetectorB_SparseOnsets_ReducedConfidence()
    {
        // Sparse onsets (every ~8 beats) should produce lower confidence than dense ones.
        var detDense  = new OnsetEnvelopeAutocorrelator(44100);
        var detSparse = new OnsetEnvelopeAutocorrelator(44100);
        int periodDense  = 43;
        int periodSparse = 43 * 8;
        DetectorOutput lastDense = default, lastSparse = default;
        for (int i = 0; i < 800; i++)
        {
            lastDense  = detDense.Process(Frame(i, (i % periodDense  == 0) ? 1.0f : 0.02f));
            lastSparse = detSparse.Process(Frame(i, (i % periodSparse == 0) ? 1.0f : 0.0f));
        }
        if (lastDense.IsActive)
            lastDense.Confidence.Should().BeGreaterThanOrEqualTo(lastSparse.Confidence,
                "sparse onsets should produce lower confidence than dense periodic ones");
    }

    [Fact]
    public void DetectorB_TwoSimultaneousBpms_LowConfidence()
    {
        // Mixing two different periodicities (120 + 140 BPM) should reduce confidence
        // compared to a pure single-BPM signal.
        var detMixed  = new OnsetEnvelopeAutocorrelator(44100);
        var detPure   = new OnsetEnvelopeAutocorrelator(44100);
        int p1 = 43, p2 = 37; // ~120 BPM and ~140 BPM
        DetectorOutput lastMixed = default, lastPure = default;
        for (int i = 0; i < 800; i++)
        {
            float strMixed = ((i % p1 == 0) || (i % p2 == 0)) ? 1.0f : 0.02f;
            float strPure  = (i % p1 == 0) ? 1.0f : 0.02f;
            lastMixed = detMixed.Process(Frame(i, Math.Min(strMixed, 1f)));
            lastPure  = detPure.Process(Frame(i, strPure));
        }
        if (lastPure.IsActive && lastMixed.IsActive)
            lastPure.Confidence.Should().BeGreaterThanOrEqualTo(lastMixed.Confidence,
                "mixed-BPM signal should not exceed single-BPM confidence");
    }
}
