# Aurora — Show

## Purpose

Aurora.Show owns the runtime behavior of the lighting system.

Its responsibility is to continuously generate and evolve semantic lighting behavior for the current session.

Aurora.Show:
- owns the Phase and Vibe catalog and engine profile libraries,
- resolves profiles internally from the active Phase and Vibe,
- interprets audio when required by active profiles,
- generates and transitions between looks,
- applies motion evolution,
- manages live effect overlays and effect transitions,
- and produces `RigIntent`.

Aurora.Show does not:
- render fixture payloads,
- know DMX channels,
- know hardware transport details,
- or write DMX bytes.

Aurora.Show is synchronous logic executed on the UI thread.

---

## Show Runtime Model

Aurora.Show continuously evolves the current visual state of the rig.

The runtime model is:

```text
Selected Party Phase
    → available Vibes

Selected Vibe
    → resolved engine profiles (internal to ShowDirector)

Operator effect requests
    → temporary effect overlays

Engine profiles
    → constrain engine behavior

Aurora.Show
    → generates and evolves looks

Look
    → semantic RigIntent
```

Aurora.Show owns:
- active Phase and Vibe,
- current look,
- next look,
- transition state,
- active effects,
- and runtime motion progression.

Aurora.Show is the only layer that understands:
- visual pacing,
- emotional evolution,
- musical transitions,
- and show continuity.

Only one Vibe may be active at a time.

---

## Party Phase and Vibe Flow

The operator changes Party Phase and Vibe via `IShowService.SetPhase` and `IShowService.SetVibe`. Aurora.Show handles these as high-priority transition requests — not immediate hard state changes.

On a Vibe change:
- new Vibe's engine profiles are resolved internally
- the next look is generated using the new profiles
- a transition begins at the next valid trigger opportunity

On a Party Phase change:
- the available Vibes change
- Aurora.Show switches to the default Vibe for the new Phase
- profile resolution and transition follow the same path as a Vibe change

If the current Vibe is valid in the new Phase, Aurora.Show keeps it active. Otherwise it switches to the default Vibe for the new Phase.

---

## Profile Model

Each Vibe maps to exactly one profile per engine:

- Color Profile
- Stage Profile
- Motion Profile
- Transition Profile
- Effect Profile

Profiles constrain engine behavior — they define what an engine is allowed to produce for a given Vibe. Constraints are authored into profiles at design time; there is no separate runtime constraint layer.

ShowDirector resolves profiles internally from the active Phase and Vibe. During normal show operation Aurora.UI does not handle profile objects directly.

**Studio exception — session profile overrides:** Studio page is the single exception to this rule. It constructs profile records from operator input and passes them to `AuroraSessionService`, which holds them as session state and forwards them to `IShowService.SetProfileOverrides` before each tick. ShowDirector substitutes overridden profiles into engine execution in place of Vibe-resolved defaults. Engines with no active override continue to use their Vibe-resolved profile unchanged.

Session overrides are temporary and non-persistent. They are cleared only by explicit operator action or app restart — not by Phase or Vibe navigation. This is intentional: the operator may be tuning a profile while exploring Vibes and should not lose work on a phase change. Studio is responsible for clearing overrides when it is appropriate to do so.

---

## Engine Model

Aurora.Show is composed of five cooperating runtime engines, each driven by its profile:

| Engine | Profile | Owns |
|---|---|---|
| ColorEngine | ColorProfile | Palette generation — produces `ColorPalette { Primary, Secondary, Accent }` |
| StageEngine | StageProfile | Per-fixture activation, intensity, baseline/ceiling, coordination, and color-role weighting |
| MotionEngine | MotionProfile | Physical motion (Spider arm positions) and logical motion (chases, sweeps) |
| TransitionEngine | TransitionProfile | Look-change timing — timer-based or music-based |
| EffectsEngine | EffectsProfile | UV and strobe on Washes; baseline and temporary laser behavior |

Engines are internal to ShowDirector. Aurora.UI never accesses engines directly.

Engines produce immutable plan records each tick. ShowDirector assembles those plans into `RigIntent`.

---

## Color Model

ColorEngine generates a `ColorPalette { Primary, Secondary, Accent }` each look. By default the palette drifts continuously around the full color wheel — there is no authored starting hue; a profile may instead jump to an unpredictable hue anywhere on the wheel, at least a Hue Step from the last (`ColorProfile.Progression` — Drift or Random, always the whole wheel; see `Specs/07-Profiles.md`). All three colors are always populated and harmonically related per the active `ColorProfile`.

A profile's `Generation` chooses one of exactly two sources: **Procedural** (the seed-and-harmony generation above) or **Curated** (a hand-picked Primary/Secondary/Accent triple from a modest catalog, used exactly). The catalog flags which palettes give three distinct emitters on a Spider's single-RGBW lenses; selection never depends on Stage's participation or intensity, and Rig's renderers are unchanged. See `07-Profiles.md` (Curated Palettes).

```text
ColorEngine  →  ColorPalette { Primary, Secondary, Accent }
StageEngine  →  per-fixture activation, independent color-role weighting
Aurora.Rig   →  per-family emitter rendering (RGBLA / RGBL / RGBW)
```

Each fixture independently rolls its own `ColorWeights` (a weighted pick among Primary/Secondary/Accent) — there is no spatial distribution or group concept. A look where several fixtures should read as "paired" or "alternating" is authored by giving each fixture its own deliberate `ColorWeights` directly, not by any shared engine mechanism. Spider-shaped fixtures may instead author `LensRoles`, assigning each of the 8 lenses its own palette role.

Per-family physical rendering differences are handled entirely by Aurora.Rig renderers. ColorEngine produces `RgbColor` values; renderers translate them to RGBLA (Wash), RGBL (Spot), and RGBW (Spider) channels using hue-aware emitter routing. These are physics constraints, not palette decisions.

Laser color is not part of `ColorPalette`. Laser color is owned by EffectsEngine.

This is a hardware constraint, not a layering preference: laser diodes produce seven discrete colors and nothing between them, so a continuous palette hue has no meaningful laser equivalent. EffectsEngine names one of the fixture's colors via `LaserColorTreatment`; it never converts a `ColorPalette` entry into a laser color. See `Specs/Rig/07-Laser.md`.

### Fixture Rendering Characters

**Wash (RGBLA)** — the atmospheric color field. Lime and Amber emitters activate in specific hue zones, producing richer results than RGB alone. Tolerates the full saturation range — pastels and atmospheric colors work well.

**Spot (RGBL)** — single accent color for disco-ball reflection. Below roughly 0.6 saturation Spot loses punch. Receives `Accent` only — no multi-color distribution.

**Spider (RGBW)** — kinetic beam array. RGBW extraction eats desaturated inputs and converts them to near-white beams. High saturation (0.75+) produces vivid, legible, distinct beams per lens. Profile `Saturation` should reflect which fixtures the paired Vibe activates — high when Spiders are active.

---

## Look Model

A look is the target semantic composition of the rig at a transition point. A look may include fixture group activation, color distribution, intensity balance, target motion language, and baseline effect behavior.

Looks are not static scenes. Aurora continuously evolves around and between those target states through motion progression, chases, transitions, and active effects.

Look generation is influenced by active engine profiles, current runtime state, audio-derived triggers, elapsed time, and operator intervention.

Aurora.Show continuously manages:

```text
Current Look
    = currently expressed target semantic state

Next Look
    = target semantic state generated for the next transition

TransitionEngine
    = decides when transition begins
    = owns transition timing and progress

MotionEngine
    = drives continuous motion progression during both
      steady-state looks and active transitions

EffectsEngine
    = applies runtime effect behavior and overlays

ShowDirector
    = combines current look, next look, transition progress,
      motion progression, and active effects into RigIntent
```

MotionEngine does not independently generate looks. It continuously evolves motion state within the constraints of the current and next look.

---

## Transition Model

TransitionEngine owns look-change timing and runs two independent trigger streams:

**TimerTriggerStream** — fires after a randomised interval within the profile’s min/max range, independent of music.

**MusicTriggerStream** — fires on audio-derived events (beats, energy changes, transients) filtered by the active Transition Profile. Music-based transitions require `ShowContext.Audio` to be non-null; when audio is unavailable the system falls back to timer-driven behavior automatically.

A Transition Profile selects one trigger mode:
- **Timer** — timer only
- **Music** — music events only, with optional timer fallback if no valid music event arrives within the timer window
- **Manual** — only via `ForceNextLook()`

**Quiet suppression:**

TransitionEngine evaluates `QuietState` before any Music-mode trigger fires. **Timer profiles are not subject to it** (2026-10-31): a Timer profile is the mode that needs no music, and a quiet room is the normal state of an ambient Vibe, so a silent input must not freeze it. When `IsSilent` or `IsQuiet` is true, transitions are suppressed and the rig is guided toward dark or held state. `QuietState.Duration` prevents reaction to brief inter-beat dips — TransitionProfile specifies a minimum quiet duration threshold before suppression takes effect.

**Signal fallback hierarchy (Music trigger mode):**

When the Music trigger stream is active, TransitionEngine evaluates signals in this priority order:

```text
QuietState.IsSilent or IsQuiet
    → suppress transitions, fade toward dark or hold

RhythmReliability.Stable
    → beat/BPM signals drive transition timing

RhythmReliability.Approximate or TransientOnly
    → energy signals drive transition timing
      (transients, bass hits, energy rises)

Energy signals weak
    → timer drives transition timing
```

Timer is the last resort, not the first fallback.

**When a transition fires:**
1. ColorEngine and StageEngine generate plans for the next look
2. TransitionEngine begins a blend: progress `[0..1]` over the profile’s blend duration
3. ShowDirector interpolates between current and next look each tick
4. On blend complete: next look becomes current look; timer resets

**Independent Color and Stage cadences (M10).** Color and Stage are two layers, each with its own current and next look, its own blend clock and its own progress. By default — every pre-V1 catalog profile — they are *linked*: Stage rides Color's clock, one blend starts both, and the output is exactly what a single shared look produced. A Transition Profile may instead give Stage a cadence of its own (`StageCadence`): the profile's own trigger, interval and blend then schedule **Color alone**, and `StageCadence` schedules **Stage**, each in Timer, Music or Manual mode with its own blend duration — so Color might generate a palette every 20 s while Stage composes every 8 s. The same `TransitionEngine`, run once per layer on the same `AudioSnapshot`, schedules both; beat detection is the Audio layer's and is not repeated. *(Catalog V1: every Vibe binds a separate-cadence profile. The director starts in the linkage of its default Vibe, so the first override set or cleared does not force a spurious blend.)*

- **The merge.** Per tick, `ShowDirector` reads each layer once as a (from, to, progress) triple and builds a fixture's frame from those alone: activity and level from Stage, colour from Stage's rolled palette role resolved against Color's palette. While only one layer is blending the other is simply held; while both are, a Stage blend lands on whatever the Color blend is showing at that moment. When one blend event drives both (linked), colours are blended between the two looks' own colours directly, as they always were.
- **Evolution within a Vibe versus handover between Vibes.** Separate cadences govern evolution *within* a Vibe. A handover (Vibe, Phase or Next) forces a blend on both layers at once, each over its own blend duration, then each layer's own cadence resumes. Tuning the Color or Stage profile forces only that layer's blend while the cadences are separate (both, while linked).
- **Motion is on neither clock.** It keeps evolving through both layers' regenerations and blends; only the Spider-arm hold of a forced blend is shared — it is released when every forced blend has settled, not when the first one has.
- **The room budget** is evaluated last on the merged, Motion-composed, Effects-applied frame, so it sees every transient overlap of the two layers.

**ForceNextLook behavior:**
- When not transitioning: starts a new transition immediately
- When already transitioning: snaps current transition to completion, then starts a new transition

During a transition Aurora.Show simultaneously evolves color, intensity, fixture activation, motion, and effect state. Transitions are coordinated migrations between looks — not simple value interpolation.

Aurora.Show owns all transition state internally.

---

## Motion Evolution

Motion Engine continuously evolves runtime motion behavior.

Motion may include:
- Spider TiltA / TiltB evolution,
- sweep patterns,
- fixture-group chases,
- cross-fixture chase patterns,
- spider-lens chase patterns,
- wash-fixture chase patterns,
- and mixed-fixture motion behaviors.

Motion is not limited to physical fixture movement.

Motion Engine may also evolve:
- visual movement,
- rhythmic progression,
- fixture sequencing,
- and spatial energy flow across the rig.

Motion progression continues during both:
- steady-state looks,
- and active transitions.

---

## Music-Reactive Behavior

Aurora.Show consumes `AudioSnapshot` via `ShowContext.Audio` each tick. Whether and how audio is used depends on the active profiles.

Examples:
- timer-driven Transition Profiles ignore audio entirely
- music-reactive profiles use beat, percussion, energy, or transient signals
- calm Vibes react only weakly; peak-energy Vibes react aggressively

Audio acts as a timing signal, a modulation source, and a transition trigger source. It does not directly control fixtures.

`QuietState` is the first check on any audio-reactive path. A silent or quiet signal suppresses transitions and drives the rig toward dark or held state before any other audio signal is evaluated.

Aurora.Show degrades gracefully to timer-driven behavior when audio is unavailable. See `00-Stable-Truths` for the graceful degradation rule.

---

## Live Effects

Aurora.Show supports temporary live effect overlays, and holds a handful of operator-selected targets that are not temporary at all — UV, Atmosphere, and (as of 2026-10-02) baseline laser content all moved out of the temporary-overlay model into a held selection the show restates every tick; see below.

Examples of temporary overlays:
- strobe hits,
- calm-down suppression,
- Blackout.

Temporary overlays are:
- time-limited,
- triggered by the operator,
- layered on top of the currently running show state,
- and expire on their own; nothing stops one early.

Effect Profiles constrain Effects Engine behavior.

Active effects are runtime effect instances currently being applied by the Effects Engine.

### Laser

Baseline laser behavior is part of the current look. EffectsEngine assembles a `LaserIntent` for each laser fixture each tick based on the active `EffectsProfile`. This runs continuously — it is not a temporary overlay, and (unlike UV and Atmosphere below) it was never anything else: Laser never had a dedicated held-target field in EffectsEngine. It had a *second*, temporary concept layered on top — a momentary burst — until that was retired 2026-10-02; see "Laser's old burst" at the end of this section.

The two lasers are authored **separately**: `EffectsProfile.FrontLaser` and `EffectsProfile.BackLaser`, each a `LaserBehavior?` where null means that fixture stays dark. Nothing is derived from one to the other — a profile that wants them matched authors the same content twice. They are aimed at different surfaces from different throws, so the room gives no reason to couple them, and a mirroring rule would only have to be opted out of.

A `LaserBehavior` authors either **one decision held** (a named clip, or the curated geometry list walked in order) or **a space of decisions walked for it** — the two shuffle modes added 2026-09-30, where a pool of clips or shapes is re-rolled along with its colour and rate as one selection on one clock. Pools of clips are derived from the catalog; pools of shapes are authored by name. See `Specs/07-Profiles.md`, "The shuffle modes", for why each dimension is rolled or not.

Each laser also keeps its **own playback clock**. EffectsEngine holds one playhead per laser — the authored behaviour, the timestamp it became active, and a per-bank selection for the shuffle modes — because frame position is a pure function of elapsed time, and a shared timestamp would both lock two different clips into lockstep and restart one laser's animation whenever the other was re-authored. The current shuffle selection is the one piece of laser state that cannot be derived from the clock, since a roll is by definition not a function of time; position *within* a selection still is. `ShowDirector.ApplyEffects` selects each fixture's slot through `SlotOf`, which keys on `Placement.Zone`: the backdrop laser is the back one, anything else is the front one. Keyed on mount zone rather than fixture name or address, because those are editable without the fixture moving, and a re-addressed laser must not start projecting the other one's content.

**The operator reaches baseline laser content from Live, same as UV and Haze — but through a different mechanism.** UV and Atmosphere each got their own held-target field directly on `EffectsEngine` (`SetUvTarget`/`SetAtmosphere`), independent of the Vibe/profile system entirely. Laser's picker (`EffectsProfiles.All`'s Front/Back Laser Clips, Live's Laser card) does not: it pushes the picked `EffectsProfile` through `IShowService.SetProfileOverrides` — the same `ProfileOverrides.Effects` field Studio's Effects/Laser tab has always used — because baseline laser content was already part of that system before Live ever touched it. Live and Studio therefore share one baseline-laser selection, the same way a Studio-tuned Color or Stage override is visible from both pages. Switching the toggle OFF applies `Standard` (the catalog entry that authors neither laser), the same shape Haze's OFF applies `atmosphere.off`.

**Where laser knowledge lives.** Three layers, three different kinds of knowledge:

| Layer | Owns |
|---|---|
| Aurora.Rig | What the fixture can project — named clips, curated geometry, named motion levels, and the byte translation behind them (`LaserContentCatalog`, `LaserRenderer`) |
| Aurora.Show | Which content the show projects and how it moves — `LaserBehavior` on `EffectsProfile`, advanced by EffectsEngine |
| Aurora.UI | What the operator points at manually — Rig page controls that read the same catalog and push manual overrides, plus Live's and Studio's pickers over baseline `EffectsProfile`s |

Artistic laser choices belong to Show even though the operator can override them from the Rig page. A catalog of what the fixture is capable of is not an artistic choice and does not belong to Show.

**Laser's old burst — removed 2026-10-02.** Through 2026-10-01, EffectsEngine also carried a temporary laser overlay: an operator-triggered momentary burst (`TriggerEffect(LiveEffectType.Laser)`), a fixed fast-cycling geometry pattern on its own shared playhead, replacing both lasers' baselines for a fixed duration regardless of which was authored — a room-wide stab, not per-laser, the same reasoning Blackout uses for being a global Crown control rather than a per-Vibe permission. It was retired once the catalog grew real baseline content worth picking (Front/Back Laser Clips): a picker over that content picks a continuous look, which is baseline-shaped, not burst-shaped, so there was no longer a case for keeping a separate temporary concept around. `LiveEffectType.Laser` is gone from the enum along with it; baseline is the only laser concept EffectsEngine has now.

Operator-triggered effect actions may temporarily override or augment the active Effect Profile resolved by ShowDirector.

Aurora.Show owns:
- effect timing,
- effect decay,
- and interaction between simultaneous effects.

It does **not** rate-limit re-triggering. Operator-triggered effects have no cooldown; see `Specs/07-Profiles.md`, "Baseline vs. Temporary". `TransitionProfile`'s `MusicTrigger.Cooldown` is a separate concept — it rate-limits an automatic trigger, where no one is watching for a response.

Effects do not permanently replace the current look.

---

## Atmosphere

*Ruled 2026-09-26, ownership refined 2026-09-27; implemented in Aurora.Show and driven from Live's
Fog/Haze card (`Specs/08-UI.md`, "Effects"). Design and rationale: `Specs/05-Rig.md`, "Atmosphere is a
fifth fixture family". What is still outstanding is the room, not the code — the profile values are
uncommissioned placeholders; see `BACKLOG.md`, "Commission the hazer".*

Aurora.Show carries the haze level into `RigIntent`. It does not decide it.

**There is no atmosphere engine, and there must not be one.** No Vibe and no Party Phase authors a haze
level. The operator selects a named profile — a pump-and-fan pair — and it holds until they select
another. `EffectsEngine` holds that selection and re-emits it as an `AtmosphereIntent` on the `Haze`
fixture every tick — the same engine, and the same held-target shape, it already uses for `UvProfile`
(`Specs/Show/03-Engines.md`, "EffectsEngine"). This is a storage role, not a decision: nothing about
"there is no atmosphere engine" changes by putting the value on an *existing* engine rather than on
`ShowDirector` directly, since `EffectsEngine` performs no artistic computation on it either — the one
thing it computes is the cosmetic fade below, which is arithmetic on the operator's own two numbers,
not a decision about what they should be.

The reason is that the correct level tracks *how guests are reacting to the haze in the room*, which is
not a function of the music and is the one input Aurora cannot sense (the DMX link is output-only —
`Specs/Fixtures/Antari-Z-350-Extraction.md`, §10). The operator is the feedback path. This follows the
Effects decoupling — effects are operator instruments, not vibe-authored permissions — rather than the
Color/Stage/Motion profile model.

**Why Show carries it at all, rather than Aurora.UI writing to Rig directly.** `RigIntent` is the only
input Aurora.Rig accepts, and the layer model does not allow UI to reach past Show. Show is also where
the value must be restated each tick, because `FixtureIntent` fields are current-tick instructions and
the renderers hold no memory. This is the same contract `Color` has: Show re-emits the previous colour
on every tick to maintain a look, and it re-emits the current haze target the same way.

**A sustained target, never an impulse.** The room integrates haze over minutes, so the pump level is a
Party Phase-timescale value and must never be *driven* at musical rates — no beat modulation, no chase,
no automatic transition ramp sweeping it toward a per-phase target. Nothing in Show may decide a new
value except the operator's own selection. Fan level is the only atmosphere parameter physically free to
move faster, and nothing currently moves it that way either.

**The operator's own two numbers may fade cosmetically — closed 2026-10-02.** `EffectsEngine` smooths
Pump and Fan toward whichever profile was just selected over a fixed ~1s, linearly, instead of snapping
the byte — the same shape `UvProfile`'s fade has, for the same reason: it is nicer to look at on a
readout, not a correction to anything that looked wrong in the room. This is not the "transition ramp"
ruled out above: that line is about an *engine* sweeping the value toward a target it decided on its
own (a per-phase target, a beat), which still cannot happen. A fixed, operator-triggered glide between
two values the operator themselves chose is a different thing — it changes how the *number* moves
between two clicks, never what the room does, since the room's own multi-minute integration swamps a
one-second software fade either way. `EffectsEngine.SetAtmosphere`/`PreviewAtmosphere` still replace the
*target* immediately; only the room-facing output eases toward it.

**What Show deliberately does not hold.** No rate limit, no density ceiling, no per-phase target. All
three were designed and dropped: a discrete profile selector makes a beat-rate sweep unrepresentable for
free, and the profiles *are* the commissioned numbers, so `High` is the ceiling. Do not rebuild them.

**Blackout closes the pump.** The Crown's global Blackout means everything stops producing light *or*
haze. It cannot clear air already in the room, so the visible result is a fade over minutes — the UI
owns communicating that distinction (`Specs/08-UI.md`).

**Profile state is held by `EffectsEngine` and survives Phase and Vibe navigation**, for the same reason Studio's
session overrides do: it reflects the room, not the music. It is cleared only by explicit operator
action.

---

## Runtime Inputs

Each tick the App Host calls `IShowService.Tick(ShowContext)` where `ShowContext` carries:
- `Now` — current tick time
- `Audio` — latest `AudioSnapshot`, or null if unavailable or stale

Operator actions arrive as separate `IShowService` calls between ticks:
- `SetPhase(phase)`
- `SetVibe(vibeId)`
- `TriggerEffect(request)`
- `ForceNextLook()`
- `SetAtmosphereProfile(id)` — see "Atmosphere" below

Aurora.Show does not pull information from other services directly.

---


## Room Brightness Budget

**Status: mechanism complete; not operationally calibrated.** The estimation and enforcement are implemented and tested. Every weight is a provisional placeholder: fixture contributions have not been measured on the rig and the ceiling has not been tuned for the room. A budget running on the defaults must not be described as calibrated.

A **maximum**, not a target: `StageProfile.Budget` (`RoomBrightnessBudget`) caps the estimated combined brightness of the final output. It never raises anything, so natural fluctuation, build/release and complete darkness all remain possible, and fewer lit fixtures never make the rest brighter.

**Ownership and placement.** Stage *owns* the configuration (the ceiling and the fixture weights, in its profile). **ShowDirector evaluates it, once, last** — after Stage, Color and Motion have composed the output and after Effects have been applied — in `RoomBudgetEnforcer` (`Show/RoomBrightness.cs`), and what it returns is what reaches Rig. Stage and Motion contain no budget logic and Motion never compensates for it. The budget is read live every tick and is deliberately not part of a *look*: changing it does not regenerate Stage's choices or force a blend. The catalog ships no budget (`null`), and `Enabled` defaults to false, so existing output is unchanged until it is switched on; the shipped default ceiling is verified not to clamp any of the 32 Vibes even in the worst case.

**The estimate** (`RoomBrightnessModel`) is a weighted approximation, not photometry and not the sum of dimmer percentages. *(Pixel Bar, M1: it is governed too. It counts zone by zone from its eight `SegmentColors` (or `Color`), each zone an eighth of its weight, plus a UV share per zone from `SegmentUv` or the fixture-wide `UV`; a dark zone counts nothing and one lit zone an eighth of a solid bar. Its weight is the provisional `PixelBarWeight`, 2.0 - the ratio of LED count to a wash (24 × 18 W against 12 × 18 W), never compared on the rig. Because the estimate is divided by the rig's total governed weight, making the bar governed adds 2.0 to the denominator and so lowers every estimate, even with the bar dark, for any profile that enables a budget; no catalog Stage profile does, so no vanilla Vibe changes, and a tuned profile can set the weight to 0 to restore the old normalisation.)* A Wash, Spot or Spider contributes `weight × master dimmer × light carried by its colours`, where a colour's light is a Rec. 709 weighting of red, green and blue (a blue wash counts for far less than a white or green one). A Spider is counted per lens — an eighth of its weight each — so a fixture with every lens dark contributes exactly zero however its arms move, and half its lenses lit contributes about half. A wash's UV adds `UvWeight` of its own weight at full UV. Inactive, zero-dimmer and black fixtures contribute zero. Contributions are summed and divided by the rig's total weight, so the ceiling reads as a fraction of the whole rig at full white. Lasers and haze are outside the model and are never scaled. Default weights (provisional): Wash 1.0, Spot 0.6, Spider 1.2, UV 0.15; any fixture can override its family weight by name.

**Enforcement.** If the estimate exceeds the ceiling, every counted fixture's master dimmer is multiplied by `ceiling ÷ estimate` — one factor for all, which keeps relative balance, colours, choreography, Motion suppression (an inactive fixture stays inactive; a suppressed Spider stays active but dark with its arms under Motion) and Stage-disabled fixtures exactly as they were; individual ceilings can only be reduced further, and no "saved" budget is redistributed. The factor is computed from the composed output each tick, never from the previous scaled output, so it cannot feed back on itself. It drops at once (the ceiling is never exceeded) and eases back to 1 over `ReleaseSeconds`, so a fixture switching off does not make the rest leap brighter; in steady state under the ceiling the output is exactly what was composed.

**Effects precedence — the exemptions, stated.** The budget sees the final output including effects, with three explicit exceptions, each tested rather than left to pipeline order: (1) **fixtures a manual effect forces** — a white strobe burst, and UV lighting a wash Stage left dark — are the operator's light, not the show's, and are neither counted nor scaled; (2) a fixture carrying a **raw-channel override** is ignored (the renderer ignores its dimmer); (3) **lasers and haze** are outside the model. A *current-colour* strobe merges onto show-lit washes and is budgeted with them (its speed is untouched), and UV riding a wash the show lit shares that wash's master dimmer, so it is reduced with it. Blackout needs no exemption: it is already all dark.

`ShowStatus.RoomBrightness` reports the pre-budget estimate and `ShowStatus.BudgetScale` the factor applied, for tuning.

**Calibration (outstanding).** Operationally calibrated means: fixture contributions measured or judged on the physical rig, the ceiling tuned for the actual room, and representative combinations of washes, Spiders and Spot validated. Until then the budget is a working mechanism with placeholder numbers.

---
## Show Output

Aurora.Show produces `RigIntent`.

`RigIntent` is the semantic description of what the rig should express.

It may contain:
- fixture activity,
- semantic color,
- semantic intensity,
- semantic strobe,
- semantic motion,
- UV behavior,
- semantic laser intent (dual-bank content, transform, color, and drawing controls),
- and semantic atmosphere intent — pump and fan as fractions.

Aurora.Show does not produce:
- DMX bytes,
- fixture channel layouts,
- or hardware payloads.

Aurora.Rig consumes `RigIntent` and produces `RigFrame`.

---

## Show-Owned State

Aurora.Show internally owns:
- active Phase and Vibe selection,
- resolved engine profiles,
- current look,
- next look,
- transition state,
- active effects,
- runtime motion progression,
- runtime pacing state,
- and the operator's current atmosphere profile selection.

Aurora.Show does not own:
- fixture payloads,
- DMX universes,
- preview rendering,
- or audio capture state.

---

## Failure and Recovery

Aurora.Show must continue producing coherent `RigIntent` under degraded conditions. Missing audio falls back to timer-driven behavior. Invalid transition triggers are skipped. Internal engine failures remain isolated and do not collapse the show pipeline.

See `02-Architecture` Failure Philosophy for the system-wide degradation model.

---

## Detail Specs

- `Specs/Show/01-Architecture.md` — public API (`IShowService`, `ShowStatus`, `LiveEffectRequest`), component map, per-tick data flow
- `Specs/Show/02-Models.md` — internal types: `ColorLook`, `StageLook`, `StageComposition`, `StageFixtureState`, `ShowDirector` state
- `Specs/Show/03-Engines.md` — engine responsibilities, profiles, inputs/outputs, key behaviors

---

## Non-Goals

Aurora.Show is not a cue sequencer, a timeline engine, a fixture renderer, a DMX engine, or a hardware abstraction layer.

Aurora.Show exists to orchestrate semantic runtime lighting behavior for Aurora’s fixed rig and performance workflow.