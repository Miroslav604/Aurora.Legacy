namespace Aurora.Show.Tests;

/// <summary>
/// Strobe as a momentary burst — fires once per trigger, carries whichever StrobeProfile the
/// trigger held, and self-expires after that profile's own Duration. The opposite shape from UV's
/// sustained toggle. Fixture-level wiring (Wash-only targeting, White force-activation) lives in
/// EffectsComposer.Apply and is covered by ShowServiceTests.
/// </summary>
public sealed class EffectsEngineStrobeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    private static readonly StrobeProfile TestProfile = new()
    {
        Name = "Test", Speed = 0.8f, Duration = 2f, Color = StrobeColorTreatment.White,
    };

    // Carries nothing but a name on purpose: an EffectsProfile has no say over whether a strobe
    // trigger is honoured. It is still the Apply parameter, so the tests need one.
    private static readonly EffectsProfile TestEffectsProfile = new() { Name = "Test" };

    [Fact]
    public void Trigger_carriesTheSelectedProfile_untilItsOwnDurationExpires()
    {
        var engine = new EffectsEngine();

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = TestProfile });
        var output = engine.Apply(TestEffectsProfile, T0);

        output.Strobe.Should().Be(TestProfile);
        output.ActiveEffects.Should().Contain(LiveEffectType.Strobe);

        // TestProfile.Duration is 2s — still burning just under that.
        var stillOn = engine.Apply(TestEffectsProfile, T0.AddSeconds(1.9));
        stillOn.Strobe.Should().Be(TestProfile);

        var expired = engine.Apply(TestEffectsProfile, T0.AddSeconds(2.1));
        expired.Strobe.Should().BeNull();
        expired.ActiveEffects.Should().NotContain(LiveEffectType.Strobe);
    }

    [Fact]
    public void Trigger_withNoProfile_fallsBackRatherThanGoingDark()
    {
        // Live's button doesn't have its own picker yet — must keep working, not silently do nothing.
        var engine = new EffectsEngine();

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe });
        var output = engine.Apply(TestEffectsProfile, T0);

        output.Strobe.Should().NotBeNull();
        output.Strobe!.Color.Should().Be(StrobeColorTreatment.CurrentColor);
    }

    /// <summary>
    /// Pins the no-cooldown rule: a trigger arriving mid-burst takes over rather than being swallowed.
    /// The pre-2026-09-30 engine rate-limited this from <c>EffectsProfile.StrobeCooldown</c>, which made
    /// the button do nothing — the one failure mode the operator cannot tell from broken hardware.
    /// </summary>
    [Fact]
    public void SecondTrigger_midBurst_takesOverAndRedatesTheExpiry()
    {
        var engine = new EffectsEngine();
        var later  = new StrobeProfile { Name = "Later", Speed = 0.2f, Duration = 3f };

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = TestProfile });
        engine.Apply(TestEffectsProfile, T0);

        // 1s into TestProfile's 2s burst, which would have ended at T0+2.
        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = later });
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(1));
        output.Strobe.Should().Be(later);

        // Still burning past where the first burst would have expired: `later`'s own 3s Duration runs
        // from the re-trigger, not from the original trigger.
        engine.Apply(TestEffectsProfile, T0.AddSeconds(3.9)).Strobe.Should().Be(later);
        engine.Apply(TestEffectsProfile, T0.AddSeconds(4.1)).Strobe.Should().BeNull();
    }

    [Fact]
    public void SecondTrigger_afterTheFirstBurstExpired_carriesTheNewProfile()
    {
        var engine = new EffectsEngine();
        var later  = new StrobeProfile { Name = "Later", Speed = 0.2f, Duration = 1f };

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = TestProfile });
        engine.Apply(TestEffectsProfile, T0);

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = later });
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(3));

        output.Strobe.Should().Be(later);
    }

    [Fact]
    public void Blackout_suppressesOutput_withoutClearingTheBurstEarly()
    {
        var engine = new EffectsEngine();

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Strobe, StrobeProfile = TestProfile });
        engine.Apply(TestEffectsProfile, T0);

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        var duringBlackout = engine.Apply(TestEffectsProfile, T0.AddSeconds(1));
        duringBlackout.Strobe.Should().BeNull("blackout suppresses every effect while active");

        // Blackout lasts 5s; the strobe burst (2s) would have expired on its own well before that,
        // so nothing resumes here — unlike UV, there is no toggle state for blackout to have masked.
        var afterBlackout = engine.Apply(TestEffectsProfile, T0.AddSeconds(6));
        afterBlackout.Strobe.Should().BeNull();
    }
}
