# Aurora.Show — Architecture

Internal spec. The public contract summary is in `Specs/03-Show.md`.

---

## Purpose

Aurora.Show owns the runtime behavior of the lighting system. It produces `RigIntent` from `ShowContext` each tick and responds to operator inputs between ticks.

Aurora.Show does not:
- render fixture payloads,
- know DMX channels or bytes,
- consume `RigFrame`,
- or access any other Aurora.* project at runtime.

---

## Public API

```csharp
public interface IShowService
{
    RigIntent Tick(ShowContext context);
    // Called once per UI thread tick (~30 Hz).
    // Runs all five engines, assembles RigIntent. Never throws — returns a safe
    // all-dark RigIntent on internal failure.

    void SetPhase(PartyPhase phase);
    // Operator phase change. Triggers vibe reset and profile re-resolution.

    void SetVibe(string vibeId);
    // Operator vibe selection. Initiates a look transition at the next valid trigger.

    void TriggerEffect(LiveEffectRequest request);
    // Operator effect trigger. Forwarded to EffectsEngine.

    void ForceNextLook();
    // Snap or start a transition immediately.

    void SetAtmosphereProfile(string id);
    // Operator's haze selection, by AtmosphereProfile.Id. Held by EffectsEngine and
    // re-emitted as an AtmosphereIntent on every subsequent Tick until changed.
    // No engine decides it and no engine but EffectsEngine may write it — see
    // "Atmosphere" below and Specs/Show/03-Engines.md, "EffectsEngine".
    // Survives SetPhase / SetVibe, for the same reason profile overrides do.
    // An unknown id is ignored and leaves the selection standing, as SetVibe does:
    // a mistyped id must not silently stop the pump, nor reset it to Off.
    // Starts nothing — no look regeneration, no blend, no transition.

    IReadOnlyList<AtmosphereProfile> GetAtmosphereProfiles();
    // The authored profile ladder, in order. Shaped like the six GetXProfiles() members
    // below and needed for the same reason: SetAtmosphereProfile takes an id, so the
    // picker has to be able to enumerate the valid ones.

    IReadOnlyList<PhaseDefinition> GetPhases();
    // Returns all phases in display order, each with its Vibe list and default Vibe name.
    // Used by Live and Vibes pages to populate the phase selector.

    IReadOnlyList<VibeDefinition> GetVibesForPhase(PartyPhase phase);
    // Returns all Vibes valid for the given phase, in display order.
    // Used by Live and Vibes pages to populate the vibe selector.

    void SetTimeScale(float scale);
    // Multiplier for show-time progression.
    // 0 = stopped (no transitions fire; motion and effects continue).
    // 1.0 = real-time. >1.0 = accelerated.
    // DMX output rate is unaffected. Must be reset to 1.0 before live show operation.
    // Called by SessionControl via AuroraSessionService.

    void SetProfileOverrides(ProfileOverrides overrides);
    // Supplies session-owned profile overrides via AuroraSessionService.
    // For each engine: a non-null value replaces the Vibe-resolved profile for that
    // engine until cleared. Null per-engine means use Vibe default for that engine.
    // Called by AuroraSessionService before each Tick when any override is set.
    // Overrides survive SetPhase / SetVibe — not cleared by navigation.
    // Only ClearProfileOverrides() or app restart removes them.
    // When any field changes (by reference), ShowDirector forces look regeneration
    // on the next tick so the Stage reflects the change within ~33 ms.

    void ClearProfileOverrides();
    // Clears all session profile overrides. All engines revert to Vibe-resolved
    // profiles on the next Tick. Forces immediate look regeneration.
    // Called by Studio and Vibes pages on Reset.

    VibeProfiles GetVibeProfiles();
    // Returns the five profiles currently resolved from the active Phase and Vibe.
    // Vibe defaults only — unaffected by any active session overrides.
    // Studio reads this on navigate-in to populate engine controls.
    // Vibes page reads this on Vibe selection to populate the profile pickers.

    (ColorPalette Palette, float SeedHue)? GetCurrentPalette();
    // Returns the palette from the most recently completed look and the current
    // seed hue. Null before the first tick.
    // Used by Studio ColorEngineControl to display the live palette and simulate
    // future drift steps.

    IReadOnlyList<ColorPalette> SimulatePalette(float seedHue, ColorProfile profile, int count);
    // Simulates N future palette generations from the given seed hue without
    // mutating engine state. Used by Studio palette evolution preview strip.

    IReadOnlyList<ColorProfile>      GetColorProfiles();
    IReadOnlyList<StageProfile>      GetStageProfiles();
    IReadOnlyList<MotionProfile>     GetMotionProfiles();
    IReadOnlyList<TransitionProfile> GetTransitionProfiles();
    IReadOnlyList<EffectsProfile>    GetEffectsProfiles();
    // Return all authored catalog profiles for each engine type, in display order.
    // Used by Studio and Vibes engine control pickers to populate their ComboBoxes.

    ShowStatus Status { get; }
    // Current operator-facing show state. Updated after each Tick.
}
```

`IShowService` is the only Aurora.Show type visible to Aurora.UI. All internal types (`ShowDirector`, engines, profiles) are `internal`.

---

## ShowContext

Per-tick input bundle assembled by the App Host.

```csharp
public sealed record ShowContext
{
    public DateTimeOffset Now   { get; init; }  // current tick time
    public AudioSnapshot? Audio { get; init; }  // null when unavailable or stale
}
```

---

## LiveEffectRequest

```csharp
public sealed record LiveEffectRequest
{
    public LiveEffectType Effect { get; init; }
}

public enum LiveEffectType
{
    Strobe,
    Blackout,
}
```

Effect intensity, timing, and decay are governed by the active `EffectsProfile`. The request carries only the type — not a magnitude or duration.

**UV and Laser are not in this enum.** UV left 2026-10-01, Laser followed 2026-10-02 — both are held targets the show restates every tick rather than momentary triggers: UV via `IShowService.SetUvProfile(...)`, Laser via `IShowService.SetProfileOverrides(...)` (`ProfileOverrides.Effects`). Strobe is the only momentary burst left wired to a `LiveEffectType`; Blackout is a second, orphaned on the UI side since the Crown's own Blackout toggle replaced its one caller (`Specs/UI/02-Shell.md`, "Blackout toggle"). See `Specs/03-Show.md`, "Laser", for why Laser's held target lives in the Vibe/profile-override system rather than growing a third dedicated `EffectsEngine` field alongside UV's and Atmosphere's.

**`Blackout` also closes the pump** on the `Haze` fixture once the Atmosphere family exists — everything
stops producing light *or* haze. It cannot clear air already in the room, so the visible result is a fade
over minutes rather than an instant cut. Aurora.UI owns communicating that
(`Specs/08-UI.md`). A purge variant — pump closed, fan to maximum — was considered and declined: a purge
is active clearing, which is not the same thing as stopping production.

---

## ShowStatus

Operator-facing show state. Exposed via `IShowService.Status`.

```csharp
public sealed record ShowStatus
{
    public PartyPhase         ActivePhase      { get; init; }
    public string             ActiveVibeName   { get; init; }
    // VibeDefinition.Name of the currently active Vibe — the stable code key, not the
    // display label. Consumers resolve the label themselves via GetVibesForPhase.

    public bool               IsTransitioning  { get; init; }
    // True while a look-change blend is in progress.

    public float              TransitionProgress { get; init; }
    // [0..1] blend progress; 0 when not transitioning.

    public IReadOnlySet<LiveEffectType> ActiveEffects { get; init; }
    // Effects currently applied by EffectsEngine (may be empty).

    public BpmResponseMode    BpmMode          { get; init; }
    // Current audio-reactive driving mode.

    public bool               IsFaulted        { get; init; }
    // True when the most recent Tick threw and produced the all-dark intent.

    public int                FaultCount       { get; init; }
    // Failed ticks since startup. Stays non-zero after recovery so a single
    // 33 ms failure remains visible.

    public string?            FaultMessage     { get; init; }
    // Message from the most recent failure; retained after recovery. Null = never failed.

    public string             AtmosphereProfileId { get; init; }
    // The operator's current haze selection. Reports what Aurora commanded, never
    // what the machine did — the DMX link is output-only and there is no feedback
    // path of any kind. Must not be presented as a measured or confirmed state.
}

public enum BpmResponseMode
{
    Timer,        // no audio; timer-driven
    BeatDriven,   // stable rhythm; beat signals drive timing
    EnergyDriven, // approximate/transient only; energy signals drive timing
    Quiet,        // audio present but quiet/silent — transitions suppressed
}
```

---

## ProfileOverrides

Carrier type for session profile overrides. Passed to `IShowService.SetProfileOverrides` and held in `AuroraSessionService` as session state. Any field may be null — null means "use Vibe-resolved default for that engine."

```csharp
public sealed record ProfileOverrides
{
    public ColorProfile?      Color      { get; init; }
    public StageProfile?      Stage      { get; init; }
    public MotionProfile?     Motion     { get; init; }
    public TransitionProfile? Transition { get; init; }
    public EffectsProfile?    Effects    { get; init; }

    public bool HasAny =>
        Color != null || Stage != null || Motion != null ||
        Transition != null || Effects != null;
    // True when at least one engine has an active override.
    // Used by Studio page to show/hide the override indicator.
}
```

`ProfileOverrides` lives in `Aurora.Show` alongside the profile types. It is the only profile-carrying type that crosses the Show→UI boundary.

---

## VibeProfiles

Read-only snapshot of the five profiles currently resolved from the active Phase and Vibe. Returned by `IShowService.GetVibeProfiles()`. Unaffected by any active session overrides — always reflects the Vibe defaults.

```csharp
public sealed record VibeProfiles
{
    public ColorProfile      Color      { get; init; }
    public StageProfile      Stage      { get; init; }
    public MotionProfile     Motion     { get; init; }
    public TransitionProfile Transition { get; init; }
    public EffectsProfile    Effects    { get; init; }
}
```

Studio reads `VibeProfiles` on navigate-in to:
- populate engine control UI with current Vibe defaults when no override is active,
- populate engine control UI with override values when an override is active,
- and compute which fields differ from the Vibe default (diff visibility).

`VibeProfiles` also serves as the base for any future promote-to-authored-profile workflow — the diff between `VibeProfiles` and the active `ProfileOverrides` is exactly "what the operator changed."

---

## Component Map

```
IShowService (public)
    └── ShowDirector (internal)
            ├── ColorEngine
            │       Consumes: ColorProfile, owns seed hue state
            │       Produces: ColorPalette { Primary, Secondary, Accent } (internal)
            │
            ├── StageEngine
            │       Consumes: StageProfile, ColorPalette
            │       Produces: per-fixture color and intensity assignments
            │
            ├── MotionEngine
            │       Consumes: MotionProfile, ColorPalette
            │       Produces: SpiderMotionIntent, SegmentColors
            │
            ├── TransitionEngine
            │       Consumes: TransitionProfile, AudioSnapshot
            │       Produces: transition trigger events, blend progress
            │
            └── EffectsEngine
                    Consumes: EffectsProfile, LiveEffectRequest queue, operator's AtmosphereProfile selection
                    Produces: UV, strobe, LaserIntent per laser fixture, AtmosphereIntent on the Haze fixture
```

ShowDirector assembles engine outputs into `RigIntent` each tick. Engines are called in order: ColorEngine → StageEngine → MotionEngine → EffectsEngine → assembly. TransitionEngine runs alongside — it fires events consumed by ShowDirector to start/complete look blends.

**Three collaborators carry out the director's pure work (S1, 2026-11-02; behaviour-preserving).** `ProfileResolver` holds the active Vibe and the overrides and is the one place that answers "which profile is in force" (`override ?? Vibe`); `LookBlender` blends the Color and Stage looks into the base fixture intents (a pure function — the director still reads the clocks, owns the live palette, runs Motion and stamps the sequence); `EffectsComposer.Apply` lays `EffectsOutput` over the frame (lasers, Atmosphere, UV, Strobe, Blackout) and fills the caller's budget-exempt set, while `EffectsEngine` keeps every piece of effect state. References below to `ApplyEffects` mean `EffectsComposer.Apply`.

**Atmosphere lives inside `EffectsEngine`, not as a sixth engine — refined 2026-09-27.** An earlier
version of this map held the operator's selection directly on `ShowDirector`, outside every engine, and
that was the design point worth stating: no `AtmosphereEngine` would have anything to decide, since no
Vibe and no Party Phase authors a haze level (`Specs/03-Show.md`, "Atmosphere"). That reasoning is
unchanged, but the value's storage moved: `EffectsEngine` now holds the operator's `AtmosphereProfile`
selection as plain state, alongside `UvProfile`, and ShowDirector reads it back from `EffectsOutput`
during assembly instead of holding it itself. Nothing computes it either way — this consolidates *where*
operator-held, non-Vibe-bound state lives, it does not add a decision `ShowDirector` didn't already avoid
making.

**Two guards carry that design, and both are easy to delete by accident.** The Atmosphere write happens
inside `ApplyEffects`'s per-fixture loop rather than a separate pre-step, but the blackout branch — a hard
early return before that loop runs, replacing every fixture in the rig wholesale — still closes the pump
regardless of where in the loop Atmosphere is written; moving the write outside `ApplyEffects` entirely
would be what breaks this, not the loop position. And the effects merge skips the Atmosphere fixture
outright inside that same loop, the way it already skips lasers, so no `UV` or `Strobe` value is written
onto a fixture with no light source. `AtmosphereRenderer` ignores both fields, so removing that skip
changes no output — which is exactly why it needs saying here rather than being left to a test to
discover.

---

## Conductor (S4a — implemented 2026-11-02, Motion-first)

**Responsibility split.** The Conductor *decides*; `ShowDirector` *executes*; the engines *generate*. The Conductor owns which composition is current, the dwell/rest/presence timing, its own seeded random stream, Hold/Suspend state and a read-only diagnostic. It reads no intents, palettes or fixtures, touches no engine, and has no path to Effects. Its whole output is a `ConductorSelection` (profiles in force) and a `MotionCue` (presence). It never changes Phase or Vibe.

**Model** (`Character`, `Composition`, `ConductorPreferences`; all immutable). `VibeDefinition.Character` is null for all 32 catalogue Vibes, which behave exactly as before. A Character names a **Home** composition and the other compositions it may develop into. A composition carries optional `Color`/`Stage`/`Motion`/`Transition` profiles (null inherits Home's, then the Vibe's), a dwell range, a weight, optional successors, and entry/exit durations. **Effects are absent from the model by type.** Preferences: rest range, Home boost, forced return after N compositions away, recency memory and penalty, optional music alignment (bar or four bars) with a grace period.

**Validation** (`CharacterValidator`, once at activation — never per tick): unique ids; dwell 0.5 ≤ min ≤ max ≤ 3600 s; weights finite and non-negative; entry/exit 0–600 s; successors exist and are not empty; Stage variants light only fixtures Home's Stage lights and do not exceed its per-fixture ceiling or maximum; Transition variants keep Home's Color/Stage clock linkage; every composition reachable from Home can always be left (a successor with positive weight) and at least one composition other than Home is reachable. An invalid Character is not repaired: the Vibe runs as if it had none, and `ShowStatus.Conductor` reports `Invalid` with the reasons.

**Lifecycle.** `Develop → Exit → Rest → Enter → Develop`. It starts developing Home at full presence. When the dwell ends (and, if aligned, a bar/four-bar boundary of the Conductor's own `MusicalClock` arrives, or the grace period passes) the next composition is selected and the gesture fades out over the outgoing composition's `ExitSeconds`. At presence 0 the outgoing profile renders one frame, then the pending composition's profiles are swapped in and it **rests** unseen for the drawn rest time, then fades in over its `EntrySeconds` and develops. Profiles therefore change only at presence 0 (the S3 sequence). Zero-length phases are allowed.

**Selection.** Candidates are the successors the current composition allows, minus the current one unless nothing else can follow. If the Character has spent `MaxAwayCompositions` away from Home, Home is chosen. Otherwise weight × Home boost × `(1 − RecencyPenalty)` per appearance in the recent history, one draw. Exactly three random numbers are drawn at each selection (pick, dwell, rest) and one at start; none per tick. `ConductorDiagnostics.LastReason` records why (`Weighted`, `HomeReturn`, `OnlyOption`, `UniformFallback`, `Initial`).

**Profile precedence** (`ProfileResolver`): operator override → Conductor → Vibe default, per engine. The Conductor is **wholly suspended** while any Color, Stage, Motion or Transition override is active: no profile, full presence, no progress. Effects overrides do not suspend it. When the override is cleared the Conductor resumes from Home at presence 0 (Rest, then Enter), not mid-gesture. Overrides survive Vibe changes as before; a new Conductor starts suspended if one is present. The UI's `AuroraSessionService.Resolve` ignores the Conductor (it expresses operator intent).

**Execution — Motion by default; Stage and Color per Character (S5a, 2026-11-02).** Each composition is *planned* on all four engines. `Character.Executes` says which are put in force: Motion always; **Stage** and/or **Color** for a Character that sets them; **Transition cannot be executed** (validated). A Character that sets only Motion — every S4a Character — behaves exactly as before. Activation differs by engine, and the Conductor respects that instead of hiding it:

- **Motion** applies at once, at presence 0 (the swap).
- **Color and Stage** are generated a look ahead and become effective when the layer's next blend completes. Each `ColorLook`/`StageLook` records the profile it was generated from. When the Conductor changes a layer's profile it replaces only that layer's *idle, pre-generated, unseen* next look, so the layer's **next ordinary blend** lands on the new profile; a blend already under way is left alone and the look generated when it completes uses the new profile. **No blend is started** by a composition change. An *operator* event — choosing or dropping a Character, suspension, resume, a fault — does hand the layer over with a forced blend, as an override does.
- **A gesture waits for the looks it depends on.** The lifecycle becomes Select → Exit → *Planned* (profiles in force, presence 0) → *Looks generated* → *Looks becoming active* → *Looks active* → Enter (*Motion entering*) → *Established*, reported as `ConductorDiagnostics.Establishment` and `AwaitingLooks`. After its rest, the gesture enters only when every executed engine's look is the planned one. If a look has not arrived after `LookWaitSeconds` (default 240 s) the Conductor asks the Show for **one** ordinary look change on just those layers, once per composition, counted in `LookInterventions`.
- **A bounded scheduling policy for the wait (S5b).** `TransitionEngine.SecondsToNextBlend` is a read-only estimate (exact for Timer, an upper bound for Music with a fallback window, unknown for Manual or quiet-suppressed; changes nothing, draws nothing). The director passes each layer's estimate — Color's and Stage's own, honouring separate cadences — with its look observation. Once a composition's look has been generated by an *idle* layer, the Conductor compares the estimate with `ConductorPreferences.NaturalWaitSeconds` (default 30): within it, wait for the natural blend; beyond it, ask for **one** controlled look transition on that layer (once per composition, the same operation as the operator's Next look, restarting that layer's timer). A layer still blending toward an older look is left alone; an unknown estimate waits, bounded by `LookWaitSeconds` (default 240) as a last resort; `NaturalWaitSeconds` = 3600 means natural pacing only. Measured: longest gesture-free interval 125–145 s → 23–42 s for about one controlled transition per run and no more look changes than the Vibe makes alone (`Specs/Planning/Aurora-S5b-Curtain-Atmosphere-Prototype.md`).
- **Motion's Stage limits follow the look on stage.** While a Conductor that executes Stage is active, the director gives Motion the Stage profile of the *current look* (`StageLook.Profile`) — and during a Stage blend the pointwise stricter of the two (`StageLimits.Stricter`: lower Max and Ceiling, higher Min; coordination follows the look on stage). Everything else still receives the profile in force.
- **Isolation is a consequence of execution, not of validation.** A Stage-executing Character's Home Stage replaces the Vibe's, so a Character whose Home Stage lights only WL and WR leaves every other fixture dark on any Vibe, once the handover blend completes. Suspending (any Color/Stage/Motion/Transition override) gives the Vibe's own layout back, with a handover blend.

The first such Characters are **Wall Atmosphere** (`Specs/Planning/Aurora-S5a-Wall-Atmosphere-Prototype.md`, Stage) and **Curtain Atmosphere** (`Specs/Planning/Aurora-S5b-Curtain-Atmosphere-Prototype.md`, Stage and Color).

**Operator and lifecycle events.** *Hold* freezes the dwell; a transition in flight completes first, then the hold takes effect (a gesture is never held half-faded). *Next* moves on now, **bypasses Hold** (which stays in force afterwards), and is **ignored during Exit, Rest or Enter and while suspended** — a transition is never interrupted. *Vibe or Phase change* discards the Conductor and builds a new one (Home, full presence) or none. *Time scale*: the Conductor advances on show time (real delta × scale); at 0 nothing moves, and Motion's own runners keep unscaled time, so a paused show holds a gesture where it stands. *No beat lock*: dwell, rest and alignment grace are plain timers; "four bars" is a count of bars from the beat tracker, never a detected section.

**Faults.** Validation failure → `Invalid`. A throw from the Conductor (construction, `Advance`, Hold/Next, Suspend/Resume) is caught at the director, recorded (`Faulted` with the message, and the debug output), and the Vibe falls back to its own profiles at full presence; no partial composition stays active; no fixture is activated and no effect is triggered. It stays faulted until the next Vibe or Phase change. `ShowService`'s whole-tick fault isolation is unchanged.

**Diagnostics.** `ShowStatus.Conductor` (`ConductorDiagnostics`): state, active/pending/previous composition, at-Home, presence, elapsed and remaining dwell, phase progress, awaiting-boundary, held, history, last selection reason and whether the operator caused it, executed engines, planned profile names. `null` for a Vibe with no Character.

**Still not built.** Transition execution; Spider presence; luminance correction; any catalogue Vibe with a Character; Sunset #2 (S5b). (Studio controls and the Character picker are S4b; the first creative Character and Stage/Color execution are S5a.)

## Profile Resolution

ShowDirector resolves profiles once when a Vibe is activated. Profiles are held by direct reference — no ID lookup at runtime. When a Vibe change is requested:

1. Locate `VibeDefinition` by `vibeId` in the Phase catalog.
2. Store direct references to all five profiles.
3. Signal TransitionEngine to start a transition at the next valid opportunity.

Profile resolution is synchronous and cannot fail (vibeId validity is verified at the IShowService call boundary).

---

## Data Flow Per Tick

```text
ShowContext (Now, Audio?)
    │
    ├── TransitionEngine.Evaluate(Audio, Now)
    │       → blend progress, fire trigger if due
    │
    ├── ColorEngine.Generate(ColorProfile)
    │       → ColorPalette { Primary, Secondary, Accent } — seed hue advanced internally
    │
    ├── StageEngine.Plan(StageProfile, ColorPalette)
    │       → per-fixture IsActive, Dimmer, Color
    │
    ├── MotionEngine.Evolve(MotionProfile, ColorPalette, Now)
    │       → SpiderMotionIntent per Spider, SegmentColors updates
    │
    ├── EffectsEngine.Apply(EffectsProfile, Audio, Now)
    │       → UV per Wash, Strobe per fixture, LaserIntent per laser
    │
    └── ShowDirector.Assemble()
            → RigIntent { Fixtures: Guid → FixtureIntent }
              + EffectsEngine re-emits the current atmosphere profile as AtmosphereIntent on Haze
```

Each tick produces a complete `RigIntent`. No partial frames. No engine skipping.

The atmosphere re-emission is a restatement, not a computation — the same value goes out on every tick
for as long as the operator's selection stands, exactly as `Color` is re-emitted to hold a look. It is
never modulated by `Audio`, `Now`, or transition progress.

---

## Threading

Aurora.Show executes entirely on the UI thread. All engines are synchronous. No locks, no shared state across threads. `AudioSnapshot` is read-only — the audio thread writes a new reference atomically; ShowDirector reads it via the `ShowContext` bundle assembled by the App Host.

---

## Failure Policy

`ShowService` wraps the `ShowDirector.Tick` call in a try/catch. Internal engine failure → all-dark `RigIntent` for that tick, `ShowStatus.ActiveEffects` cleared. The next tick resumes normal operation.

"All-dark" means an explicit entry for every fixture in the rig with `IsActive = false` — not an empty dictionary. Aurora.Rig logs a render warning for any fixture missing from a `RigIntent`, so the failure intent must be complete to stay distinguishable from a malformed one. The failure intent repeats the last emitted `Sequence` rather than resetting to 0.

For the `Haze` fixture, `IsActive = false` closes the pump. A faulted tick therefore stops haze
production, and a sustained fault stops it for good — which is the right fail-safe, and worth knowing is
not silent: the machine's fan has no off and keeps running at its 20% hardware floor.

The error is logged and surfaced through `ShowStatus.IsFaulted` / `FaultCount` / `FaultMessage`. On failure the status is patched from the last good status rather than rebuilt from the director, whose state is suspect after a throw.

---

## Detail Specs

- `Specs/Show/01-Architecture.md` — this file: public API, component map, data flow
- Engine algorithm specs: deferred pending implementation
