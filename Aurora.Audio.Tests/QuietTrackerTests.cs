namespace Aurora.Audio.Tests;

public class QuietTrackerTests
{
    [Fact]
    public void Update_Silence_IsSilentAndIsQuiet()
    {
        var tracker = new QuietTracker();
        var state = tracker.Update(0f, 1f / 86f);
        state.IsSilent.Should().BeTrue();
        state.IsQuiet.Should().BeTrue();
    }

    [Fact]
    public void Update_QuietSignal_NotSilentButIsQuiet()
    {
        var tracker = new QuietTracker();
        var state = tracker.Update(0.06f, 1f / 86f);
        state.IsSilent.Should().BeFalse();
        state.IsQuiet.Should().BeTrue();
    }

    [Fact]
    public void Update_LoudSignal_NeitherQuietNorSilent()
    {
        var tracker = new QuietTracker();
        var state = tracker.Update(0.5f, 1f / 86f);
        state.IsSilent.Should().BeFalse();
        state.IsQuiet.Should().BeFalse();
    }

    [Fact]
    public void Update_Duration_AccumulatesWhileQuiet()
    {
        var tracker = new QuietTracker();
        float dt = 1f / 86f;
        for (int i = 0; i < 3; i++)
            tracker.Update(0f, dt);
        var state = tracker.Update(0f, dt);
        state.Duration.Should().BeApproximately(4 * dt, 0.001f);
    }

    [Fact]
    public void Update_Duration_ResetsWhenLoud()
    {
        var tracker = new QuietTracker();
        for (int i = 0; i < 3; i++) tracker.Update(0f, 1f / 86f);
        var state = tracker.Update(0.5f, 1f / 86f);
        state.Duration.Should().Be(0f);
    }

    [Fact]
    public void Update_Intensity_ReflectsInput()
    {
        var tracker = new QuietTracker();
        var state = tracker.Update(0.42f, 1f / 86f);
        state.Intensity.Should().Be(0.42f);
    }

    [Fact]
    public void Update_IsSilentImpliesIsQuiet()
    {
        var tracker = new QuietTracker();
        var state = tracker.Update(0.01f, 1f / 86f);
        if (state.IsSilent)
            state.IsQuiet.Should().BeTrue();
    }
}
