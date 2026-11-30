# Aurora.Show — Engines

Five internal engines cooperate inside `ShowDirector`. Each engine owns one concern and is constrained by its profile. Engines are called in order each tick: ColorEngine → StageEngine → MotionEngine → EffectsEngine. TransitionEngine runs alongside and fires events that `ShowDirector` uses to start and complete look blends.

All engine types are `internal`. No engine is exposed in the public API.

**There is no sixth engine for Atmosphere, and adding one would be a design error.** The haze level is
selected by the operator and re-emitted unchanged by `ShowDirector` during assembly — there is nothing for
an engine to decide, because the correct level tracks how guests are reacting to the room rather than
anything in the music or the catalog. `Specs/03-Show.md`, "Atmosphere", carries the ruling.

---

## ColorEngine

**Purpose:** Generates a `ColorPalette` for each look. Owns the seed hue as runtime state — the palette drifts continuously around the full color wheel.

**Profile:** `ColorProfile`

**Inputs per look generation:**
- `ColorProfile` (from resolved vibe)

**Output:** `ColorPalette { Primary, Secondary, Accent }` (see `Specs/07-Profiles.md`)

**Key behaviors:**
- Owns current seed hue as mutable state — advances it on each look generation by an amount governed by `DriftSpeed`
- Derives 3 harmonically related colors from the seed hue using `Harmony`, `Saturation`, and `Brightness`
- Seed starts at a random position; drifts freely around the full 360° wheel — no authored starting hue
- Laser is excluded from `ColorPalette` — laser color is owned by `EffectsEngine`

**Stateful:** Unlike other engines, ColorEngine is not stateless. It owns `_seedHue` as mutable state between look generations. This is intentional — the drift is the feature.

**Algorithm:** deferred — see implementation

---

## StageEngine

**Purpose:** Decides which individual fixtures are active, at what intensity, and what color-role
weighting each carries. Individual fixtures are the primary configuration unit — there is no
group concept anywhere in this engine (see `Specs/Planning/Aurora-Engine-Implementation-Plan.md`,
M1/M2, for the group-based model this replaced and why).

**Profile:** `StageProfile` — `IReadOnlyDictionary<string, StageFixtureRules>` keyed by fixture
name (see `Specs/07-Profiles.md`).

**Inputs per look generation:**
- `StageProfile` (from resolved vibe)
- `ColorPalette` produced by `ColorEngine`

**Output:** `StageComposition`, with each colour-weighted fixture's palette role already rolled (see `StageLook` in `Specs/Show/02-Models.md`); colours are resolved against the live palette at frame time

**Key behaviors:**
- Each fixture samples its own intensity independently — **Fixed** uses the authored `Baseline`
  (or the envelope's own midpoint, if none was authored) every look, with no randomness consumed;
  **Random** draws uniformly within `[MinIntensity, MaxIntensity]`, independently per fixture, each
  look. Both bounds default to `1f`, so a fixture authoring no band runs at full under Fixed
- An inverted band (`Min > Max`) is ordered rather than honoured — an authoring slip should not produce darkness
- **Coordination** (`Independent`/`Synchronized`/`Opposing`) lets a fixture's sampled value be
  re-derived from a named partner fixture's result for the same look — re-expressed against the
  fixture's own envelope via the partner's fractional position within *its* envelope, so two
  fixtures with different bands still coordinate sensibly. A missing, disabled, or unset partner
  falls back to the fixture's own independently-sampled value — this is a name reference evaluated
  fresh each look, not a persistent structural pairing. Time-varying (oscillating) coordination is
  Motion's concern (M4); Stage's role is limited to how two fixtures' per-look baselines relate
- **Ceiling** clamps the sampled value downward only, after Coordination — never raises a value
  already below it, and is independent of the combined room-brightness budget (a separate,
  cross-fixture concept not yet built)
- A fixture with `Enabled = false`, or simply absent from `StageProfile.Fixtures`, produces
  `IsActive = false` and intensity `0` — there is no implicit default participation
- A fixture authored nowhere at all (e.g. `Haze`) is skipped outright — no colour, no intensity,
  absent from the composition's active fixtures. This is not a degenerate case to guard against: `Haze` is
  deliberately never Stage-governed, and that is the entire mechanism by which the light engines
  leave it alone. There is no Atmosphere branch in this engine and none should be added — the
  operator's haze selection is held by `EffectsEngine` and merged into the tick during
  `ShowDirector`'s assembly (`Specs/05-Rig.md`, "The hazer is an operator instrument, held by
  EffectsEngine rather than decided by any engine"). Being skipped here does not make the fixture
  missing from the tick: `ShowDirector` still emits an `IsActive = false` entry for every fixture
  the look leaves out
- **ColorWeights** — a weighted random pick among Primary/Secondary/Accent, rolled once per look —
  is the sole color mechanism for every fixture now. A "split" or "alternating" look across a set
  of fixtures is simply different `ColorWeights` authored on each one directly, not a shared
  pattern roll distributed by position
- **LensRoles** (Spider-shaped fixtures only) bypasses `ColorWeights` entirely when set, assigning
  each of the 8 lenses its own palette role
- During transition: `ShowDirector` interpolates both colour and intensity between the two looks, fading fixtures that change active state rather than snapping them

**Algorithm:** deferred — see implementation

---

## TransitionEngine

**Purpose:** Owns look-change timing — decides when to generate the next look and tracks blend progress toward it.

**Profile:** `TransitionProfile`

**Inputs each tick:**
- `TransitionProfile` (from resolved vibe)
- `AudioSnapshot?`
- Current time, delta time (× time scale)

**Outputs:**
- `ShouldGenerateNextLook` — signal to `ShowDirector` to generate a new next look
- `BlendProgress` — `[0..1]` blend position between current and next look; 0 when not transitioning

**Key behaviors:**

*Timer mode:* fires after a randomised interval within `[MinSeconds, MaxSeconds]` (scaled by time scale).

*Beat mode:* fires on phrase boundaries. The interval is `Phrases × 16 beats` (1 phrase = 4 bars = 16 beats). The engine tracks the phrase clock from the beat interval and fires when the accumulated phrase count reaches the target. When `TempoState` is not `Locked`, phrase boundaries cannot be reliably detected — the engine falls back to firing after `FallbackSeconds` instead.

*Quiet suppression (Music mode only — Timer and Manual are exempt, 2026-10-31):* evaluates `AudioSnapshot.Quiet` before any trigger fires. When `IsSilent` or `IsQuiet` has been true for longer than `QuietSuppressionMinDuration`, transitions are suppressed and the rig is guided toward dark or held state.

*Beat mode fallback hierarchy:*
```
Quiet / Silent        → suppress transitions
TempoState.Locked     → phrase boundaries drive timing
TempoState.Locking    → FallbackSeconds timer fires
TempoState.Unlocked   → FallbackSeconds timer fires
```

*Rationale:* Real-time BPM detection is always approximate. Beat mode ties look changes to musically meaningful phrase boundaries on material where the BPM locks cleanly. Timer mode is the right choice for ambient or unpredictable material where phrase detection would be unreliable. The two modes are mutually exclusive — profile authors choose the one that fits the Vibe.

**Algorithm:** deferred — see implementation

---

## MotionEngine

**Purpose:** Continuously evolves motion state — Spider tilt positions, chases, and sweeps — within the constraints of the active look.

**Profile:** `MotionProfile`

**Inputs each tick:**
- `MotionProfile` (from resolved vibe)
- `ColorPalette` (for chase pattern color cycling — Primary/Secondary/Accent assigned to Spider lenses)
- `AudioSnapshot?`
- Current time, delta time (× time scale)
- Beat phase from `AudioSnapshot.Rhythm.Beat.Phase` (when rhythm is reliable)

**Outputs:**
- Per-Spider `SpiderMotionIntent` (TiltA, TiltB)
- Updated `SegmentColors` for Spider fixtures in chase patterns
- Per-fixture `Dimmer` modulation (and deliberate suppression) from `MotionProfile.Modulation`

**Key behaviors:**
- Runs continuously during both steady-state looks and active transitions — motion never pauses
- **Wash choreography:** a spatial pattern over any ordered subset of the six washes (chase, pair exchange, ripple, build/release, alternating groups, intensity wave) — see "Wash choreography" below
- **Sweep:** Spider bar tilt oscillation between `BaseAngle ± SweepRange/2`; `Mirror = true` makes SpiderL and SpiderR sweep in opposing directions
- **Static:** no motion output; Spider tilt holds at 0
- Beat phase modulates sweep speed when `RhythmReliability` ≥ Approximate
- **Wash and lens stepping** advance on a beat accumulator governed by the profile's `StepBeats` (1, 2, or 4 beats per step). When `TempoState` is `Locked`, the accumulator counts against the beat interval (`60000 / BPM` ms) and the runner steps exactly on beat multiples. When `TempoState` is `Locking` or `Unlocked`, energy delta surges (`EnergyDelta`) drive the step instead — the chase never stops moving even on material where BPM detection struggles. The blend between beat-driven and energy-driven is continuous: a strong energy surge always advances the chase, but at `Locked` confidence the beat accumulator dominates so steps feel rhythmically aligned.

**Intensity modulation (M4):**

Motion owns every time-varying intensity behavior; Stage and Transition have none. `MotionProfile.Modulation` is a list of `IntensityModulation` rules (see `Specs/07-Profiles.md`), each scoped to the fixtures it names, run last in the Motion pass so it composes with — and never erases — what the chase, movement and lens animation wrote. It only ever writes `Dimmer` or `IsActive`, never `Color`/`SegmentColors`. It **moves the composed level, never replaces it**: a dim backdrop and a bright spot keep their balance.

The contract, in order:

1. Stage composes each fixture's level and its limits (Min, Max, Ceiling). `ShowDirector` hands Motion the active `StageProfile`; Motion reads the limits from it and does not own them.
2. A level behavior — `Pulsation` (a kick that decays), `Oscillate` (sine), `RiseAndHold` (rise, hold, release), `MusicReactive` (loudness, energy rises, or each beat) — produces a waveform *w* ∈ [-1,1] and moves the level by `Depth × w × half the swing`, clamped to `[Min, min(Max, Ceiling)]`. The clamp is widened only to include the composed level itself, so a level mid-blend (outside the incoming band) is not snapped. Output can never exceed the ceiling, go below Min, or light a fixture Stage left off. A zero-width band (Min = Max) leaves nothing to swing.
3. `Suppression` is a separate code path (`MotionEngine.Suppress`): bypassing the band and the Min floor, and it can only darken. Any other fixture is set inactive and zero; a **Spider is kept active** with every lens black and its dimmer at zero, so its tilt stays whatever Motion set — an inactive Spider is rendered dark with its tilt parked at centre by `SpiderDmxMapper`, which is what happens to a fixture *Stage* disabled and must not happen to one Motion merely darkens. The wash chase's non-runners use the same primitive. A suppressed fixture is never a below-Min modulation result.
4. **One rule per fixture** — the first rule naming it governs it, so music-reactive effects cannot stack. An empty fixture list means every fixture Stage lights.
5. **Coordination:** a rule's fixtures share one clock (Synchronized/Independent). A fixture Stage marks `Opposing` to a partner governed by the same rule runs inverted around its baseline (for Suppression: lit while the partner is dark). If each of a pair declares the other, exactly one is inverted.
6. The future combined-brightness budget (M8) runs after this pass and sees suppressed fixtures as zero.

**Shared stepping.** `MusicalClock` (`Engines/MusicalStepping.cs`) does beat-wrap detection once per tick from `Beat.Phase`; it is the only place in the engines that reads it. The wash chase, each Spider lens-animation scope and each modulation rule keep their own `StepCounter` against it (a beat or bar interval). Locked, they step on the music; unlocked, they fall back to a timer at the last-heard tempo (a modulation rule's own `FallbackBpm` until one has been heard). When sync returns a counter restarts its count rather than carrying half an interval across the outage. A modulation rule's phase free-runs at the current tempo and is pulled 35% of the way toward the beat grid at each locked step boundary, so it is continuous through any loss or return of lock and never jumps.

**Spider choreography foundation (M5):**

*One topology.* Spider L and R share a flat, logical **16-cell** space, `[L-A1..A4, L-B1..B4, R-A1..A4, R-B1..B4]` (`Engines/SpiderTopology.cs`). A cell's index inside its own fixture is exactly the index `SegmentColors`, `SpiderRenderer` and `SpiderDmxMapper` already use, so splitting a 16-cell result into the two fixtures is a plain slice — Rig is unaffected. This is an **addressing scheme, not a physical claim**: the specs fix the lens order *within* a fixture, but not how L's lenses sit physically relative to R's (which end is outermost, each unit's REV and tilt-inverse settings). Every spatial relationship below is an operation on indices and is a rig check, not an assumption.

*One output, two producers.* Both producers fill a `SpiderLensField` — per lens, a heat and a colour source (Primary / Secondary / Accent / Off) — and one consumer shapes the heat (OnOff / Fade / Trail / Breathing), resolves colours and splits per fixture. 0–16 lenses may be lit at once; Off is a valid assignment. A new pattern family is a new producer, never a new consumer contract.

1. **Relationship-based generation** (the default). The existing pattern functions run once, on Spider L's eight lenses; Spider R's activation and colours are *derived*, by two independent `LensRelationship`s:
   - `Identical` — the same (exactly pre-M5 behaviour; the default).
   - `Mirrored` — point reflection: each lens takes the value of the opposite arm's opposite end (A1 ↔ B4). Logical, not physical.
   - `Complementary` — activation: lit where the other is dark; colour: Primary ↔ Secondary, Accent → Primary.
   - `Offset` — activation: the pattern shifted by `RelationshipOffset` of a cycle; colour: roles advanced `ColorOffsetSteps` around the palette.
   - `Independent` — not derived: R runs `IndependentPattern` / `IndependentForeground` on the same clock.
   `ArmBForeground` gives each fixture's Arm B its own colour.
2. **Global choreography** (`GlobalLensPattern`). An explicit `Order` of cells over all 16 lenses — any subset, any order, across all four arms — walked by a runner (`RunnerSize` wide) on the shared clock, with an optional per-entry `LensRole` (Primary / Secondary / Accent / Off). It is `SpiderPatternGenerator.PathChase` over an arbitrary path, the same function the existing Chase uses over one fixture's serpentine. When set, the relationship fields are not used. The requirements' worked example — one corresponding lens stepping L-A → L-B → R-A → R-B on successive beats — is `Order = [L-A1, L-B1, R-A1, R-B1]`.

Pair settings apply to the `Spiders` scope only. **Spider C** (a lone fixture, `Curtain` scope — retired from the active rig 2026-10-25; the scope and its settings remain for any fixture placed in the `Curtain` group) keeps its own eight lenses, ignores relationships and global patterns, and is never touched by the Spiders scope.

*Beat-stepped arm movement* (`SpiderMovementMode.BeatStepped`). One shared position walks `[StepMin, StepMax]` by `StepSize` on every `StepBeats` beats, reflecting at the ends (a triangle walk, so it is continuous and never overshoots), clamped to the hardware range [-1, 1] whatever the authored band. It steps on the same `MusicalClock`/`StepCounter` as the chase, the lens animation and the modulation, falling back to a timer at the last-heard tempo with no rhythm lock. The four arms divide into two groups by `Grouping` — `AllFour`, or 2+2 `ByFixture` / `ByArm` / `Crossed` — and the second group follows the first by `Relationship`: `Identical`, `Mirrored` (about neutral) or `Opposing` (about the band's middle). `StepSize` 0 is a valid stationary setting. The M0 freeze/release protection applies unchanged (a held arm does not take steps while held, and eases out on release). **Spider C never steps:** a stepped profile authored for the `Curtain` scope falls back to its Fixed target (Arm A is damaged and must never move; Arm B is fixed by design). Hold/Move lifecycles and Build → Release templates are M6.

**Spider multi-stage choreography (M6):**

`MotionProfile.SpiderChoreography` (`SpiderChoreographySettings`) is a *generative* choreography for Spider L/R. While set it takes over the `Spiders` scope's lens animation and arm movement; **Spider C is never choreographed** — its fixed position and own lens settings are untouched. It is a state machine (`Engines/SpiderChoreography.cs`), advanced one **step** at a time by the engine, and entirely independent of timing:

```
[Reposition] → Build → ( Hold | Move )* → Release → Regenerate
```

- **Reposition** (optional, `RepositionProbability`) — every lens dark while the arms travel to a new position, at most one `StepSize` per step. It ends when they arrive (or immediately if `StepSize` is 0), and **no lens comes on until it has**. The fixture stays *active* with black lenses — the same "dark but still under Motion's control" state M4's Suppression gives a Spider (see above), and for the same reason: an inactive Spider has its tilt parked at centre, which would pull the arms home instead of letting them travel.
- **Build** — lenses come on in the plan's order, one at a time, in groups of `GroupSize`, or all at once (`RevealStyle`). An all-at-once Build, or one with nothing to light, takes no steps.
- **Hold / Move** — the middle is a run of segments, each a Hold (stationary) or a Move (the arms step, by `MoveProbability`), with lengths from `HoldSteps*` / `MoveSteps*`. A kind whose maximum is 0 never occurs. It aims at the plan's `Lifetime` — **a soft target**: the segment in progress always finishes, so the middle never runs short of it and is never cut off. With `LensMotion`, a Move slides the lit window round the ordering and finishes only on a whole revolution (16 steps) — the pattern's natural cycle.
- **Release** — lenses go out in the order they came on (same `RevealStyle` choices).
- **Regenerate** — a new plan is generated exactly when Release completes, never mid-execution; the old plan is untouched until then. At most once per step, so a plan with every stage empty cannot spin.

*Plans.* Each execution is planned from the settings' pools and ranges — **ordering family** (`ArmToArm`, `ArmByArm`, `Serpentine`, `Interleave`, `Converge`, `Ripple`, `Scatter`; equal probability among those enabled), **lens density** 0–16 (zero is a valid, fully dark execution), **colour roles** and how they are dealt (one colour, per fixture, per arm, per lens), **reveal styles**, **arm grouping** (`AllFour` or 2+2) and **relationship**, and whether the second 2+2 group walks **independently** (uncommon, `IndependentProbability`). An empty pool means "everything". Nothing is random outside these. A **parametric template** (`SpiderChoreographyTemplates`) is the same settings with the ranges collapsed to single values — it plays through the same machine, so widening a range turns a template into a generative profile. Randomness is injected (`MotionEngine(Random)`), so a seeded engine replays identically.

*Output.* Lenses are a third producer of M5's `SpiderLensField` (the first `Density` entries of the ordering from the window start, with per-entry palette roles), consumed and split per fixture by the same code as the relationship and global producers; colours are palette roles only — Color still owns colour generation. Arms are two positions (one per group) turned into per-fixture tilts by `SpiderArmGroups` — the same maths beat-stepped movement uses — and written through the engine's ordinary movement path, so **the M0 freeze/release protection applies unchanged**: during a forced blend the arms hold, the choreography holds with them (no step is consumed and no lens lights behind an arm hold), and on release the arms ease out. Both positions move at most one `StepSize` per step, always, including when a new plan changes the relationship (the second group *settles* toward its new place rather than jumping). Positions are clamped to the hardware's [-1,1] whatever band is authored.

*Clock.* One step is `StepBeats` beats, `StepBars` bars, or `StepSeconds` (`Timing`); beat and bar steps use the shared `MusicalClock` and a `StepCounter`, with the same timer fallback at the last-heard tempo as the chase, lens animation and modulation. The choreography touches colour roles and arm positions only — never intensity (Stage's participation and Min/Max/Ceiling still bound it, and M4's modulation still composes on top).

**Wash choreography (M7):**

`MotionProfile.WashChoreography` (`WashChoreographySettings`) is a spatial pattern over **any ordered subset of the six washes** — `WL`, `WR`, `L1`, `L2`, `R1`, `R2` in any order. It replaces the old chase, whose scope was one of two hardcoded fixture sets; those two sets are now simply two of the presets. The engine reads only the authored `Fixtures` list: names are keys into the rig, and nothing in the engine or the patterns knows which fixtures are "left", "inner" or "backdrop". `WashPresets` (Floor/backdrop pair `WL,WR`; all four T-bar washes `L1,L2,R1,R2`; left three `WL,L1,L2`; right three `R1,R2,WR`; inner pair `L2,R1`; outer pair `L1,R2`; all six `WL,L1,L2,R1,R2,WR`) are data that fill the list in Studio — conveniences, never limits — and Studio's fixture chips set a custom subset in click order.

*Participation.* Stage decides which washes may light; Motion decides which of them, and when. The **participants** are the listed washes, in the listed order, that Stage actually lit: a listed wash Stage left off is skipped (the pattern runs over the rest) and is never activated, and a wash not listed is left exactly as Stage composed it. Unknown names, non-washes and repeats are ignored; an empty list does nothing.

*Patterns* (`Engines/WashPatterns.cs`) are pure functions of position — participant count, step, size, levels, direction — and so work over any subset: `Chase` (a runner of `Size`), `PairExchange` (the order read as consecutive pairs, one pair lit at a time — order `WL,WR,L1,R2,L2,R1` is the requirements' WL/WR → L1/R2 → L2/R1), `Ripple` (a ring from the middle of the order outward), `BuildRelease` (fill a chunk per step, then empty, ending in a moment of darkness), `AlternatingGroups` (blocks of `Size` take turns) and `IntensityWave` (a head with a tail stepping down through `Levels` intensity levels; 2 levels is on/off). `Direction` is Forward, Reverse or PingPong along the pattern's cycle.

*Intensity.* A pattern yields a factor per participant. Factor 0 is **complete darkness**, set with the same primitive as every Motion suppression (a wash goes inactive and zero). Factor 1 is exactly the level Stage composed; an intermediate factor sits between Stage's floor (the fixture's `MinIntensity`) and that level. A lit wash therefore never exceeds the level Stage gave it (so never its ceiling), a dimmer step never goes below the floor, and fewer lit washes do **not** raise anyone's level — brightness budgeting across the room is M8's, not this pass's. M4's modulation still composes afterwards and never relights a darkened wash.

*Colour.* Motion deals out the palette's three colours and generates none: `WashColorMode` is `Primary` (all one), `Dual` (lead Primary, rest Secondary), `Spread` (Primary, Secondary, Accent dealt along the order) or `Traveling` (the same three, moving one place along the order every step, the other way in Reverse). Colour generation stays with Color.

*Clock.* One step is `StepBeats` beats, `StepBars` bars or `StepSeconds`, on the shared `MusicalClock` through a `StepClock` (the same bridge the Spider choreography uses), with the same timer fallback at the last-heard tempo.

**Path choreography (M1, experimental):**

`MotionProfile.PathChoreography` (`PathChoreographySettings`) is one wave across an ordered **path** of nodes belonging to more than one fixture family. The first path is `PathPresets.Curtain`: `WL → Pixel Bar[0] → … → Pixel Bar[7] → WR` (ten nodes). Null says nothing and every other field behaves exactly as before. Code: `Engines/PathPatterns.cs` (pure functions), `Engines/PathRunner.cs` (state), glue in `MotionEngine.ApplyPath`, `Catalog/PathPresets.cs`. No catalog Vibe uses it; three experimental Motion profiles (*Curtain Wave · Forward / Ping-Pong / Rhythmic*) are selectable in the Studio picker only.

*Geometry is separate from behaviour.* `PathGeometry` is an ordered `PathNode` list (a wash by name, or a bar zone 0–7); the engine hard-codes no order. `PathPresets.CurtainBarFlipped` and `PathGeometry.Reversed()` exist because the physical order is **provisional** (below).

*Wave algorithm.* One `StepClock` (Beat, BarSync or Timer, the same primitives every Motion consumer uses) advances one node-step at a time. The head position over the *n* nodes present is `Head(phase)`: Forward `phase mod n`, Reverse `(n−1) − phase mod n`, PingPong `0 → n−1 → 0` without repeating the ends. Stepped motion uses whole-number phase; Smooth adds `elapsed/interval` so the head glides. A node's brightness is how much of the runner it covers (`Heat`): width *w* nodes behind the front edge, so a head between two nodes shares itself between them and the sum of all node heats is *w* at every instant. `Wrap` lets the runner straddle the last and first nodes (ignored by PingPong). `Tail` fades what the head has passed — a trail remembered *per node*, one notch per step (Stepped) or continuously (Smooth).

*Colour travels independently.* `ColourMode` Fixed (`ColourA`) or Gradient (A → B → C cyclic). `ColourRate` is the gradient's speed as a multiple of the head: 1 pins it to the head, 0 fixes it to the path, negative runs against it. Only palette roles are used. A wash takes the nearest whole role; a bar zone blends between the two roles its position falls between (HSV or RGB, as the bar's own Base gradient does) — no colour outside them is generated. With no palette a wash keeps the colour Stage gave it and a zone is black.

*Application.* The wave writes heat; two places know what to do with it. **Wash:** `level = floor + heat × (composed − floor)` where `floor = min(Stage Min, composed)` (`MotionEngine.WashLevel`, shared with the wash choreography) — never above what Stage composed. **Bar zone:** `out = Lerp(rest, waveColour, heat)`; the master dimmer is Stage's and is not touched.

*Stage interaction.* Stage owns participation, Min/Max/Ceiling and the master level; the path only moves a wash between Min and the composed level (for a Fixed band the composed level is the band's midpoint, so that is the crest). A flat band (Min = Max, as in Curtain Field) leaves a wash no range between lit and floor; `Background = Dark` suppresses an unlit wash outright (the same `Suppress` the wash chase uses) so the wave still shows. The room budget runs after Motion as for every fixture; this milestone neither changes nor tunes it.

*Fixture participation.* A node is present only if its fixture exists and Stage left it active. An absent node is skipped and **the path closes up around it** (nine nodes, then the wave runs over nine); it is never activated. If the set of present nodes changes mid-wave the head position is recomputed over the new set (a one-time relocation; the per-node trail is kept). No present nodes: nothing is written.

*Precedence — one writer per fixture.* While a path is set: (1) the **washes it names** are removed from `WashChoreography`'s participants (it keeps governing any others); (2) the **bar's `Animation` does not run** and its runner is reset, but the bar's **Base still draws** and is the floor under the wave (`Background = Floor`; `Dark` replaces it with black under the path's zones only; zones the path does not name keep the Base); (3) Spider movement, lens animation and choreography are untouched; (4) intensity `Modulation` still runs last and composes over the wave inside Stage's band. A profile that stops authoring a path (or a null profile) resets the runner, so a returning wave starts at node 0. Motion profiles are not cross-faded on a Vibe handover, so the wave begins and ends abruptly.


*Diagnostics (M1.5).* `MotionEngine.PathDiagnostics` (public type `PathDiagnostics`, exposed as `ShowStatus.Path`) is a read-only snapshot of what `ApplyPath` gave each node on the last tick: the authored nodes, which were present, each node's heat and wave colour, the direction of travel and the node the head is on. It is the same arrays the rig output was composed from, built per tick; null while no path plays. Studio's path strip draws it and nothing else.


**Path choreography, M2 (2026-11-02): flexible routes, more gestures, shared timing, events.**

*Routes.* A route is any ordered `PathNode` list; nothing in `PathRunner` or `ApplyPath` names a fixture. `PathPresets` offers five: **Curtain** (PB1–8), **Extended curtain** (WL → PB1–8 → WR, M1's route and the default), **Left cascade** (WL → PB1–8), **Right cascade** (PB1–8 → WR) and **Wall dialogue** (WL, WR). `PathGeometry.BarFlipped()` reads each run of bar zones the other way in place (the washes stay where they are), `Reversed()` reverses the whole route; `PathPresets.Identify` names a route and whether its bar is flipped. A route that names no bar zone leaves the bar's Animation running; one that names no wash leaves `WashChoreography` alone. Stage-disabled nodes close up as before. The physical order stays provisional.

*Gestures* (`PathChoreographySettings.Gesture`; all read the same step count, clock and per-node trail):
- **Wave** — M1, unchanged.
- **Converge / Diverge** — the route is read as nested pairs, outermost first (`PathPatterns.RingOf(i, n) = min(i, n−1−i)`; `Rings(n) = (n+1)/2`, so an odd count ends in a ring of one node). A runner of rings moves over the ring axis with the wave's own head / width / tail maths, so the result is mirror-symmetric by construction (tested for every count 1–11). Converge reads the axis outside-in, Diverge inside-out; Ping-Pong goes in and back out. Direction Reverse and Wrap are dropped by `Normalize`. The colour gradient lies on the ring axis. One step is one ring.
- **Call & Response** — the first ⌈n/2⌉ nodes call, the rest answer (reversed: the far end calls). Every node has a trigger time and is covered by the wave's runner shape at the shared phase, so the call and the answer are one pattern on one clock: *Sequential* triggers node by node within a region (answer starts after the call's last node has finished plus `ResponseDelay`); *Alternating* triggers each region as a block. `ResponseDelay` 0–8 steps of silence, `ResponseLevel` scales the answer (the call is always full), `CallRole` / `ResponseRole` colour the two voices (palette roles only), Width is the hold and Tail the fade. Cycle length is `CallResponseCycle`.

*Shared musical timing (additive; `StepCounter.Advance` and every existing consumer are untouched).* `MusicalClock` now also reports `BeatInBar`, `BarFired`, `Phrase4Fired` and `Phrase8Fired`. Locked, these are changes of the published bar / phrase index (the first locked tick after an outage only records it; phrases are `BarIndex / 4` and `/ 8` from where tracking began, not detected musical sections). Unlocked, phrases keep coming on a timer of 16 / 32 beats at the last tempo heard (0.5 s a beat if none), so a layer waiting for one is never stranded. `AlignedStepCounter` steps on beat 1 of the bar and every *count* beats from there; with no lock it falls back to a timer at the last tempo; with a lock that publishes no beat position it counts plain beats. `StepClock.Due(…, barAligned)` opts in (default false = original); the path exposes it as `BarAligned` (Beat timing only).

*Events.* `PathRunner.Events` (`Wrapped`, `Reversed`, `SegmentStarted`) is what the cursor did on the last tick: a Forward/Reverse head completing the route, a Ping-Pong head turning (SegmentStarted when it turns back to the start), a call-and-response cycle beginning again. A change in how many nodes are present is a relocation and raises nothing. Note that a stepped Ping-Pong over two nodes reads 0, 1, 0, 1 and never reports a turn.

*Spider choreography on an event.* `SpiderChoreographySettings.StartOn` — **Immediately** (default; the original code path, byte-identical), **PhraseBoundary**, **PathWrapped**, **PathReversed**, **PathSegmentStarted**. The machine is not restructured: it gains `AwaitingStart` (true from the moment a plan is generated until its first step). While the engine sees that flag and the chosen event has not arrived, it takes no step and writes dark lenses; the arms hold where they are, so no movement is introduced (hold and release-ease protections and the arm limits are the machine's own). The step clock is still read every tick; a step that falls due while waiting is dropped, and the first one after the event begins the execution. The event is latched until a step falls due. Path events reach the Spiders one tick after the path produced them (the path runs after the Spider block). A path event waits only while a path is playing with at least one node present; otherwise the choreography behaves as Immediately, so the Spiders are never left dark for good.

*Diagnostics* now also carry `Gesture` and a per-node `Marker` (+1 / −1 where the gesture has a lead: one for a wave, two mirrored leads for the symmetric gestures, one per active region for call and response).
**Validation status (2026-11-04).** Validated by tests and in the running Studio: routes, gestures, clock additions, events, Spider hold, diagnostics, determinism, Stage guards. Implemented but physically unvalidated: how any route or gesture looks and reads on the rig, bar-aligned stepping and phrase events against the live beat tracker, and the held-Spider appearance. Deferred: a generative planner, per-node span, cross-fade on handover. Known limitations: phrases are bar-count-derived, not detected; a stepped Ping-Pong over two nodes never reports a turn; the room budget is untouched and uncalibrated. See `Planning/Aurora-Pre-Composition-Director-Baseline.md`.

*Not in M1.* No generative variation, no randomness (it draws nothing from any stream), no phrase clock, no Studio editor for the path settings (the profile picker selects it; edits to other Motion controls preserve it), no change to `StepCounter`.

*Physical assumptions, unverified:* (P1) bar zone 0 is the end nearest WL and WL→WR reads as one direction; (P2) spacing is even enough that one node per step reads as constant speed — the washes are metres apart, the bar's zones are not; (P3) a bar zone at Stage's bar level looks comparable to a wash at its level; (P4) wall washes and the curtain read as one path; (P6) the uncalibrated RGB balance of bar and washes makes the same role look the same.

**Pixel Bar (M2):**

`MotionProfile.PixelBar` (`PixelBarSettings`) decides what the bar's eight zones show: a **Base** with at most one **Animation** over it. Null says nothing and Stage's solid colour stands. Stage still decides whether the bar is lit and how bright; Motion writes only `SegmentColors` (exactly eight colours), never UV, strobe or the master dimmer, never activates a fixture Stage left inactive, and runs before intensity modulation. It reads the live blended palette each tick. Code: `Engines/PixelBarPatterns.cs` (pure geometry and the composition), `Engines/PixelBarRunner.cs` (the animation's state), `Catalog/PixelBarPresets.cs`.

*Base.* `Off`, `Solid`, or a two- or three-colour `Gradient` whose anchors are palette roles (`RoleA` null = the colour Stage rolled for the look). `Blend` is HSV (default; shortest hue path, keeps a saturated palette vivid) or RGB. `SpreadZones` is the span of the anchors: static, an open ramp A at zone 0 to the last anchor at zone `Spread − 1`; drifting, the period of a seamless A→B→(C→)A cycle; 0 is one colour across the bar. `DriftSeconds` (0 = static) moves it on the **wall clock**, Forward, Reverse or PingPong, deliberately not beat-locked; a drifting gradient is the travelling wave. `Level` scales it toward black.

*Animation.* One parametric runner: `Heads` (1–4, spaced evenly), `Width`, `Decay` (steps; below 1 it fades inside a step so a pulse can breathe), `Occupancy` (`Head`, `Build`, `BuildRelease`), a traversal and a colour (`Primary`, `Secondary`, `Accent`, `Dark`) at a `Strength`. Per zone, `out = Lerp(base, X, heat × Strength)`; where heat is zero the base shows, so the background stays visible. The named looks (Chase, Comet, Ripple, Crossing, Alternating, Alternating Ends, Build & Release, Scatter, Sparkle, Shuffle Fill, Pulse) are **presets over these parameters** (`PixelBarPresets`), not separate algorithms.

*Traversal.* `Order` — `Sequential`, `Random` (never the zone it just left), `RandomWalk` (one zone either way, bouncing), `Shuffle` (a bag of all eight, then reshuffle) or `AlternatingEnds` (1→8→2→7→3→6→4→5; its own sequence, not PingPong or Opposed) — with `Direction` (Forward, Reverse, PingPong), `Mirror` (zone i and 7 − i together; Forward runs outside → inside) and `Opposed` (every second head runs the other way; two heads cross). `Normalize` removes combinations with no defined look (a build has one head, no random order, no bounce).

*Clock.* `Timing`/`StepBeats`/`StepBars`/`StepSeconds` on the shared `MusicalClock` through the runner's own `StepClock`, with the usual fallback to the last-heard tempo. `Motion` is `Stepped` (the cursor jumps) or `Smooth` (it glides and arrives on the step). Random choices come from a `Random` seeded from the engine's own, drawn only when a stochastic order is used.

When `Source` is `None`, MotionEngine does not touch dimmer values — StageEngine owns them.

A **wash choreography** likewise does not raise the dimmer of the fixtures it lights: a lit wash keeps (at most) the level the composition and any in-flight blend arrived at. Fixtures a pattern darkens are switched off (`IsActive = false`, `Dimmer = 0`).


### Motion presence — `MotionCue` (S3, implemented 2026-11-02)

**Contract.** `MotionEngine.Evolve(..., StageProfile? stage = null, MotionCue cue = default)`. A `MotionCue` is an immutable value with one field, `Presence` in 0..1: 1 shows Motion's gestures as authored, 0 shows the composition Stage (and the Pixel Bar's own Base) made without them. `default(MotionCue)` is full presence, so an omitted cue — and `ShowDirector`, which passes `MotionCue.Full` — behaves byte-for-byte as before. Out-of-range values are clamped; NaN reads as full. A cue has no clock, easing or randomness: whatever ramps it owns the timing. **Nothing ramps it yet** (the Conductor is future work); the tests drive ramps themselves.

**Presence controls visibility, not state.** Every runner, clock and random stream advances exactly as at full presence, so raising presence reveals a gesture mid-flight instead of restarting it, and a varying cue consumes no extra random numbers. A change of *profile* still follows the existing rules (the Pixel Bar and path runners reset when their gesture is absent from the new profile) — which is why an exit-to-neutral, swap, entry-from-neutral sequence is needed to change gestures smoothly.

**Presence is not one multiplication.** Each consumer has its own "no gesture" state:

| Consumer | At presence 0 | Between | Notes |
|---|---|---|---|
| Pixel Bar animation | the Base (gradient intact) | animation strength × presence — `zone(p) = Lerp(base, zone(1), p)` | A path that names bar zones still suppresses the bar's own animation (one writer per zone); fading the path does not bring the animation back |
| Spatial path — washes | Stage's composed level and colour; no Dark cut | node factor moved toward 1: `1 − p·(1 − heat)`; colour `Lerp(stage, wave, p)` | The Dark-background suppression applies only when the factor is truly 0, i.e. full presence |
| Spatial path — bar zones | the bar as the Base left it, or Stage's solid colour when there is no Base | `Lerp(neutral, path result, p)` for every zone, path-named or not | At presence 0 the bar is left untouched |
| Wash choreography | Stage's composed level and colour — **not** Stage's Min | `factor = 1 − p·(1 − factor)` | A complete-darkness factor suppresses only at full presence; the result never exceeds Stage's level |
| Intensity modulation | unmodulated | depth × presence; waveform and phase untouched | Suppression is on/off: its dark phase becomes `Dimmer × (1 − p)` below full presence |
| Spiders (lens animation, choreography, movement) | **not covered** — ignore the cue | — | Needs its own treatment: lens colour cross-fade and arm-movement ease |

**What smooths and what does not** (`MotionCueTransitionTests`, a 2 s external ramp out, swap while invisible, 2 s ramp in; the same swap with no cue measured alongside; step = largest one-frame change):

| Transition | Abrupt step (no cue) | Step at the swap (cued) |
|---|---|---|
| Pixel Bar animation → base | 0.60 | 0.000 |
| Base → animation | 0.60 | 0.000 |
| Path → base (washes, bar) | 0.60 | 0.000 |
| Base → path | 0.50 | 0.000 |
| Wash choreography → steady Stage | 0.60 | 0.000 |
| Modulation → unmodulated | 0.19 | 0.000 |
| Path → a different path | 1.00 | 0.000 |

**Known limitations.** (1) Presence hides a gesture; it does not smooth what the gesture does while visible — a path moving colour along its gradient steps a wash by up to half a channel, and a beat-driven path hops by design, at any presence short of low. (2) The Pixel Bar *Base*, a Spider scene, and any difference between two profiles' non-gesture settings are not hidden by presence. (3) `PathDiagnostics` reports the wave itself, not the faded result. (4) Spiders. (5) Nothing schedules a ramp.
**Who supplies the cue (S4a).** The `Conductor` (Specs/Show/01-Architecture.md, "Conductor") ramps presence 1 → 0, swaps the Motion profile while presence is 0, then ramps 0 → 1; a Vibe without a Character, or one whose Conductor is suspended or faulted, gets full presence as before. Motion's runners run on unscaled time while the Conductor runs on show time.
**Trying a Character (S4b).** `ProfileOverrides.Character` puts an experimental Character (from `ExperimentalCharacters`, not the Vibe catalogue) on the active Vibe without changing Phase or Vibe. It is validated like any Character, is a selection rather than one of the five engine overrides (it does not count in `HasAny`, does not suspend the Conductor, and survives `ClearProfileOverrides`), and is removed only by setting it to null. Studio's Conductor strip drives it (Specs/UI/05-Pages.md).
**Stage and Color compositions (S5a).** A Character may also execute Stage and/or Color (`Character.Executes`). Their changes become effective only through the layer's own look cycle, so a composition's gesture waits for them; the Conductor reports the steps (selected, planned, looks generated, looks becoming active, motion entering, established) and never starts a blend of its own to hurry them. Motion's modulation limits come from the Stage look actually on stage (the stricter of two during a blend). See Specs/Show/01-Architecture.md, "Conductor".
**Look scheduling (S5b).** `TransitionEngine.SecondsToNextBlend(profile)` is a read-only estimate (show-time seconds) of when a clock will next start a blend: exact for Timer, the fallback window for Music (an upper bound), unknown for Manual or when quiet-suppressed; while blending, the rest of the blend plus an interval. The Conductor uses it to wait for a close natural blend and otherwise ask for one controlled look transition (`ConductorPreferences.NaturalWaitSeconds`, default 30 s). See Specs/Show/01-Architecture.md.
**Algorithm:** deferred — see implementation

---

## EffectsEngine

**Purpose:** Produces UV, strobe, and laser output — continuous baseline behavior (part of the current look) plus Strobe's and Blackout's temporary operator-triggered overlays — and holds the operator's UV and Atmosphere target selections. Baseline laser content is not held here: it arrives each tick on `EffectsProfile`, the same as before, whether that profile came from the active Vibe or from an operator override (`Specs/03-Show.md`, "Laser").

**Profile:** `EffectsProfile`

**Inputs each tick:**
- `EffectsProfile` (from resolved vibe)
- `LiveEffectRequest` queue (operator triggers)
- Operator's `AtmosphereProfile` selection (`SetAtmosphereProfile`, held directly — not a `LiveEffectRequest`)
- `AudioSnapshot?`
- Current time

**Outputs:**
- UV intensity per Wash fixture `[0..1]`
- `StrobeProfile?` for the Wash-only strobe burst — refined 2026-09-27; no longer a bare intensity, see "Strobe" below
- `LaserIntent` per laser fixture
- `AtmosphereIntent` for the Haze fixture

**Key behaviors:**

*Baseline laser:* runs every tick for each laser the profile authors — `EffectsProfile.FrontLaser` and `EffectsProfile.BackLaser`, each a `LaserBehavior`. Continuous — it plays for as long as it is authored. A null behaviour leaves *that* fixture dark, independently of the other.

A `LaserBehavior` describes *movement*, not a frozen frame. Four modes — two that author one decision and hold it, and two that author a space of decisions and let the engine walk it:

- **Clip** — a named movie clip from `LaserContentCatalog`, advanced at an authored frame rate, played forward-looping, ping-ponging or once-and-hold.
- **Geometry** — a curated geometry pattern held for an authored duration then advanced, with named rotation / zoom / drift motion.
- **ClipShuffle** — a derived pool of clips (`Animated` = those with more than one frame, or `Everything`), one at a time, each for a rolled whole number of its own loops at a rolled frame rate and in a rolled colour from an authored pool. Added 2026-09-30.
- **GeometryShuffle** — an authored pool of named shapes, one at a time, for a rolled hold, in a rolled colour, with the bank's own authored rotation / zoom / drift.

Clip, rate and colour move **together, on one clock**: a new selection arrives already at its new rate and in its new colour. The unit of a clip selection is the **loop**, never the second, so a clip always ends on a frame it was drawn to end on. Playback style and motion are **never rolled** — both come off the authored content. The reasoning behind each of those is in `Specs/07-Profiles.md`, "The shuffle modes".

A `LaserBehavior` is one `LaserBankBehavior` per bank: `BankA`, and a `BankB` that is null — dark — unless the author composed something onto it. Each bank picks its own mode, content, motion and colour; nothing derives one bank from the other. Both banks project through one scanner and one aperture, so a second bank layers rather than covers, and it earns its place only in a composed scene (a clip drawn to stand on another) or two shapes meant to read together. See `Specs/07-Profiles.md`, "One bank by default".

A bank whose content cannot be resolved goes dark on its own. Bank A failing produces no `LaserIntent` at all — a fixture whose projection is dark has nothing worth sending, whatever bank B says.

Playback is a pure function of elapsed time, not an accumulator: EffectsEngine stores the active behaviour and the moment it became active, and derives the frame or pattern index from `now - startedAt`. Changing behaviour — a new vibe, a new profile override — restarts the content from its first frame. Behaviours are compared by value, so re-pushing an identical behaviour every tick does not pin playback to the first frame. This keeps laser output deterministic and testable at an exact timestamp, and means a dropped or long tick cannot desynchronise the animation.

In a shuffle mode the **current selection** — which clip or shape, in which colour, at which rate, and when it started — is the one piece of laser state that is not derived from the clock, because a roll is by definition not a function of time. It is also the smallest piece that could be: position *within* a selection is still pure elapsed-since-selection, so the guarantee above survives intact for everything the room actually watches. Only a re-roll can be delayed, by at most one tick, and a new selection is dated from the tick that noticed the old one expire rather than from the ideal boundary — a selection therefore runs its budget plus under one tick of slack.

**One playhead per laser.** That behaviour-and-timestamp pair — plus a per-bank selection for the shuffle modes — is held separately for the front and back fixtures, because the clock is as per-fixture as the content is: a shared timestamp would lock two different clips into lockstep, and re-authoring one laser would restart the other's animation mid-stride. Each bank rolls on its own, so two shuffling banks on one fixture do not change content in step. Re-authoring a behaviour clears its selections along with its clock, so a re-pushed shuffle starts fresh rather than finishing the previous selection. Tracking runs before the blackout gate and for both lasers every tick, so a behaviour authored while the room is dark still resumes afterwards from where its own clock says rather than from frame one.

Laser playback follows the wall clock, not `SetTimeScale`. Time scaling exists to rehearse look transitions; it does not slow the fixture's own animation.

**Laser has no temporary overlay any more — removed 2026-10-02.** Through 2026-10-01 a momentary burst (`TriggerEffect(LiveEffectType.Laser)`, a fixed fast-cycling geometry pattern on its own shared playhead, replacing both lasers' baselines for a fixed duration) existed alongside the baseline described above. It was retired once `EffectsProfiles.All` grew real baseline content (Front/Back Laser Clips): a picker over that catalog picks a *continuous look*, which is baseline-shaped, not burst-shaped, so Live's Laser card now sets the baseline directly through `IShowService.SetProfileOverrides` (`ProfileOverrides.Effects`) rather than enqueueing a `LiveEffectRequest`. `LiveEffectType.Laser` is gone from the enum along with it. Baseline laser is therefore the *only* laser concept left in EffectsEngine — there is no second, time-limited laser behaviour anywhere in this engine.

**UV and Strobe triggers are not gated per `EffectsProfile`.** They used to be — `StrobeAllowed`/`UVAllowed`/`LaserAllowed` booleans, removed along with the profiles that carried them (`Specs/07-Profiles.md`, "Catalog baseline"); Laser's own flag applied to its old trigger, which no longer exists. The re-trigger cooldowns went the same way on 2026-09-30, for the same reason — a swallowed trigger is indistinguishable from a broken button to someone standing in the room. The operator can always reach Strobe from Live, and only blackout suppresses a request now. Baseline laser was never gated by any of this — it is gated solely by whether a behaviour is authored, on whichever `EffectsProfile` is currently resolved (Vibe or operator override), which is unchanged by any of the above.

*Laser fixtures are not stage-gated.* `StageProfile` has no laser group, so laser fixtures never appear in a look's active set. When `ShowDirector` applies effects it must set laser intent from EffectsEngine alone — activating the fixture when a `LaserIntent` exists for *its own slot* and darkening it when one does not. Gating lasers on stage activity silently discards all baseline laser output.

`ShowDirector.SlotOf` resolves fixture → slot by `Placement.Zone`: the backdrop laser is the back one, anything else is the front one. Keyed on mount zone rather than on fixture name, address or list position, because all three are editable without the fixture moving — a re-addressed laser must not start projecting the other one's content. Anything with no recorded placement falls to the front slot, so it still projects rather than going silently dark.

*Blackout:* `TriggerEffect(Blackout)` suppresses all EffectsEngine output and drives `ShowDirector` to emit a minimal-intensity `RigIntent` for the duration. Show resumes automatically after decay. No page currently calls this — Aurora.UI's Crown gained a persistent, operator-armed Blackout toggle (`Specs/UI/02-Shell.md`, "Blackout toggle") that needs to win over Rig-page Manual overrides too, which this five-second Show-layer burst cannot do: it only shapes `RigIntent`, and Manual is merged in after `IShowService.Tick` returns. The Crown toggle is therefore session state in `AuroraSessionService`, enforced after that merge, not a call through this path. This effect type remains internally exercised (`Aurora.Show.Tests` uses the `AddSeconds` overflow on `DateTimeOffset.MaxValue` as a fault-injection seam) but is otherwise unreached from the UI — worth a decision on whether to retire it, tracked in `BACKLOG.md`.

*UV:* a held, fading target — closed 2026-10-01, replacing the sustained-toggle shape this line used to describe. UV left `LiveEffectType` and the `TriggerEffect` queue entirely: `IShowService.SetUvProfile(UvProfile?)` replaces the target directly (null = off), and `EffectsEngine.Apply` fades the fixture's actual intensity toward it over a fixed ~1s, linearly, rather than snapping — detected by value, so re-pushing an unchanged target does not restart the fade, and picking a different one mid-fade retargets from wherever the old fade was heading. Not gated per `EffectsProfile`; see above.

*UV and the Pixel Bar (M4, 2026-10-26):* UV stays name-based — `UvProfile.FixtureNames` — so the Pixel Bar takes UV exactly as a wash does, with no Pixel Bar code path: `EffectsComposer.Apply` adds the profile's intensity to whatever Stage and Motion produced (lighting a bar Stage left dark, budget-exempt like any show-dark UV), fading with the same From/To progress. Two additions, both generic. (1) `UvProfile.UvOnlyNames` marks fixtures that carry only UV while the profile is lit (Studio exposes it as one global **UV Only** applying to every selected fixture; the engine stays per-name): their `Color` and every `SegmentColors` entry fade to black (Motion's animation cannot show through; it runs *before* Effects, which replaces the zones it was handed) and the master dimmer rises to full, so the UV level is the profile's own rather than Stage's. Empty for every pre-bar profile. (2) A fixture Effects is lighting has `SegmentUv` cleared, so the renderer's `SegmentUv[i] ?? UV` can never override the profile's intensity. Catalog: **Pixel Bar UV** (the bar alone, UV Only) and **Full Room UV** (all six washes and the bar, UV Only; Spot and Spiders still go dark). The earlier wash profiles (Backdrop, T-Bar, Washes Glow) are additive, UV Only off. Precedence is unchanged and now pinned by tests: Blackout (replaces every fixture) > UV takeover/UV-only > Motion zones > Stage level; the session's Manual overrides still replace a fixture's final intent after Effects, and Blackout after them. White strobe still reaches Washes only. Lasers are separate and compose independently of UV. Not measured: how much UV the LW2418 produces at a given level, or how the curtain fluoresces.

*Strobe:* refined 2026-09-27 — a momentary burst, the opposite shape from UV's toggle: `TriggerEffect(Strobe)` fires once per trigger and self-expires after that trigger's own `StrobeProfile.Duration`, sampled once and never resampled mid-burst — an edit made while one is running does not retroactively change it, the same rule UV's own sampling follows. A *second trigger* does take over, though: it replaces the profile and re-dates the expiry from that moment, which is what makes the re-trigger visible instead of silently dropped. A trigger carrying no profile falls back to a fixed default rather than going dark, so Live's button keeps working before it grows its own picker. Wash-only by design, deliberately narrower than the hardware allows — Spider has a real strobe channel too (`Specs/Fixtures/Betopper-LPC1218-Extraction.md` for Wash's CH8; the LM80 spec for Spider's CH4), but this effect does not reach it; `ShowDirector.ApplyEffects` is what enforces the restriction, not this engine. `StrobeProfile.Color` decides how it lands on a Wash fixture: `CurrentColor` merges the Speed-mapped channel value onto whichever washes Stage or UV already lit, invisible if they are dark — the one behaviour this effect had before `StrobeProfile` existed (`BACKLOG.md`, "Strobe doesn't punch through a dark Stage"); `White` force-activates every Wash fixture to full white for the burst's duration, a brief overlay that wins over whatever Stage or UV chose — and is what actually fixes that gap.

*Atmosphere:* refined 2026-09-27, fade added 2026-10-02 — held directly, not toggled and not queued. `SetAtmosphereProfile(id)`/`PreviewAtmosphereProfile` replace the held *target* immediately, and `EffectsEngine.Apply` fades Pump and Fan toward it over a fixed ~1s, linearly, the same shape and duration `UvProfile`'s fade uses — rather than restating the target unchanged the instant it is picked. `ShowStatus.AtmosphereProfileId` still reports the target, not the mid-fade blend, so the Fog/Haze card's picker and pill reflect the operator's choice immediately even while the room-facing number is still easing toward it. No cooldown, no `EffectsProfile` gating, and no *artistic* computation of any kind — the fade is arithmetic on the operator's own two numbers, not a decision about what they should be, and it does not reopen "there is no atmosphere engine" (`Specs/03-Show.md`, "Atmosphere"). See also `Specs/07-Profiles.md`, "AtmosphereProfile — a catalog with no per-Vibe binding".

**Algorithm:** deferred — see implementation
