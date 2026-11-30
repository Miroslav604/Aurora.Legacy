namespace Aurora.Audio.Tests;

public class LevelMeterTests
{
    private readonly LevelMeter _meter = new();

    [Fact]
    public void Measure_Silence_RmsDbVeryLow()
    {
        var state = _meter.Measure(SignalFactory.Silence());
        state.RmsDb.Should().BeLessThan(-90f);
    }

    [Fact]
    public void Measure_FullScale_RmsDbNearZero()
    {
        var samples = Enumerable.Repeat(1.0f, 2048).ToArray();
        var state = _meter.Measure(samples);
        state.RmsDb.Should().BeApproximately(0f, 1f);
    }

    [Fact]
    public void Measure_NotClipping_OnNormalSignal()
    {
        var state = _meter.Measure(SignalFactory.Sine(440f, 2048));
        state.IsClipping.Should().BeFalse();
    }

    [Fact]
    public void Measure_IsClipping_OnOverdriveSignal()
    {
        var samples = Enumerable.Repeat(1.5f, 512).ToArray();
        var state = _meter.Measure(samples);
        state.IsClipping.Should().BeTrue();
    }

    [Fact]
    public void Measure_PeakDb_HigherThanRmsDb()
    {
        var state = _meter.Measure(SignalFactory.Sine(440f, 2048));
        state.PeakDb.Should().BeGreaterThanOrEqualTo(state.RmsDb);
    }
}
