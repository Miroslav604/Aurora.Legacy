using Aurora.Show;
using Aurora.UI.Controls.Session;
using Aurora.UI.Services;

namespace Aurora.UI.Tests;

/// <summary>
/// S5b — how Studio's Conductor strip tells the story of a composition that changes a look: waiting for the layer's own blend (with the estimate), a controlled
/// transition requested, the looks on stage against the planned ones, and the caveat when Color and Stage both belong to the Character.
/// </summary>
public sealed class CurtainAtmosphereStudioTests
{
    private static readonly RigDefinition Rig = RigDefinition.CreateDefaultRig();
    private const ConductorEngines Both = ConductorEngines.Motion | ConductorEngines.Stage | ConductorEngines.Color;

    private static ConductorDiagnostics Rest(CompositionEstablishment e, ConductorEngines awaiting, float? estimate = null, bool requested = false) => new()
    {
        State = ConductorState.Rest, Character = "Curtain Atmosphere", ActiveComposition = "breath", Presence = 0f, PhaseElapsedSeconds = 5f, PhaseDurationSeconds = 5f,
        Establishment = e, AwaitingLooks = awaiting, LookEstimateSeconds = estimate, LookRequested = requested, Executed = Both,
        Planned = new ConductorPlanSummary("SlowAnalogous", "CurtainAtmosphere.Opposing", "CurtainAtmosphere.Breathe", "Meander"),
        OnStage = new ConductorLooksOnStage("SlowAnalogous", "CurtainAtmosphere.Home"),
    };

    private static ConductorPanelState Panel(ConductorDiagnostics d) => ConductorPanelModel.From(new ShowStatus { Conductor = d }, null, null);

    [Fact]
    public void ADistantNaturalBlend_isToldWithItsEstimate()
    {
        Panel(Rest(CompositionEstablishment.Planned, ConductorEngines.Stage, estimate: 85f)).Detail
            .Should().Be("Settling → breath · waiting for the next Stage look (~1:25)");
    }

    [Fact]
    public void AControlledTransition_isToldAsRequested()
    {
        var p = Panel(Rest(CompositionEstablishment.LooksGenerated, ConductorEngines.Stage, estimate: 85f, requested: true));
        p.Detail.Should().Contain("Stage look ready").And.Contain("Stage look change requested");
        Panel(Rest(CompositionEstablishment.LooksBecomingActive, ConductorEngines.Stage, requested: true)).Detail.Should().Be("Settling → breath · Stage look blending in");
    }

    [Fact]
    public void TheTooltip_setsTheLooksOnStageAgainstThePlan_andSaysWhatIsAwaited()
    {
        var p = Panel(Rest(CompositionEstablishment.Planned, ConductorEngines.Stage, estimate: 85f) with { History = ["home", "breath"] });
        p.Diagnostics.Should().Contain("On stage now: Color SlowAnalogous / Stage CurtainAtmosphere.Home");
        p.Diagnostics.Should().Contain("Plan: SlowAnalogous / CurtainAtmosphere.Opposing / CurtainAtmosphere.Breathe / Meander");
        p.Diagnostics.Should().Contain("Waiting for: Stage (natural blend in ~1:25)");
        p.Diagnostics.Should().Contain("applied: Motion + Stage + Color");
    }

    [Fact]
    public void ACharacterThatOwnsColorAndStage_saysTheEditorsShowTheVibes()
    {
        Panel(new ConductorDiagnostics { State = ConductorState.Develop, ActiveComposition = "home", Executed = Both })
            .Notice.Should().Be("Runs its own Stage and Color — the Stage and Color editors show the Vibe's.");
    }

    // ── Through the real Show ────────────────────────────────────────────

    private sealed class Harness
    {
        private DateTimeOffset _t = new(2026, 11, 5, 20, 0, 0, TimeSpan.Zero);
        internal ShowService Show { get; } = ShowService.Create(Rig);
        internal AuroraSessionService Session { get; }
        internal Character Curtain => Show.GetExperimentalCharacters().Single(c => c.Name == "Curtain Atmosphere");
        internal Harness() { Session = new AuroraSessionService(null!, Show, null!); Show.SetVibeFromAnyPhase("ImmersiveGlow"); }
        internal void Run(double seconds) { for (int i = 0; i < (int)(seconds / 0.025); i++) { _t = _t.AddMilliseconds(25); Show.Tick(new ShowContext { Now = _t }); } }
        internal ConductorPanelState Panel => ConductorPanelModel.From(Show.Status, Session.ExperimentalCharacter, Session.CurrentProfileOverrides);
        internal void RunUntil(Func<ConductorPanelState, bool> done, double max = 1500) { for (double t = 0; t < max && !done(Panel); t += 0.1) Run(0.1); }
    }

    [Fact]
    public void CurtainAtmosphere_isInThePicker_leavesPhaseAndVibeAlone_andSettlesBeforeItDevelops()
    {
        var h = new Harness(); h.Run(1);
        h.Show.GetExperimentalCharacters().Select(c => c.Name).Should().Contain("Curtain Atmosphere");

        h.Session.SetExperimentalCharacter(h.Curtain); h.Run(0.2);
        h.Panel.Detail.Should().StartWith("Settling → home");
        h.Panel.Notice.Should().Contain("Stage and Color");
        h.Show.Status.ActiveVibeName.Should().Be("ImmersiveGlow");

        h.RunUntil(p => p.Detail.StartsWith("Developing"));
        h.Panel.Composition.Should().Be("home · Home");
    }

    [Fact]
    public void WhileACompositionSettles_NextIsOff_andTheStripNamesTheStep()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Curtain);
        h.RunUntil(p => p.Detail.StartsWith("Developing"));

        bool sawSettling = false;
        for (int i = 0; i < 6 && !sawSettling; i++)
        {
            h.RunUntil(p => p.CanNext, 600);
            h.Show.NextComposition();
            h.RunUntil(p => p.Detail.StartsWith("Settling") || p.Detail.StartsWith("Developing"), 300);
            if (h.Panel.Detail.StartsWith("Settling"))
            {
                sawSettling = true;
                h.Panel.CanNext.Should().BeFalse(); h.Panel.NextHint.Should().Contain("transition");
                h.Panel.Detail.Should().MatchRegex("Settling → \\w+ · ");
            }
        }
        sawSettling.Should().BeTrue("a Color- or Stage-changing composition was reached and settled visibly");
    }

    [Fact]
    public void Suspension_andResume_workForTheTwoLookCharacter()
    {
        var h = new Harness();
        h.Session.SetExperimentalCharacter(h.Curtain);
        h.RunUntil(p => p.Detail.StartsWith("Developing"));
        var vibe = h.Show.GetVibesForPhase(PartyPhase.Sunset).First();

        h.Session.SetProfileOverrides(h.Session.CurrentProfileOverrides! with { Color = vibe.Color }); h.Run(0.2);
        h.Panel.Mode.Should().Be(ConductorMode.Suspended); h.Panel.Notice.Should().BeEmpty();

        h.Session.ClearCreativeOverrides(); h.Run(0.2);
        h.Panel.Mode.Should().Be(ConductorMode.Auto); h.Panel.Detail.Should().StartWith("Settling → home");
        h.Session.ExperimentalCharacter.Should().BeSameAs(h.Curtain);
    }
}
