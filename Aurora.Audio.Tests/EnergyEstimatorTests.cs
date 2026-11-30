namespace Aurora.Audio.Tests;

public class EnergyEstimatorTests
{
    private static EnergyState MakeEnergy(float overall, float bass = 0f, float mid = 0f, float high = 0f)
        => new() { Overall = overall, Bass = bass, Mid = mid, High = high };

    [Fact]
    public void Update_Silence_SectionIsSilent()
    {
        var est = new EnergyEstimator();
        var (_, _, _, _, _, section, _) = est.Update(MakeEnergy(0.005f), 1f / 86f);
        section.Should().Be(MusicEnergyState.Silent);
    }

    [Fact]
    public void Update_LowEnergy_SectionIsLowEnergy()
    {
        var est = new EnergyEstimator();
        for (int i = 0; i < 25; i++)
            est.Update(MakeEnergy(0.03f), 1f / 86f);
        var (_, _, _, _, _, section, _) = est.Update(MakeEnergy(0.03f), 1f / 86f);
        section.Should().Be(MusicEnergyState.LowEnergy);
    }

    [Fact]
    public void Update_LoudSignal_SectionIsGroove()
    {
        var est = new EnergyEstimator();
        for (int i = 0; i < 30; i++)
            est.Update(MakeEnergy(0.5f), 1f / 86f);
        var (_, _, _, _, _, section, _) = est.Update(MakeEnergy(0.5f), 1f / 86f);
        section.Should().Be(MusicEnergyState.Groove);
    }

    [Fact]
    public void Update_BassRatio_SumsToOne()
    {
        var est = new EnergyEstimator();
        var energy = new EnergyState { Overall = 0.5f, SubBass = 0.2f, Bass = 0.3f, LowMid = 0.1f, Mid = 0.2f, HighMid = 0.1f, High = 0.05f, Air = 0.05f };
        var (b, m, h, _, _, _, _) = est.Update(energy, 1f / 86f);
        (b + m + h).Should().BeApproximately(1f, 0.01f);
    }

    [Fact]
    public void Update_BassHeavySignal_BassRatioHigh()
    {
        var est = new EnergyEstimator();
        var energy = new EnergyState { Overall = 0.5f, SubBass = 0.4f, Bass = 0.4f, LowMid = 0.02f, Mid = 0.02f, HighMid = 0.01f, High = 0.01f, Air = 0.01f };
        var (bassRatio, midRatio, highRatio, _, _, _, _) = est.Update(energy, 1f / 86f);
        bassRatio.Should().BeGreaterThan(midRatio);
        bassRatio.Should().BeGreaterThan(highRatio);
    }

    [Fact]
    public void Update_EnergyDelta_PositiveOnSuddenLoudness()
    {
        var est = new EnergyEstimator();
        for (int i = 0; i < 20; i++) est.Update(MakeEnergy(0.05f), 1f / 86f);
        var (_, _, _, delta, _, _, _) = est.Update(MakeEnergy(0.8f), 1f / 86f);
        delta.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void Update_EnergyDelta_NegativeOnSuddenQuiet()
    {
        var est = new EnergyEstimator();
        for (int i = 0; i < 20; i++) est.Update(MakeEnergy(0.7f), 1f / 86f);
        var (_, _, _, delta, _, _, _) = est.Update(MakeEnergy(0.02f), 1f / 86f);
        delta.Should().BeLessThan(0f);
    }

    [Fact]
    public void Update_SectionConfidence_NonZeroAfterWarmup()
    {
        var est = new EnergyEstimator();
        float conf = 0f;
        for (int i = 0; i < 35; i++)
        {
            var (_, _, _, _, _, _, c) = est.Update(MakeEnergy(0.4f), 1f / 86f);
            conf = c;
        }
        conf.Should().BeGreaterThan(0f);
    }
}
