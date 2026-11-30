namespace Aurora.Show.Tests;

/// <summary>
/// UV as a held, fading target: <see cref="EffectsEngine.SetUvTarget"/> replaces it immediately,
/// never queued, and <see cref="EffectsEngine.Apply"/> blends toward it over a fixed ~1s rather than
/// snapping — the same shape for off→on, on→profile-change, and on→off, with no special case for any
/// of the three. Fixture-level wiring (matching FixtureNames against the rig, and the Spot/Spider
/// darken fade) lives in EffectsComposer.Apply and is covered by ShowServiceTests.
/// </summary>
public sealed class EffectsEngineUvTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

    private static readonly UvProfile ProfileA = new()
    {
        Name = "A", FixtureNames = ["WL", "WR"], Intensity = 0.5f,
    };

    private static readonly UvProfile ProfileB = new()
    {
        Name = "B", FixtureNames = ["WL", "WR"], Intensity = 0.8f,
    };

    private static readonly EffectsProfile TestEffectsProfile = new() { Name = "Test" };

    [Fact]
    public void SettingATarget_fadesFromOff_ratherThanSnapping()
    {
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);

        var output = engine.Apply(TestEffectsProfile, T0);

        output.UvBlend.From.Should().BeNull("there was nothing to fade from");
        output.UvBlend.To.Should().Be(ProfileA);
        output.UvBlend.Progress.Should().Be(0f, "the fade has only just started");
    }

    [Fact]
    public void TheFade_settlesOnTheTarget_onceItsDurationHasPassed()
    {
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);
        engine.Apply(TestEffectsProfile, T0);

        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(2));

        output.UvBlend.Progress.Should().Be(1f);
        output.UvBlend.To.Should().Be(ProfileA);
    }

    [Fact]
    public void ClearingTheTarget_fadesToOff_theSameWayActivationFadesOn()
    {
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);
        engine.Apply(TestEffectsProfile, T0);                // fade starts
        engine.Apply(TestEffectsProfile, T0.AddSeconds(2));  // let it settle

        engine.SetUvTarget(null);
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(2.1));

        output.UvBlend.From.Should().Be(ProfileA);
        output.UvBlend.To.Should().BeNull();
        output.UvBlend.Progress.Should().BeApproximately(0f, 0.05f, "the off-fade has only just started");
    }

    [Fact]
    public void StaysOnIndefinitely_untilRetargeted_unlikeTheOldFixedDurationFlash()
    {
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);
        engine.Apply(TestEffectsProfile, T0);

        // The old behaviour expired after 4 seconds. A held target must not, with or without one.
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(30));

        output.UvBlend.To.Should().Be(ProfileA);
        output.UvBlend.Progress.Should().Be(1f);
    }

    [Fact]
    public void PickingADifferentProfileWhileOn_retargetsTheFade_fromWhereTheOldOneWasHeading()
    {
        // The simplification this pins: a rapid re-pick starts the new fade from the previous
        // target, not from the exact instantaneous blended value — the same "second trigger takes
        // over" shape Strobe already accepts for a mid-burst re-trigger.
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);
        engine.Apply(TestEffectsProfile, T0); // fade A in, not yet settled

        engine.SetUvTarget(ProfileB);
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(0.1));

        output.UvBlend.From.Should().Be(ProfileA);
        output.UvBlend.To.Should().Be(ProfileB);
    }

    [Fact]
    public void RepushingTheSameTarget_doesNotRestartTheFade()
    {
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);
        engine.Apply(TestEffectsProfile, T0);
        engine.Apply(TestEffectsProfile, T0.AddSeconds(0.5)); // mid-fade

        engine.SetUvTarget(ProfileA); // same value by record equality, not merely same reference
        var output = engine.Apply(TestEffectsProfile, T0.AddSeconds(0.6));

        // Had this restarted the fade, progress would have reset toward 0 instead of continuing on.
        output.UvBlend.Progress.Should().BeApproximately(0.6f, 0.05f);
    }

    [Fact]
    public void Blackout_suppressesOutput_withoutResettingTheTarget()
    {
        var engine = new EffectsEngine();
        engine.SetUvTarget(ProfileA);
        engine.Apply(TestEffectsProfile, T0);                // fade starts
        engine.Apply(TestEffectsProfile, T0.AddSeconds(2));  // settled

        engine.EnqueueRequest(new LiveEffectRequest { Effect = LiveEffectType.Blackout });
        var duringBlackout = engine.Apply(TestEffectsProfile, T0.AddSeconds(3));
        duringBlackout.UvBlend.To.Should().BeNull("blackout suppresses every effect while active");

        // Blackout lasts 5 s and never touched the UV target — UV should resume once it expires,
        // already settled rather than fading back in from nothing.
        var afterBlackout = engine.Apply(TestEffectsProfile, T0.AddSeconds(8));
        afterBlackout.UvBlend.To.Should().Be(ProfileA);
        afterBlackout.UvBlend.Progress.Should().Be(1f);
    }
}
