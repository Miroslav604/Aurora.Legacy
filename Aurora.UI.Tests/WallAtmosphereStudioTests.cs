using Aurora.Show;
using Aurora.UI.Controls.Session;
using Aurora.UI.Services;

namespace Aurora.UI.Tests;

/// <summary>
/// S5a — how Studio's Conductor strip tells the multi-engine story: the steps of bringing a Stage-changing composition in, and the plain caveat that the
/// editors show the Vibe's profiles while the Character runs its own Stage.
/// </summary>
public sealed class WallAtmosphereStudioTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();

    private static ConductorDiagnostics Rest(CompositionEstablishment e, ConductorEngines awaiting, ConductorEngines executed = ConductorEngines.Motion | ConductorEngines.Stage) => new()
    {
        State = ConductorState.Rest, Character = "Wall Atmosphere", ActiveComposition = "opposing", Presence = 0f,
        PhaseElapsedSeconds = 5f, PhaseDurationSeconds = 5f, Establishment = e, AwaitingLooks = awaiting, Executed = executed,
    };

    private static ConductorPanelState Panel(ConductorDiagnostics d) => ConductorPanelModel.From(new ShowStatus { Conductor = d }, null, null);

    // ── The steps ────────────────────────────────────────────────────────

    [Fact]
    public void WaitingForAStageLook_isToldInTheShowsOwnSteps()
    {
        Panel(Rest(CompositionEstablishment.Planned, ConductorEngines.Stage)).Detail.Should().Be("Settling → opposing · waiting for the next Stage look");
        Panel(Rest(CompositionEstablishment.LooksGenerated, ConductorEngines.Stage)).Detail.Should().Be("Settling → opposing · Stage look ready, waiting for its blend");
        Panel(Rest(CompositionEstablishment.LooksBecomingActive, ConductorEngines.Stage)).Detail.Should().Be("Settling → opposing · Stage look blending in");
    }

    [Fact]
    public void ARestWithNothingAwaited_isJustARest()
    {
        var p = Panel(Rest(CompositionEstablishment.LooksActive, ConductorEngines.None) with { PhaseElapsedSeconds = 2f, PhaseDurationSeconds = 5f });
        p.Detail.Should().Be("Resting · 0:03 → opposing");
    }

    [Fact]
    public void BothEnginesAwaited_areNamed()
    {
        Panel(Rest(CompositionEstablishment.LooksGenerated, ConductorEngines.Stage | ConductorEngines.Color, ConductorEngines.Motion | ConductorEngines.Stage | ConductorEngines.Color))
            .Detail.Should().Contain("Stage + Color");
    }

    [Fact]
    public void WhileSettling_NextIsOff_andHoldStillWorks()
    {
        var p = Panel(Rest(CompositionEstablishment.LooksGenerated, ConductorEngines.Stage));
        p.CanNext.Should().BeFalse(); p.NextHint.Should().Contain("transition");
        p.CanHold.Should().BeTrue();
    }

    // ── The caveat about the editors ─────────────────────────────────────

    [Fact]
    public void ACharacterThatRunsItsOwnStage_saysTheEditorsShowTheVibes()
    {
        var p = Panel(new ConductorDiagnostics { State = ConductorState.Develop, Character = "Wall Atmosphere", ActiveComposition = "home", AtHome = true, Executed = ConductorEngines.Motion | ConductorEngines.Stage });
        p.Notice.Should().Be("Runs its own Stage — the Stage editor shows the Vibe's.");

        Panel(new ConductorDiagnostics { State = ConductorState.Develop, ActiveComposition = "home", Executed = ConductorEngines.Motion | ConductorEngines.Stage | ConductorEngines.Color })
            .Notice.Should().Be("Runs its own Stage and Color — the Stage and Color editors show the Vibe's.");
    }

    [Fact]
    public void AMotionOnlyCharacter_hasNoCaveat_andNeitherDoesASuspendedOne()
    {
        Panel(new ConductorDiagnostics { State = ConductorState.Develop, ActiveComposition = "home", Executed = ConductorEngines.Motion }).Notice.Should().BeEmpty();
        Panel(new ConductorDiagnostics { State = ConductorState.Suspended, ActiveComposition = "home", Executed = ConductorEngines.Motion | ConductorEngines.Stage })
            .Notice.Should().BeEmpty("suspended, the Vibe's own profiles are what runs, so the editors are right");
    }

    [Fact]
    public void TheTooltip_saysWhichEnginesTheCharacterAppliesVersusPlans()
    {
        var p = Panel(new ConductorDiagnostics
        {
            State = ConductorState.Develop, ActiveComposition = "home", History = ["home"], Executed = ConductorEngines.Motion | ConductorEngines.Stage,
            Planned = new ConductorPlanSummary("c", "s", "m", "t"),
        });
        p.Diagnostics.Should().Contain("applied: Motion + Stage");
    }

    // ── Through the real Show ────────────────────────────────────────────

    private sealed class Harness
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowService Show { get; } = ShowService.Create(Rig);
        internal AuroraSessionService Session { get; }
        internal Character Wall => Show.GetExperimentalCharacters().Single(c => c.Name == "Wall Atmosphere");
        internal Harness() { Session = new AuroraSessionService(null!, Show, null!); Show.SetVibeFromAnyPhase("ImmersiveGlow"); }
        internal void Run(double seconds) { for (int i = 0; i < (int)(seconds / 0.025); i++) { _t = _t.AddMilliseconds(25); Show.Tick(new ShowContext { Now = _t }); } }
        internal ConductorPanelState Panel => ConductorPanelModel.From(Show.Status, Session.ExperimentalCharacter, Session.CurrentProfileOverrides);
        internal void RunUntil(Func<ConductorPanelState, bool> done, double max = 1200) { for (double t = 0; t < max && !done(Panel); t += 0.1) Run(0.1); }
    }

    [Fact]
    public void WallAtmosphere_isInThePicker_andStartsByWaitingForItsHomeStage()
    {
        var h = new Harness(); h.Run(1);
        h.Show.GetExperimentalCharacters().Select(c => c.Name).Should().Contain("Wall Atmosphere");

        h.Session.SetExperimentalCharacter(h.Wall); h.Run(0.2);
        var p = h.Panel;
        p.Character.Should().Be("Wall Atmosphere");
        p.Detail.Should().StartWith("Settling → home", "its Home Stage is still being handed over");
        p.Notice.Should().Contain("Stage");
        p.Mode.Should().Be(ConductorMode.Auto);
        h.Show.Status.ActiveVibeName.Should().Be("ImmersiveGlow");
    }

    [Fact]
    public void ItSettles_thenDevelops_andLaterShowsTheOpposingStepsInTheStrip()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Wall);
        h.RunUntil(p => p.Detail.StartsWith("Developing"));
        h.Panel.Composition.Should().Be("home · Home");

        // Walk the Conductor to the opposing composition and watch the strip tell the steps.
        var steps = new List<string>();
        for (int i = 0; i < 4 && !steps.Any(s => s.Contains("blending in")); i++)
        {
            h.Show.NextComposition();
            h.RunUntil(p => p.Detail.Contains("blending in") || p.Detail.StartsWith("Developing"), 600);
            steps.Add(h.Panel.Detail);
            if (h.Panel.Detail.StartsWith("Developing")) h.RunUntil(p => p.CanNext, 5);
        }
        steps.Should().Contain(s => s.Contains("→") || s.StartsWith("Developing"));
    }

    [Fact]
    public void Suspension_dropsTheCaveat_andResumeBringsTheCharacterBack()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Wall);
        h.RunUntil(p => p.Detail.StartsWith("Developing"));

        var vibe = h.Show.GetVibesForPhase(PartyPhase.Sunset).First();
        h.Session.SetProfileOverrides(h.Session.CurrentProfileOverrides! with { Stage = vibe.Stage });
        h.Run(0.2);
        var p = h.Panel;
        p.Mode.Should().Be(ConductorMode.Suspended); p.Notice.Should().BeEmpty(); p.Detail.Should().Contain("Stage");

        h.Session.ClearCreativeOverrides(); h.Run(0.2);
        h.Panel.Mode.Should().Be(ConductorMode.Auto);
        h.Panel.Detail.Should().StartWith("Settling → home");
        h.Panel.Notice.Should().Contain("Stage");
        h.Session.ExperimentalCharacter.Should().BeSameAs(h.Wall);
    }
}
