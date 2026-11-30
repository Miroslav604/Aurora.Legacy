namespace Aurora.Show;

public sealed record ShowStatus
{
    public PartyPhase                    ActivePhase        { get; init; }
    /// <summary>
    /// The active vibe's <see cref="VibeDefinition.Name"/> — the stable code key, not the display
    /// label. Consumers identify a vibe by this and look up its label themselves; a status carrying
    /// the label instead forces every reader to reverse-match on a string that is free to change.
    /// </summary>
    public string                        ActiveVibeName     { get; init; } = "";
    public bool                          IsTransitioning    { get; init; }
    public float                         TransitionProgress { get; init; }

    /// <summary>Each layer's own blend progress (M10); both equal <see cref="TransitionProgress"/> while Stage is linked to Color.</summary>
    public float                         ColorTransitionProgress { get; init; }
    public float                         StageTransitionProgress { get; init; }

    /// <summary>
    /// True while a forced blend — a Vibe or Phase change, Next, a tuned Color/Stage profile, a change of linkage —
    /// is still running on either layer. False for an ordinary cadence-driven blend.
    /// </summary>
    public bool                          HandoverActive          { get; init; }

    /// <summary>True while Spider arms are held in place for a handover (they are released once every forced blend has settled).</summary>
    public bool                          SpiderArmsHeld          { get; init; }
    public IReadOnlySet<LiveEffectType>  ActiveEffects      { get; init; } = new HashSet<LiveEffectType>();
    public BpmResponseMode               BpmMode            { get; init; }

    /// <summary>
    /// The estimated combined brightness of the last tick's output before the room budget scaled it, as a
    /// fraction of the whole rig at full white. Zero while the budget is off.
    /// </summary>
    public float                         RoomBrightness     { get; init; }

    /// <summary>The factor the room budget applied to the last tick's output; 1 means nothing was reduced.</summary>
    public float                         BudgetScale        { get; init; } = 1f;

    /// <summary>What the path wave gave each of its nodes on the last tick; null while no path choreography is playing. Studio's path strip reads this.</summary>
    public PathDiagnostics?              Path               { get; init; }

    /// <summary>True when the most recent tick threw and produced an all-dark intent.</summary>
    public bool                          IsFaulted          { get; init; }
    /// <summary>
    /// Ticks that have failed since startup. Stays non-zero after recovery so a single
    /// 33 ms failure is still visible to the operator.
    /// </summary>
    public int                           FaultCount         { get; init; }
    /// <summary>Message from the most recent tick failure; retained after recovery. Null = never failed.</summary>
    public string?                       FaultMessage       { get; init; }

    /// <summary>
    /// The operator's current haze selection, as an <see cref="AtmosphereProfile.Id"/>.
    /// </summary>
    /// <remarks>
    /// Reports what Aurora commanded, never what the machine did. The DMX link is output-only and
    /// the fazer has no feedback path of any kind — not fluid level, not pump state, not temperature
    /// (<c>Specs.Reference/Fixtures/Antari-Z-350-Extraction.md</c>, §10) — so this must never be presented as
    /// a measured or confirmed state. An empty tank reports exactly the same value as a full one.
    /// </remarks>
    public string                        AtmosphereProfileId { get; init; } = "";

    /// <summary>
    /// The operator's current UV target, by <see cref="Aurora.Show.UvProfile.Name"/> — null when UV
    /// is off (or fading toward off). Mirrors <see cref="AtmosphereProfileId"/>'s role for Haze: both
    /// Live and Studio read this back to paint their toggle and re-sync their picker, rather than
    /// trusting their own last click — the two surfaces drive the same held target.
    /// </summary>
    public string?                       UvProfileName       { get; init; }

    /// <summary>
    /// The show's current clock rate — 0 = paused, 1 = real-time, 10/50 = accelerated. Session-wide
    /// (<see cref="Aurora.UI.Services.AuroraSessionService.SetTimeScale"/> forwards to one shared
    /// <c>ShowDirector</c>), so every page's own Pause/speed control must read this back on
    /// activation rather than trusting its own last-known state — otherwise pausing from one page
    /// leaves every other page's footer showing 1x/running while the engine is actually frozen.
    /// </summary>
    public float                         TimeScale           { get; init; } = 1f;

    /// <summary>The Conductor's read-only state; null for a Vibe with no Character.</summary>
    public ConductorDiagnostics?         Conductor           { get; init; }
}

public enum BpmResponseMode
{
    Timer,
    BeatDriven,
    EnergyDriven,
    Quiet,
}
