namespace Aurora.Show;

/// <summary>
/// A Vibe's creative identity: the compositions it may develop through, and how it prefers to move between them. Absent
/// (<c>null</c>) on every catalogue Vibe — a Vibe without a Character behaves exactly as it always has.
/// </summary>
/// <remarks>
/// <para>
/// A Character is data, validated once when its Vibe is activated (<c>CharacterValidator</c>), never on a tick. It names profiles from
/// the existing libraries and carries no profile of its own. It has <b>no Effects member, by type</b>: the Conductor that reads it cannot
/// author UV, strobe, haze, blackout or a laser, because there is nowhere in this model to say so.
/// </para>
/// <para>
/// Only Motion composition changes execute today (S4a). Color, Stage and Transition members are modelled, validated and resolved but
/// deliberately inert until a later milestone enables them.
/// </para>
/// </remarks>
public sealed record Character
{
    public string Name        { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>
    /// Where the Vibe starts, returns to and rests. A null profile here means the Vibe's own. It takes part in selection like any
    /// other composition (its <see cref="Composition.Weight"/> and <see cref="Preferences"/> pull apply), and it is the baseline that
    /// Stage and Transition variants are validated against.
    /// </summary>
    public Composition Home { get; init; } = new();

    /// <summary>The other compositions the Conductor may develop into. Home is not repeated here.</summary>
    public IReadOnlyList<Composition> Compositions { get; init; } = [];

    public ConductorPreferences Preferences { get; init; } = new();

    /// <summary>
    /// Which engines this Character's compositions actually change. Motion is always executed. Add Stage and/or Color for compositions that change
    /// them: those changes then become effective only when the engine's next look is generated and blended in, and a composition's gesture waits for
    /// them (see <see cref="CompositionEstablishment"/>). Transition cannot be executed. Default: Motion only.
    /// </summary>
    public ConductorEngines Executes { get; init; } = ConductorEngines.Motion;
}

/// <summary>One compatible creative expression within a Character.</summary>
/// <remarks>
/// A null profile inherits: first the Character's Home composition, then the Vibe's own binding. There is deliberately no Effects
/// member (see <see cref="Character"/>).
/// </remarks>
public sealed record Composition
{
    /// <summary>Unique within the Character, Home included. The stable key that successors, history and diagnostics use.</summary>
    public string Id          { get; init; } = "";
    public string Description { get; init; } = "";

    public ColorProfile?      Color      { get; init; }
    public StageProfile?      Stage      { get; init; }
    public MotionProfile?     Motion     { get; init; }
    public TransitionProfile? Transition { get; init; }

    /// <summary>How long the composition develops at full presence before the Conductor moves on; one value is drawn in this range each time it is entered.</summary>
    public DwellRange Dwell { get; init; } = new();

    /// <summary>Relative likelihood of being chosen. 0 means never chosen by weight; it must be finite and not negative.</summary>
    public float Weight { get; init; } = 1f;

    /// <summary>
    /// The compositions that may follow this one, by <see cref="Id"/> (Home included). Null means any. Naming only itself is
    /// allowed and means "stay"; an empty list would strand the Conductor and is rejected.
    /// </summary>
    public IReadOnlyList<string>? Successors { get; init; }

    /// <summary>Seconds this composition's gesture takes to fade in (presence 0 → 1) once it has been swapped in.</summary>
    public float EntrySeconds { get; init; } = 4f;

    /// <summary>Seconds this composition's gesture takes to fade out (presence 1 → 0) before the next one is swapped in.</summary>
    public float ExitSeconds { get; init; } = 4f;
}

/// <summary>An inclusive range of seconds.</summary>
public sealed record DwellRange
{
    public float MinSeconds { get; init; } = 30f;
    public float MaxSeconds { get; init; } = 90f;
}

/// <summary>Where a composition's development may end, relative to the music.</summary>
public enum MusicAlignment
{
    /// <summary>Exit as soon as the dwell is over.</summary>
    None,
    /// <summary>Exit on the next bar boundary of the Conductor's own clock, if one is detected.</summary>
    Bar,
    /// <summary>Exit on the next four-bar boundary. A count of bars from the beat tracker — not a detected musical section.</summary>
    FourBars,
}

/// <summary>How a Character prefers to move between its compositions. All draws happen at selection, never per tick.</summary>
public sealed record ConductorPreferences
{
    /// <summary>Seconds of neutral (presence 0) between one gesture leaving and the next arriving; one value drawn per selection.</summary>
    public float RestMinSeconds { get; init; } = 2f;
    public float RestMaxSeconds { get; init; } = 8f;

    /// <summary>Extra weight given to Home: its weight is multiplied by <c>1 + HomeWeightBoost</c>. 0 = none.</summary>
    public float HomeWeightBoost { get; init; } = 0.5f;

    /// <summary>After this many consecutive compositions away from Home, the next selection is Home (if its predecessor allows it). 0 = never forced.</summary>
    public int MaxAwayCompositions { get; init; } = 3;

    /// <summary>How many recent selections count against a composition's weight. 0 = no memory.</summary>
    public int HistoryDepth { get; init; } = 3;

    /// <summary>Each appearance in the recent history multiplies a composition's weight by <c>1 − RecencyPenalty</c>. 0..1.</summary>
    public float RecencyPenalty { get; init; } = 0.6f;

    public MusicAlignment Alignment { get; init; } = MusicAlignment.None;

    /// <summary>With an <see cref="Alignment"/>, the longest the Conductor waits for a boundary before leaving anyway — so no beat lock never means no movement.</summary>
    public float AlignmentGraceSeconds { get; init; } = 10f;

    /// <summary>
    /// For a Character that executes Color or Stage: how long a composition's gesture will wait, after its rest, for the engine's look to become active
    /// before the Conductor asks the Show for one look change (once per composition). It is a last resort, not a schedule.
    /// </summary>
    public float LookWaitSeconds { get; init; } = 240f;

    /// <summary>
    /// How far away a layer's next ordinary blend may be before the Conductor stops waiting for it. When a composition's Color or Stage look has been
    /// generated and the layer's own estimate of its next blend is <i>longer</i> than this, the Conductor asks for one controlled look transition on that
    /// layer (once per composition, only when the layer is idle); otherwise it waits for the natural one. An unknown estimate waits, bounded by
    /// <see cref="LookWaitSeconds"/>. Set it to 3600 to wait for natural blends only.
    /// </summary>
    public float NaturalWaitSeconds { get; init; } = 30f;
}
