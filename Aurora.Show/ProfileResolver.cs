namespace Aurora.Show;

/// <summary>
/// Which profile is in force for each of the five engines. Precedence, highest first: the operator's override, then the Conductor's
/// current composition, then the active Vibe's own binding. It is the one place that rule is written; <see cref="ShowDirector"/> asks it
/// instead of reaching for <c>_vibe.X</c> or an override field.
/// </summary>
/// <remarks>
/// It holds the active Vibe, the overrides and the Conductor's current selection but decides nothing else: forced blends, linkage,
/// clocks, look generation and the Conductor's own lifecycle stay elsewhere. Effects have no Conductor term, by design. Not the UI's
/// resolution — <c>AuroraSessionService.Resolve</c> expresses what the operator intends, not what the show is doing, and is deliberately
/// separate (it ignores the Conductor).
/// </remarks>
internal sealed class ProfileResolver
{
    internal ProfileResolver(VibeDefinition vibe) => Vibe = vibe;

    /// <summary>The active Vibe — what every engine runs when nothing is overridden.</summary>
    internal VibeDefinition Vibe { get; set; }

    /// <summary>The overrides now in force; an empty set when none is.</summary>
    internal ProfileOverrides Overrides { get; private set; } = new();

    /// <summary>What the Conductor currently puts in force; null when there is none, it is suspended, or the Vibe has no Character. Only the engines it executes are non-null.</summary>
    internal ConductorSelection? Conductor { get; set; }

    internal void SetOverrides(ProfileOverrides overrides) => Overrides = overrides;

    /// <summary>Clears the five engine overrides. The experimental Character selection is not a tuning and stays (see <see cref="ProfileOverrides.Character"/>).</summary>
    internal void ClearOverrides() => Overrides = new() { Character = Overrides.Character };

    /// <summary>The Character the Conductor develops: the operator's experimental selection, else the Vibe's own (null for every catalogue Vibe).</summary>
    internal Character? Character => Overrides.Character ?? Vibe.Character;

    /// <summary>True when the operator has taken over any engine a composition can change. Effects overrides do not count: the Conductor never touches Effects.</summary>
    internal bool HasCreativeOverride =>
        Overrides.Color is not null || Overrides.Stage is not null || Overrides.Motion is not null || Overrides.Transition is not null;

    internal ColorProfile      Color      => Overrides.Color      ?? Conductor?.Color      ?? Vibe.Color;
    internal StageProfile      Stage      => Overrides.Stage      ?? Conductor?.Stage      ?? Vibe.Stage;
    internal MotionProfile     Motion     => Overrides.Motion     ?? Conductor?.Motion     ?? Vibe.Motion;
    internal TransitionProfile Transition => Overrides.Transition ?? Conductor?.Transition ?? Vibe.Transition;
    internal EffectsProfile    Effects    => Overrides.Effects    ?? Vibe.Effects;

    /// <summary>The profiles the active Vibe binds, ignoring overrides and the Conductor.</summary>
    internal VibeProfiles VibeBound => new()
    {
        Color      = Vibe.Color,
        Stage      = Vibe.Stage,
        Motion     = Vibe.Motion,
        Transition = Vibe.Transition,
        Effects    = Vibe.Effects,
    };
}
