namespace Aurora.Show.Tests;

/// <summary>
/// The <c>override ?? Vibe</c> rule in one place (S1). The director's own use of it is covered by the golden
/// regressions and the override tests; these pin the resolver's contract directly.
/// </summary>
public sealed class ProfileResolverTests
{
    private static VibeDefinition Vibe(string name) => VibeCatalog.FindAnyPhase(name)!.Value.Vibe;

    [Fact]
    public void NoOverrides_resolvesEveryEngineToTheVibesOwnProfile_byReference()
    {
        var vibe = Vibe("LaserDimension");
        var r = new ProfileResolver(vibe);

        r.Color.Should().BeSameAs(vibe.Color);
        r.Stage.Should().BeSameAs(vibe.Stage);
        r.Motion.Should().BeSameAs(vibe.Motion);
        r.Transition.Should().BeSameAs(vibe.Transition);
        r.Effects.Should().BeSameAs(vibe.Effects);
    }

    [Fact]
    public void AnOverride_wins_onlyForItsOwnEngine_andKeepsItsIdentity()
    {
        var vibe = Vibe("ImmersiveGlow");
        var r = new ProfileResolver(vibe);
        var motion = MotionProfiles.All.First(m => !ReferenceEquals(m, vibe.Motion));
        var effects = EffectsProfiles.LaserDimension;

        r.SetOverrides(new ProfileOverrides { Motion = motion, Effects = effects });

        r.Motion.Should().BeSameAs(motion);
        r.Effects.Should().BeSameAs(effects);
        r.Color.Should().BeSameAs(vibe.Color);
        r.Stage.Should().BeSameAs(vibe.Stage);
        r.Transition.Should().BeSameAs(vibe.Transition);
    }

    [Fact]
    public void ClearOverrides_returnsToTheVibe_andChangingTheVibeKeepsOverrides()
    {
        var a = Vibe("ImmersiveGlow");
        var b = Vibe("LaserDimension");
        var r = new ProfileResolver(a);
        var motion = MotionProfiles.All.First(m => !ReferenceEquals(m, a.Motion) && !ReferenceEquals(m, b.Motion));
        r.SetOverrides(new ProfileOverrides { Motion = motion });

        r.Vibe = b;                                   // overrides survive a Vibe change
        r.Motion.Should().BeSameAs(motion);
        r.Stage.Should().BeSameAs(b.Stage);

        r.ClearOverrides();
        r.Motion.Should().BeSameAs(b.Motion);
        r.Overrides.HasAny.Should().BeFalse();
    }

    [Fact]
    public void VibeBound_ignoresOverrides()
    {
        var vibe = Vibe("ImmersiveGlow");
        var r = new ProfileResolver(vibe);
        r.SetOverrides(new ProfileOverrides { Effects = EffectsProfiles.LaserDimension });

        r.VibeBound.Effects.Should().BeSameAs(vibe.Effects);
        r.VibeBound.Color.Should().BeSameAs(vibe.Color);
    }
}
