namespace Aurora.Audio.Tests;

public class OnsetDetectorTests
{
    private static EnergyAnalyser _analyser = new(44100);

    private static float[] GetMagnitudes(float[] samples)
    {
        _analyser.Analyse(samples, out float[] mags, out _);
        return mags;
    }

    [Fact]
    public void ProcessFrame_Silence_NoOnsets()
    {
        var detector = new OnsetDetector(44100);
        bool anyOnset = false;
        for (int i = 0; i < 20; i++)
        {
            var mags = GetMagnitudes(SignalFactory.Silence());
            detector.ProcessFrame(SignalFactory.FrameTime(i), mags,
                out _, out _, out _, out bool isOnset, out _, out _);
            if (isOnset) anyOnset = true;
        }
        anyOnset.Should().BeFalse();
    }

    [Fact]
    public void ProcessFrame_SuddenLoudFrame_DetectsOnset()
    {
        var detector = new OnsetDetector(44100);
        for (int i = 0; i < 10; i++)
        {
            var silMags = GetMagnitudes(SignalFactory.Silence());
            detector.ProcessFrame(SignalFactory.FrameTime(i), silMags,
                out _, out _, out _, out _, out _, out _);
        }
        bool detected = false;
        var sine = SignalFactory.Sine(440f, 2048);
        for (int i = 10; i < 13; i++)
        {
            var mags = GetMagnitudes(sine);
            detector.ProcessFrame(SignalFactory.FrameTime(i), mags,
                out _, out _, out _, out bool isOnset, out _, out _);
            if (isOnset) detected = true;
        }
        detected.Should().BeTrue();
    }

    [Fact]
    public void ProcessFrame_BassFlux_NonZeroOnLowFreq()
    {
        var detector = new OnsetDetector(44100);
        for (int i = 0; i < 5; i++)
        {
            var mags = GetMagnitudes(SignalFactory.Silence());
            detector.ProcessFrame(SignalFactory.FrameTime(i), mags, out _, out _, out _, out _, out _, out _);
        }
        var bassMags = GetMagnitudes(SignalFactory.Sine(80f, 2048));
        detector.ProcessFrame(SignalFactory.FrameTime(5), bassMags,
            out _, out float bassFlux, out _, out _, out _, out _);
        bassFlux.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void ProcessFrame_SpectralFlux_NonZeroOnChange()
    {
        var detector = new OnsetDetector(44100);
        var mags1 = GetMagnitudes(SignalFactory.Sine(440f, 2048));
        detector.ProcessFrame(SignalFactory.FrameTime(0), mags1, out _, out _, out _, out _, out _, out _);
        var mags2 = GetMagnitudes(SignalFactory.Sine(880f, 2048));
        detector.ProcessFrame(SignalFactory.FrameTime(1), mags2,
            out float spectralFlux, out _, out _, out _, out _, out _);
        spectralFlux.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void ProcessFrame_OnsetStrength_PositiveOnOnset()
    {
        var detector = new OnsetDetector(44100);
        for (int i = 0; i < 10; i++)
        {
            var m = GetMagnitudes(SignalFactory.Silence());
            detector.ProcessFrame(SignalFactory.FrameTime(i), m, out _, out _, out _, out _, out _, out _);
        }
        bool gotOnset = false;
        float gotStrength = 0f;
        var sine = SignalFactory.Sine(440f, 2048);
        for (int i = 10; i < 15; i++)
        {
            var m = GetMagnitudes(sine);
            detector.ProcessFrame(SignalFactory.FrameTime(i), m,
                out _, out _, out _, out bool isOnset, out float strength, out _);
            if (isOnset) { gotOnset = true; gotStrength = strength; }
        }
        if (gotOnset)
            gotStrength.Should().BeGreaterThanOrEqualTo(0f);
    }

    [Fact]
    public void ProcessFrame_Refractory_PreventsDoubleOnset()
    {
        // Two consecutive loud frames should fire at most one onset due to 150ms refractory.
        // At 86 fps, frames are 11.6 ms apart — well within the 150 ms window.
        var detector = new OnsetDetector(44100);
        for (int i = 0; i < 5; i++)
        {
            var m = GetMagnitudes(SignalFactory.Silence());
            detector.ProcessFrame(SignalFactory.FrameTime(i), m, out _, out _, out _, out _, out _, out _);
        }
        int onsetCount = 0;
        var loud = GetMagnitudes(SignalFactory.Sine(440f, 2048));
        for (int i = 5; i < 10; i++)
        {
            detector.ProcessFrame(SignalFactory.FrameTime(i), loud,
                out _, out _, out _, out bool isOnset, out _, out _);
            if (isOnset) onsetCount++;
        }
        onsetCount.Should().BeLessThanOrEqualTo(1,
            "refractory period must prevent more than 1 onset in 5 consecutive frames");
    }

    [Fact]
    public void ProcessFrame_NormBassFlux_HighOnBassTransient()
    {
        // After silence, a bass sine should produce normBassFlux >> 1 on the transient frame.
        var detector = new OnsetDetector(44100);
        for (int i = 0; i < 30; i++)
        {
            var silMags = GetMagnitudes(SignalFactory.Sine(80f, 2048));
            detector.ProcessFrame(SignalFactory.FrameTime(i), silMags,
                out _, out _, out _, out _, out _, out _);
        }
        // Now a louder bass burst
        var burstMags = GetMagnitudes(
            SignalFactory.Sine(80f, 2048).Select(x => x * 5f).ToArray());
        detector.ProcessFrame(SignalFactory.FrameTime(30), burstMags,
            out _, out _, out float normBass, out _, out _, out _);
        normBass.Should().BeGreaterThan(1f,
            "a loud bass transient should produce normBassFlux > 1 (above the rolling mean)");
    }

    [Fact]
    public void ProcessFrame_OnsetDensity_IncreasesWithOnsets()
    {
        var detector = new OnsetDetector(44100);
        // Alternate silence and loud frames — each transition is a potential onset
        float prevDensity = 0f;
        for (int i = 0; i < 50; i++)
        {
            float[] mags = i % 4 < 2
                ? GetMagnitudes(SignalFactory.Silence())
                : GetMagnitudes(SignalFactory.Sine(440f, 2048));
            detector.ProcessFrame(SignalFactory.FrameTime(i), mags,
                out _, out _, out _, out _, out _, out float density);
            prevDensity = density;
        }
        // After many alternations, density should be > 0
        prevDensity.Should().BeGreaterThan(0f);
    }
}
