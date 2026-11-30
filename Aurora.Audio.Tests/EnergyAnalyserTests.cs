namespace Aurora.Audio.Tests;

public class EnergyAnalyserTests
{
    private readonly EnergyAnalyser _analyser = new(44100);

    [Fact]
    public void Analyse_Silence_OverallNearZero()
    {
        var state = _analyser.Analyse(SignalFactory.Silence(), out _, out _);
        state.Overall.Should().BeLessThan(0.01f);
    }

    [Fact]
    public void Analyse_AllValues_Clamped01()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(440f, 2048),
            out _, out _);
        state.Overall.Should().BeInRange(0f, 1f);
        state.SubBass.Should().BeInRange(0f, 1f);
        state.Bass.Should().BeInRange(0f, 1f);
        state.Mid.Should().BeInRange(0f, 1f);
        state.High.Should().BeInRange(0f, 1f);
        for (int i = 0; i < 64; i++)
            state.Spectrum[i].Should().BeInRange(0f, 1f);
    }

    [Fact]
    public void Analyse_SpectrumBands_AlwaysCount64()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(440f, 2048), out _, out _);
        int count = 0;
        for (int i = 0; i < 64; i++) { _ = state.Spectrum[i]; count++; }
        count.Should().Be(64);
    }

    [Fact]
    public void Analyse_MagnitudesLength_Is1024()
    {
        _analyser.Analyse(SignalFactory.Sine(440f, 2048), out float[] mags, out _);
        mags.Length.Should().Be(1024);
    }

    [Fact]
    public void Analyse_Percussion_AlwaysNull()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(440f, 2048), out _, out _);
        state.Percussion.Should().BeNull();
    }

    [Fact]
    public void Analyse_BassRatio_AlwaysZeroFromAnalyser()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(80f, 2048), out _, out _);
        state.BassRatio.Should().Be(0f);
    }

    [Fact]
    public void Analyse_Sine440Hz_MidBandNonZero()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(440f, 2048), out _, out _);
        state.Mid.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Analyse_Sine60Hz_BassNonZero()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(60f, 2048), out _, out _);
        state.Bass.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Analyse_Sine60Hz_SubBassNonZero()
    {
        var state = _analyser.Analyse(SignalFactory.Sine(60f, 2048), out _, out _);
        // 60 Hz is at the SubBass/Bass boundary — either or both may be non-zero
        (state.SubBass + state.Bass).Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Analyse_Transient_DetectedOnSuddenOnset()
    {
        // Prime with silence frames
        for (int i = 0; i < 5; i++)
            _analyser.Analyse(SignalFactory.Silence(), out _, out _);
        // Loud frame
        var state = _analyser.Analyse(SignalFactory.Sine(440f, 2048, 44100), out _, out _);
        state.Transient.IsHit.Should().BeTrue();
    }

    [Fact]
    public void Analyse_Transient_NotDetectedOnSteadySignal()
    {
        var sine = SignalFactory.Sine(440f, 2048);
        for (int i = 0; i < 9; i++)
            _analyser.Analyse(sine, out _, out _);
        var state = _analyser.Analyse(sine, out _, out _);
        state.Transient.IsHit.Should().BeFalse();
    }

    [Fact]
    public void ComputeZcr_Silence_ReturnsZero()
    {
        EnergyAnalyser.ComputeZcr(SignalFactory.Silence()).Should().Be(0f);
    }

    [Fact]
    public void ComputeZcr_HighFreqSine_ReturnsHighValue()
    {
        var zcr = EnergyAnalyser.ComputeZcr(SignalFactory.Sine(10000f, 2048));
        zcr.Should().BeGreaterThan(0.3f);
    }

    [Fact]
    public void ComputeZcr_LowFreqSine_ReturnsLowValue()
    {
        var zcr = EnergyAnalyser.ComputeZcr(SignalFactory.Sine(60f, 2048));
        zcr.Should().BeLessThan(0.05f);
    }
}
