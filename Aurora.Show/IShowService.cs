namespace Aurora.Show;

/// <summary>
/// Runtime show service. Produces <see cref="RigIntent"/> each tick and responds to
/// operator inputs between ticks. Called exclusively on the UI thread.
/// </summary>
public interface IShowService
{
    /// <summary>
    /// Advance the show by one tick (~30 Hz). Runs all five engines and returns a complete
    /// <see cref="RigIntent"/>. Never throws — returns an all-dark intent on internal failure.
    /// </summary>
    RigIntent Tick(ShowContext context);

    /// <summary>Change the active <see cref="PartyPhase"/>. Triggers vibe reset and profile re-resolution.</summary>
    void SetPhase(PartyPhase phase);

    /// <summary>
    /// Select a vibe by its <c>Name</c> — PascalCase, e.g. <c>"ColorSweep"</c> — or by its stable Guid
    /// string. Initiates a look transition. An unknown id is ignored and leaves the show as it is.
    /// </summary>
    void SetVibe(string vibeId);

    /// <summary>
    /// Activates a vibe by name or ID, searching across all phases. If the vibe is in a different
    /// phase than the currently active one, both phase and vibe are switched atomically with an
    /// immediate blend. Use this when the operator explicitly selects a vibe while browsing phases
    /// in the UI without activating them until a vibe tile is clicked.
    /// </summary>
    void SetVibeFromAnyPhase(string vibeId);

    /// <summary>Trigger a live effect overlay. Forwarded to EffectsEngine.</summary>
    void TriggerEffect(LiveEffectRequest request);

    /// <summary>
    /// Force an immediate look transition. If already transitioning, snaps the current blend
    /// to completion and starts a new one.
    /// </summary>
    void ForceNextLook();

    /// <summary>
    /// Freezes (or releases) the active Vibe's current composition. A transition already under way completes first; the hold then takes
    /// effect. Returns false when the Vibe has no running Conductor. Does not stop <see cref="NextComposition"/>.
    /// </summary>
    bool HoldComposition(bool hold);

    /// <summary>
    /// Moves the active Vibe to its next composition now. Returns false when there is no running Conductor, it is suspended by an
    /// operator override, or a transition is already in flight. Never changes the Phase or the Vibe.
    /// </summary>
    bool NextComposition();

    /// <summary>
    /// Select the operator's haze level by <see cref="AtmosphereProfile.Id"/>. Held by
    /// <see cref="EffectsEngine"/> and restated as an <see cref="AtmosphereIntent"/> on the
    /// Atmosphere fixture on every subsequent tick until changed. An unknown id is ignored and
    /// leaves the selection standing.
    /// </summary>
    /// <remarks>
    /// No engine decides this and no engine but <see cref="EffectsEngine"/> may write it — there is
    /// no atmosphere engine, holding the value is a storage role, not a computation. The selection
    /// survives <see cref="SetPhase"/> / <see cref="SetVibe"/> for the same reason profile overrides
    /// do: it reflects the room, not the music. It starts no transition and is never blended.
    /// See <c>Specs.Reference/03-Show.md</c>, "Atmosphere".
    /// </remarks>
    void SetAtmosphereProfile(string id);

    /// <summary>
    /// Studio's tuning path — pushes an arbitrary, possibly not-yet-catalogued Pump/Fan pair live,
    /// unlike <see cref="SetAtmosphereProfile"/>, which only ever accepts an id already in the
    /// catalog. Lets the operator drag Studio's sliders and watch the room before deciding a number
    /// is right — the workflow <c>BACKLOG.md</c>'s "Commission the hazer" needs. Still only ever
    /// reachable by a person editing a slider, never by an engine or a beat.
    /// </summary>
    void PreviewAtmosphereProfile(AtmosphereProfile profile);

    /// <summary>Returns all authored atmosphere profiles from the catalog, in ladder order.</summary>
    IReadOnlyList<AtmosphereProfile> GetAtmosphereProfiles();

    /// <summary>
    /// Sets UV's held target directly — the operator's selection, not a momentary trigger, which is
    /// why <see cref="LiveEffectType"/> no longer has a UV member. Null turns UV off. Both Live's
    /// picker-plus-toggle and Studio's preview button call this; the engine fades toward whatever is
    /// set here rather than snapping (<see cref="EffectsEngine.SetUvTarget"/>), so picking a different
    /// profile while already on retargets the fade in place instead of flashing dark.
    /// </summary>
    void SetUvProfile(UvProfile? profile);

    /// <summary>Returns all phases in display order, each with its full Vibe list and metadata.</summary>
    IReadOnlyList<PhaseDefinition> GetPhases();

    /// <summary>Returns all <see cref="VibeDefinition"/> values valid for the given phase, in display order.</summary>
    IReadOnlyList<VibeDefinition> GetVibesForPhase(PartyPhase phase);

    /// <summary>
    /// The phase's grid in display order: designed Vibes and, where the phase shows them, inert draft slots. For drawing only — only a
    /// <see cref="PhaseSlot.Vibe"/> can be activated.
    /// </summary>
    IReadOnlyList<PhaseSlot> GetSlotsForPhase(PartyPhase phase);

    /// <summary>
    /// Supplies session-owned profile overrides from Studio page. For each engine, a non-null
    /// value replaces the Vibe-resolved profile until cleared. Null per-engine = use Vibe default.
    /// Overrides survive <see cref="SetPhase"/> / <see cref="SetVibe"/> — only <see cref="ClearProfileOverrides"/>
    /// or app restart removes them.
    /// </summary>
    void SetProfileOverrides(ProfileOverrides overrides);

    /// <summary>
    /// Clears the five engine overrides: all engines revert to Vibe-resolved profiles on the next tick, and a Conductor that was suspended by them
    /// resumes from Home. A <see cref="ProfileOverrides.Character"/> selection is <b>kept</b> — it is chosen (and cleared) by setting it, like Phase and Vibe.
    /// </summary>
    void ClearProfileOverrides();

    /// <summary>
    /// The experimental Characters that can be selected through <see cref="ProfileOverrides.Character"/>. Not part of the Vibe catalogue: they occupy no
    /// Vibe slot and appear on no Live or Vibes page.
    /// </summary>
    IReadOnlyList<Character> GetExperimentalCharacters();

    /// <summary>
    /// Returns the five profiles currently resolved from the active Phase and Vibe.
    /// These are Vibe defaults — unaffected by any active session overrides.
    /// </summary>
    VibeProfiles GetVibeProfiles();

    /// <summary>
    /// Returns the palette generated for the most recently completed look, and the
    /// current seed hue. Used by Studio ColorEngineControl to display the live palette
    /// and simulate future drift steps. Returns null before the first tick.
    /// </summary>
    (ColorPalette Palette, float SeedHue)? GetCurrentPalette();

    /// <summary>
    /// Simulates N future palette generations from the given seed hue without
    /// mutating engine state. Used by ColorEngineControl palette evolution preview.
    /// </summary>
    IReadOnlyList<ColorPalette> SimulatePalette(float seedHue, ColorProfile profile, int count);

    /// <summary>Returns all authored color profiles from the catalog, in display order.</summary>
    IReadOnlyList<ColorProfile> GetColorProfiles();

    /// <summary>Returns all authored stage profiles from the catalog, in display order.</summary>
    IReadOnlyList<StageProfile> GetStageProfiles();

    /// <summary>Returns all authored motion profiles from the catalog, in display order.</summary>
    IReadOnlyList<MotionProfile> GetMotionProfiles();

    /// <summary>Returns all authored transition profiles from the catalog, in display order.</summary>
    IReadOnlyList<TransitionProfile> GetTransitionProfiles();

    /// <summary>Returns all authored effects profiles from the catalog, in display order.</summary>
    IReadOnlyList<EffectsProfile> GetEffectsProfiles();

    /// <summary>Returns all authored UV profiles from the catalog, in display order.</summary>
    IReadOnlyList<UvProfile> GetUvProfiles();

    /// <summary>Returns all authored Strobe profiles from the catalog, in display order.</summary>
    IReadOnlyList<StrobeProfile> GetStrobeProfiles();

    /// <summary>
    /// Multiplier for show-time progression. 1.0 = real-time; &gt;1.0 = accelerated.
    /// Affects look generation intervals, transition timing, and motion speed.
    /// DMX output rate is unaffected. Must be reset to 1.0 before live show operation.
    /// </summary>
    void SetTimeScale(float scale);

    /// <summary>Current operator-facing show state. Updated after each <see cref="Tick"/>.</summary>
    ShowStatus Status { get; }
}
