namespace Aurora.Show.Tests;

/// <summary>
/// Atmosphere as a held, fading target — closed 2026-10-02. <see cref="EffectsEngine.SetAtmosphere"/>/
/// <see cref="EffectsEngine.PreviewAtmosphere"/> replace the target immediately, never queued, and
/// <see cref="EffectsEngine.Apply"/> fades Pump/Fan toward it over a fixed ~1s rather than snapping —
/// the same shape UV's fade has, and for the same reason: a cosmetic smoothing of the *number*, not a
/// reopening of "Atmosphere is a sustained target, never an impulse" (<c>Specs.Reference/03-Show.md</c>). The
/// room itself still takes minutes to actually respond regardless of how the byte moves. Fixture-level
/// wiring lives in <c>EffectsComposer.Apply</c> and is covered by <c>ShowServiceTests</c>.
/// </summary>
public sealed class EffectsEngineAtmosphereTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    private static readonly AtmosphereProfile Medium = new()
    {
        Id = "test.medium", DisplayName = "Test Medium", Pump = 0.06f, Fan = 0.5f,
    };

    private static readonly AtmosphereProfile High = new()
    {
        Id = "test.high", DisplayName = "Test High", Pump = 0.12f, Fan = 0.8f,
    };

    private static readonly EffectsProfile TestEffectsProfile = new() { Name = "Test" };

    [Fact]
    public void SettingATarget_fadesFromOff_ratherThanSnapping()
    {
        var engine = new EffectsEngine();
        engine.PreviewAtmosphere(Medium);

        var output = engine.Apply(TestEffectsProfile, T0);

        // Starting point is AtmosphereProfiles.Off, the engine's own default — not yet Medium.
        output.Atmosphere.Pump.Should().BeLessThan(Medium.Pump);
    }

    [Fact]
    public void TheFade_settlesOnTheTarget_onceItsDurationHasPassed()
    {
        var engine = new EffectsEngine();
        engine.PreviewAtmosphere(Medium);
        engine.Apply(TestEffectsProfile, T0);

        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(2));

        output.Atmosphere.Pump.Should().Be(Medium.Pump);
        output.Atmosphere.Fan.Should().Be(Medium.Fan);
    }

    [Fact]
    public void PumpAndFan_fadeIndependently_atTheSameLinearRate()
    {
        var engine = new EffectsEngine();
        engine.PreviewAtmosphere(Medium);
        engine.Apply(TestEffectsProfile, T0); // fade starts here, from Off (Pump 0, Fan 0.2 floor)

        var halfway = engine.Apply(TestEffectsProfile, T0.AddSeconds(0.5));

        halfway.Atmosphere.Pump.Should().BeApproximately(Medium.Pump / 2f, 0.01f);
        halfway.Atmosphere.Fan.Should().BeApproximately((AtmosphereProfile.FanFloor + Medium.Fan) / 2f, 0.01f);
    }

    [Fact]
    public void RetargetingWhileFading_startsTheNewFade_fromWhereTheOldOneWasHeading()
    {
        // Same simplification UV's fade already accepts for a rapid re-pick: the new fade starts
        // from the previous target, not from the exact instantaneous blended value.
        var engine = new EffectsEngine();
        engine.PreviewAtmosphere(Medium);
        engine.Apply(TestEffectsProfile, T0); // fade toward Medium starts, not yet settled

        engine.PreviewAtmosphere(High);
        engine.Apply(TestEffectsProfile, T0.AddSeconds(0.1)); // retarget starts, interrupting the Medium fade
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(2.1)); // settle toward High

        output.Atmosphere.Pump.Should().Be(High.Pump);
        output.Atmosphere.Fan.Should().Be(High.Fan);
    }

    [Fact]
    public void RepushingTheSameTarget_doesNotRestartTheFade()
    {
        var engine = new EffectsEngine();
        engine.PreviewAtmosphere(Medium);
        engine.Apply(TestEffectsProfile, T0);
        engine.Apply(TestEffectsProfile, T0.AddSeconds(0.5)); // mid-fade

        engine.PreviewAtmosphere(Medium); // same value by record equality, not merely same reference
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(0.6));

        // Had this restarted the fade, Pump would be far short of 0.6/1.0 of the way to Medium.
        output.Atmosphere.Pump.Should().BeApproximately(Medium.Pump * 0.6f, 0.01f);
    }

    [Fact]
    public void SetAtmosphere_withUnknownId_leavesTheTargetStanding()
    {
        var engine = new EffectsEngine();
        engine.SetAtmosphere("test.unknown");

        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(2));

        output.Atmosphere.Pump.Should().Be(AtmosphereProfiles.Off.Pump,
            "a mistyped id must not silently move the target off its default any more than off a real selection");
    }
}
