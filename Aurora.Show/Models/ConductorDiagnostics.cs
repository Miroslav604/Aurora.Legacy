namespace Aurora.Show;

/// <summary>The Conductor's place in its lifecycle: Develop → Exit → Rest → Enter → Develop. Home is a composition, not a state.</summary>
public enum ConductorState
{
    /// <summary>The current composition is fully present (including the initial Home) and its dwell is running or awaiting a boundary.</summary>
    Develop,
    /// <summary>The outgoing gesture is fading to presence 0; the next composition has been selected and is pending.</summary>
    Exit,
    /// <summary>Presence is 0 and the next composition's profiles are already in force, unseen.</summary>
    Rest,
    /// <summary>The gesture is fading in.</summary>
    Enter,
    /// <summary>An operator override of Color, Stage, Motion or Transition is active; the Conductor yields completely.</summary>
    Suspended,
    /// <summary>The Character failed validation at activation; the Vibe runs as if it had none.</summary>
    Invalid,
    /// <summary>The Conductor threw; the Vibe runs as if it had no Character until the next Vibe or Phase change.</summary>
    Faulted,
}

public enum SelectionReason
{
    None,
    /// <summary>The Vibe was just activated (or the Conductor resumed): Home.</summary>
    Initial,
    /// <summary>A weighted draw among the permitted candidates.</summary>
    Weighted,
    /// <summary>Home was forced after too many compositions away.</summary>
    HomeReturn,
    /// <summary>Exactly one composition could follow.</summary>
    OnlyOption,
    /// <summary>Every weight had been penalised to zero; drew among the candidates with a positive authored weight.</summary>
    UniformFallback,
}

/// <summary>Which engines the Conductor currently executes. Only Motion is on in S4a; the others are modelled but inert.</summary>
[Flags]
public enum ConductorEngines
{
    None       = 0,
    Color      = 1,
    Stage      = 2,
    Motion     = 4,
    Transition = 8,
}

/// <summary>
/// How far the composition being brought in has got. The engines activate differently, so these are distinct steps, not one moment:
/// Motion changes at once (at presence 0), while Color and Stage change only when their next look is generated and blended in.
/// </summary>
public enum CompositionEstablishment
{
    /// <summary>The composition has been chosen; the outgoing gesture is fading out.</summary>
    Selected,
    /// <summary>Its profiles are planned and put in force, but the engines it changes have not yet generated a look from them.</summary>
    Planned,
    /// <summary>Those engines have generated the next look from the planned profile; it is waiting for their next blend.</summary>
    LooksGenerated,
    /// <summary>A blend toward that look is under way.</summary>
    LooksBecomingActive,
    /// <summary>The looks are on stage (or none were needed); the gesture may enter once the rest is over.</summary>
    LooksActive,
    /// <summary>The gesture is fading in.</summary>
    MotionEntering,
    /// <summary>Everything is in place and developing.</summary>
    Established,
}

/// <summary>The names of the Color and Stage profiles the looks currently on stage were generated from (null before the first look).</summary>
public sealed record ConductorLooksOnStage(string? Color, string? Stage);

/// <summary>The profile names a composition resolves to across all four engines (planned), whichever of them are executed.</summary>
public sealed record ConductorPlanSummary(string Color, string Stage, string Motion, string Transition);

/// <summary>
/// An immutable, read-only snapshot of the Conductor for <see cref="ShowStatus"/>. Built from existing references and numbers: no
/// formatting and no per-tick text.
/// </summary>
public sealed record ConductorDiagnostics
{
    public ConductorState State { get; init; }

    /// <summary>The <see cref="Aurora.Show.Character.Name"/> being developed (or that failed, for Invalid and Faulted).</summary>
    public string? Character { get; init; }

    /// <summary>The composition in force (null when unavailable). During Exit this is still the outgoing one.</summary>
    public string? ActiveComposition { get; init; }
    /// <summary>Selected but not yet swapped in: set during Exit, null otherwise.</summary>
    public string? PendingComposition { get; init; }
    public string? PreviousComposition { get; init; }
    public bool    AtHome { get; init; }

    /// <summary>The MotionCue presence currently being supplied, 0..1.</summary>
    public float Presence { get; init; } = 1f;

    /// <summary>Seconds the current composition has developed, and how many remain of its dwell (0 outside Develop or while awaiting a boundary).</summary>
    public float ElapsedDwellSeconds   { get; init; }
    public float RemainingDwellSeconds { get; init; }
    /// <summary>Progress through the current Exit, Rest or Enter phase, in seconds.</summary>
    public float PhaseElapsedSeconds   { get; init; }
    public float PhaseDurationSeconds  { get; init; }
    /// <summary>True when the dwell is over and the Conductor is waiting for a musical boundary (or its grace period).</summary>
    public bool AwaitingBoundary { get; init; }

    public bool Held { get; init; }

    /// <summary>Recent compositions, oldest first, ending with the current one. Reused between ticks; never mutated.</summary>
    public IReadOnlyList<string> History { get; init; } = [];

    public SelectionReason LastReason { get; init; }
    /// <summary>True when the last selection was an operator Next rather than the Conductor's own.</summary>
    public bool LastByOperator { get; init; }

    public ConductorEngines Executed { get; init; }
    /// <summary>What the active composition resolves to on every engine; only <see cref="Executed"/> ones are applied.</summary>
    public ConductorPlanSummary? Planned { get; init; }

    /// <summary>Where the composition being brought in has got (see <see cref="CompositionEstablishment"/>). Meaningful in Exit, Rest, Enter and Develop.</summary>
    public CompositionEstablishment Establishment { get; init; }

    /// <summary>The executed engines (Color, Stage) whose planned look is not yet the one on stage: what the gesture is waiting for. None when nothing is awaited.</summary>
    public ConductorEngines AwaitingLooks { get; init; }

    /// <summary>Seconds the gesture has waited, after its rest, for those looks.</summary>
    public float LookWaitSeconds { get; init; }

    /// <summary>How many times the Conductor has had to ask the Show for a look change because one did not arrive in time.</summary>
    public int LookInterventions { get; init; }

    /// <summary>True once the Conductor has asked for a controlled look transition for the composition being brought in (its natural blend was too far away).</summary>
    public bool LookRequested { get; init; }

    /// <summary>How long the awaited layers estimate it is until their next ordinary blend starts; null when unknown or nothing is awaited.</summary>
    public float? LookEstimateSeconds { get; init; }

    /// <summary>The profiles behind the Color and Stage looks on stage right now — what is <i>effective</i>, as opposed to <see cref="Planned"/>, which is what the active composition wants.</summary>
    public ConductorLooksOnStage? OnStage { get; init; }

    /// <summary>For <see cref="ConductorState.Invalid"/> and <see cref="ConductorState.Faulted"/>: why.</summary>
    public string? Message { get; init; }
}
