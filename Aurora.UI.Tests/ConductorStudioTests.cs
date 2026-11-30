using Aurora.Show;
using Aurora.UI.Controls.Session;
using Aurora.UI.Services;

namespace Aurora.UI.Tests;

/// <summary>
/// S4b — what Studio's Conductor strip shows and what its session calls do, driven through the real <see cref="ShowService"/>: the strip's
/// text and enabling are a pure function of <see cref="ShowStatus"/> (<see cref="ConductorPanelModel"/>), so these tests need no window.
/// </summary>
public sealed class ConductorStudioTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();

    private sealed class Harness
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowService Show { get; } = ShowService.Create(Rig);
        internal AuroraSessionService Session { get; }
        internal Character Demo => Show.GetExperimentalCharacters().Single(c => c.Name == "Conductor Demo");

        internal Harness()
        {
            Session = new AuroraSessionService(null!, Show, null!);
            Show.SetVibeFromAnyPhase("ImmersiveGlow");
        }

        internal void Run(double seconds)
        {
            for (int i = 0; i < (int)(seconds / 0.025); i++) { _t = _t.AddMilliseconds(25); Show.Tick(new ShowContext { Now = _t }); }
        }

        internal ConductorPanelState Panel => ConductorPanelModel.From(Show.Status, Session.ExperimentalCharacter, Session.CurrentProfileOverrides);

        internal void RunUntil(Func<ConductorPanelState, bool> done, double maxSeconds = 200)
        {
            for (double t = 0; t < maxSeconds && !done(Panel); t += 0.025) Run(0.025);
        }
    }

    // ── Character activation ─────────────────────────────────────────────

    [Fact]
    public void NoCharacter_isStatedPlainly_andOffersNothingToControl()
    {
        var h = new Harness(); h.Run(1);
        var p = h.Panel;
        p.Mode.Should().Be(ConductorMode.NoCharacter);
        p.Badge.Should().Be("NO CHARACTER");
        (p.CanHold, p.CanNext, p.CanAuto).Should().Be((false, false, false));
        h.Session.CurrentProfileOverrides.Should().BeNull();
        h.Session.HasTuning.Should().BeFalse();
    }

    [Fact]
    public void SelectingACharacter_showsItRunning_andLeavesPhaseAndVibeAlone()
    {
        var h = new Harness(); h.Run(1);
        var before = h.Show.Status;

        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        var p = h.Panel;

        p.Mode.Should().Be(ConductorMode.Auto); p.Badge.Should().Be("AUTO");
        p.Character.Should().Be("Conductor Demo");
        p.Composition.Should().Be("home · Home");
        p.Detail.Should().StartWith("Developing").And.Contain("left");
        p.CanHold.Should().BeTrue(); p.CanNext.Should().BeTrue(); p.CanAuto.Should().BeFalse();
        h.Show.Status.ActivePhase.Should().Be(before.ActivePhase);
        h.Show.Status.ActiveVibeName.Should().Be(before.ActiveVibeName);
        h.Session.HasTuning.Should().BeFalse("choosing a Character is not a tuning, so TUNED stays off");
    }

    [Fact]
    public void ClearingTheCharacter_returnsToNoCharacter_andLeavesNoOverrides()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        h.Session.SetExperimentalCharacter(null); h.Run(1);
        h.Panel.Mode.Should().Be(ConductorMode.NoCharacter);
        h.Session.CurrentProfileOverrides.Should().BeNull();
    }

    [Fact]
    public void AnInvalidCharacter_isShownAsInvalid_withItsReason()
    {
        var h = new Harness();
        var bad = new Character { Name = "broken", Home = new Composition { Id = "h" }, Compositions = [new Composition { Id = "h" }] };
        h.Session.SetExperimentalCharacter(bad); h.Run(1);
        var p = h.Panel;
        p.Mode.Should().Be(ConductorMode.Invalid); p.Badge.Should().Be("INVALID");
        p.Character.Should().Be("broken");
        p.Detail.Should().Contain("Duplicate");
        (p.CanHold, p.CanNext, p.CanAuto).Should().Be((false, false, false));
    }

    [Fact]
    public void TheCharacterSurvivesVibeAndPhaseChanges_andTheStripShowsNoStaleComposition()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo);
        h.RunUntil(p => !p.Composition.StartsWith("home"));
        h.Panel.Composition.Should().NotStartWith("home");

        h.Show.SetVibe("ColorContrast");
        var p = h.Panel;
        p.Character.Should().Be("Conductor Demo");
        p.Composition.Should().Be("home · Home", "a new Vibe restarts the Conductor at Home");
        h.Show.Status.ActiveVibeName.Should().Be("ColorContrast");

        h.Show.SetPhase(PartyPhase.Moonlight);
        h.Panel.Character.Should().Be("Conductor Demo");
    }

    // ── Controls ─────────────────────────────────────────────────────────

    [Fact]
    public void Hold_freezesIt_AutoReleasesIt()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);

        h.Show.HoldComposition(true).Should().BeTrue(); h.Run(0.1);
        var held = h.Panel;
        held.Mode.Should().Be(ConductorMode.Held); held.Badge.Should().Be("HELD"); held.HoldOn.Should().BeTrue();
        held.CanAuto.Should().BeTrue(); held.AutoLabel.Should().Be("Auto");
        held.Detail.Should().Contain("Held");

        h.Run(120);
        h.Panel.Composition.Should().Be("home · Home", "a held composition does not move on");

        h.Show.HoldComposition(false); h.Run(0.1);
        h.Panel.Mode.Should().Be(ConductorMode.Auto);
        h.Panel.CanAuto.Should().BeFalse();
    }

    [Fact]
    public void Next_movesOn_isUnavailableDuringTheTransition_andBypassesHoldWithoutReleasingIt()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        h.Show.HoldComposition(true);

        h.Panel.CanNext.Should().BeTrue("Next works while held");
        h.Panel.NextHint.Should().Contain("Hold stays");
        h.Show.NextComposition().Should().BeTrue(); h.Run(0.1);

        var p = h.Panel;
        p.Detail.Should().StartWith("Fading out →");
        p.CanNext.Should().BeFalse(); p.NextHint.Should().Contain("transition");
        h.Show.NextComposition().Should().BeFalse();
        p.Presence.Should().BeLessThan(1f);

        h.RunUntil(s => s.CanNext);
        var arrived = h.Panel;
        arrived.Composition.Should().NotBe("home · Home");
        arrived.Mode.Should().Be(ConductorMode.Held, "Hold is still on");
    }

    [Fact]
    public void Next_isUnavailableWhileSuspended()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        h.Session.SetProfileOverrides((h.Session.CurrentProfileOverrides ?? new ProfileOverrides()) with { Motion = h.Show.GetVibesForPhase(PartyPhase.Sunset).First().Motion });
        h.Run(0.1);
        h.Panel.CanNext.Should().BeFalse();
        h.Panel.NextHint.Should().Contain("Suspended");
        h.Show.NextComposition().Should().BeFalse();
    }

    // ── Overrides ────────────────────────────────────────────────────────

    [Fact]
    public void ACreativeOverride_suspendsIt_visibly_andNamesTheOverride()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        var motion = h.Show.GetVibesForPhase(PartyPhase.Sunset).Select(v => v.Motion).First();
        h.Session.SetProfileOverrides(h.Session.CurrentProfileOverrides! with { Motion = motion }); h.Run(0.1);

        var p = h.Panel;
        p.Mode.Should().Be(ConductorMode.Suspended); p.Badge.Should().Be("SUSPENDED");
        p.Detail.Should().Contain("Motion");
        p.CanAuto.Should().BeTrue(); p.AutoLabel.Should().Be("Resume");
        (p.CanHold, p.CanNext).Should().Be((false, false));
        p.Character.Should().Be("Conductor Demo");
        h.Session.HasTuning.Should().BeTrue();
    }

    [Fact]
    public void AnEffectsOverride_doesNotSuspend()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        var effects = h.Show.GetVibesForPhase(PartyPhase.Sunset).Select(v => v.Effects).First();
        h.Session.SetProfileOverrides(h.Session.CurrentProfileOverrides! with { Effects = effects }); h.Run(0.1);
        h.Panel.Mode.Should().Be(ConductorMode.Auto);
    }

    [Fact]
    public void Resume_clearsOnlyTheCreativeOverrides_andRestartsFromHome()
    {
        var h = new Harness();
        var vibe = h.Show.GetVibesForPhase(PartyPhase.Sunset).First();
        h.Session.SetExperimentalCharacter(h.Demo);
        h.Session.SetProfileOverrides(h.Session.CurrentProfileOverrides! with { Motion = vibe.Motion, Color = vibe.Color, Effects = vibe.Effects });
        h.Run(1);
        h.Panel.Mode.Should().Be(ConductorMode.Suspended);

        h.Session.ClearCreativeOverrides(); h.Run(0.1);

        var o = h.Session.CurrentProfileOverrides!;
        (o.Motion, o.Color, o.Stage, o.Transition).Should().Be((null, null, null, null));
        o.Effects.Should().NotBeNull("Effects were not what suspended it, so they stay");
        o.Character.Should().BeSameAs(h.Demo);
        var p = h.Panel;
        p.Mode.Should().Be(ConductorMode.Auto);
        p.Detail.Should().StartWith("Resting", "it resumes from Home at presence 0, not mid-gesture");
        p.Presence.Should().Be(0f);
    }

    [Fact]
    public void Reset_clearsTuning_butKeepsTheCharacterOnTrial_andAutonomyReturns()
    {
        var h = new Harness();
        var vibe = h.Show.GetVibesForPhase(PartyPhase.Sunset).First();
        h.Session.SetExperimentalCharacter(h.Demo);
        h.Session.SetProfileOverrides(h.Session.CurrentProfileOverrides! with { Stage = vibe.Stage });
        h.Run(1);
        h.Panel.Mode.Should().Be(ConductorMode.Suspended);

        h.Session.ClearProfileOverrides(); h.Run(0.1);

        h.Session.ExperimentalCharacter.Should().BeSameAs(h.Demo);
        h.Session.HasTuning.Should().BeFalse();
        h.Panel.Mode.Should().Be(ConductorMode.Auto);
    }

    [Fact]
    public void ResetWithNoCharacter_leavesNothingBehind()
    {
        var h = new Harness();
        var vibe = h.Show.GetVibesForPhase(PartyPhase.Sunset).First();
        h.Session.SetProfileOverrides(new ProfileOverrides { Motion = vibe.Motion });
        h.Session.ClearProfileOverrides();
        h.Session.CurrentProfileOverrides.Should().BeNull();
        h.Session.HasTuning.Should().BeFalse();
    }

    [Fact]
    public void ViewingStudio_createsNoOverride_soNothingSuspends()
    {
        // What Studio does on activation and tab changes is read the applied profiles and load them into its editors; the editors' _loading guards
        // keep that from echoing back as an edit. At the session level the contract is: reading changes nothing.
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Demo); h.Run(1);
        for (int i = 0; i < 5; i++) { _ = h.Session.AppliedProfiles(); h.Run(0.2); }
        h.Session.HasTuning.Should().BeFalse();
        h.Session.CurrentProfileOverrides!.HasAny.Should().BeFalse();
        h.Panel.Mode.Should().Be(ConductorMode.Auto);
    }

    // ── Formatting ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(0f, "0:00")] [InlineData(0.2f, "0:01")] [InlineData(59f, "0:59")] [InlineData(61.5f, "1:02")] [InlineData(-3f, "0:00")]
    public void Clock_roundsUp_soItNeverShowsZeroWhileTimeRemains(float seconds, string expected)
        => ConductorPanelModel.Clock(seconds).Should().Be(expected);
}
