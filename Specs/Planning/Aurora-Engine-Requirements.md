# Aurora — Engine Requirements

**Status:** Architecture reviewed; the six open operator decisions raised during review are resolved and incorporated below (see §11). Not yet implementation-authorized — see `Specs/Planning/Aurora-Engine-Implementation-Plan.md`.  
**Scope:** Color, Stage, Motion, Transition, Effects, ShowDirector, and Studio authoring.  
**Companion references:** `Specs/Planning/Aurora-Fixture-Creative-Capability-Matrix.md`, `Specs/Planning/Aurora-Fixture-Capability-Gap-Assessment.md`, `Specs/Planning/Aurora-Architecture-Review.md`, and `Specs/Planning/Aurora-Engine-Implementation-Plan.md`.

## 1. Objective and design principles

Unlock the creative capabilities of the current DJ/party-lighting rig through reusable, expressive, generative engine profiles. The existing 32 Vibes (eight per phase) are a physically tested baseline, **not** configurations to preserve or rebuild before the engines improve. Explore fixture capabilities, validate engine gaps, implement coherent extensions, then author profiles and redesign Vibes.

- Retain **five engine profiles per Vibe**: Color, Stage, Motion, Transition, Effects. Do not introduce a repertoire or nested-Vibe model.
- Preserve the current Studio tabs and profile-selection workflow; improve controls incrementally, not via a wholesale UI redesign.
- A profile defines permitted behaviors, ranges, and relationships; runtime generation provides variety while retaining recognizable Vibe character.
- Prefer musically coherent, coordinated behavior over unconstrained randomness. Most Vibes are music-driven; some Sunset and Afterglow Vibes may use timers.
- Operators select Vibes and manually control phase progression. Browsing another Phase must not activate its first Vibe; only clicking a Vibe changes playback. **Confirmed implemented** — the architecture review verified `PhaseVibeSelector`'s separate `BrowsedPhase`/`ActivePhase` tracking and `ShowDirector.SetVibeFromAnyPhase`; no further work is needed here.
- The current room is relatively small, with bright walls and a low acceptable illumination ceiling. Do not optimize away capabilities useful in a future larger venue.

## 2. Engine responsibility contract

| Component | Owns | Does not own |
|---|---|---|
| **Color** | Generates Primary, Secondary, Accent palette colors, harmony, hue progression, procedural/curated/hybrid selections (Decision 3) | Fixture activation, physical brightness, spatial choreography, timing of handovers |
| **Stage** | Per-fixture participation, intensity ranges, baseline intensity (default midpoint), individual ceilings, color-role assignment permissions, maximum combined room-brightness budget, fixture/Vibe compatibility expressed as ordinary participation authoring (Decision 2) | Generating new colors or choreography sequences; time-varying or music-reactive intensity modulation (Decision 1) |
| **Motion** | Spatial lens/wash activation, color-role selection (never generation), **all** time-varying intensity modulation — music-driven pulsation, chases, spatial choreography (Decision 1) — Spider mechanical choreography, musical stepping | Inventing new hues; exceeding Stage's intensity ranges, ceilings or combined brightness budget — may suppress (intentionally turn fixtures off) but never boost beyond Stage's limits |
| **Transition** | Independent Color and Stage evolution cadences (Decision 5), transition styles, blending, Vibe handover, temporal coordination with Motion | Fixture-specific creative pattern algorithms |
| **Effects** | Laser content/profiles and manual UV/strobe effects | Automatic UV/strobe triggering by Vibes; cross-fixture-family exclusion rules (Decision 2 — these live in Stage Profile authoring, not Effects) |
| **ShowDirector** | Composes engine outputs, applies final-constraint enforcement (e.g. the combined brightness budget, evaluated after Motion's modulation) | Replacing each engine's creative responsibilities; authoring named, hardcoded fixture/Vibe compatibility rules (Decision 2 — not a ShowDirector-level exclusion mechanism) |

**Cross-cutting:** A participating fixture may be dark at a given animation step. Motion can suppress or modulate Stage-authorized output but cannot violate Stage ceilings or the final room budget. Stage must evaluate actual composed output, not merely nominal participation — concretely, the combined-budget check happens after Motion's modulation pass, not immediately after Stage's own composition. **No duplicate music-reactive intensity modulation exists in Stage (Decision 1)** — Motion is the sole owner of time-varying modulation.

## 3. Color Engine requirements

### Agreed target
- Output exactly **three palette roles**: Primary, Secondary, Accent.
- Support procedural generation across the full hue wheel; hue restrictions are not a default requirement.
- Support configurable **Hue Step** (distance of hue evolution), rather than an ambiguous Drift Speed control. Timing belongs to Transition. (The architecture review found this split already exists structurally — Color only ever controls distance-per-step, Transition already decides when a step fires — so this is a naming/API cleanup, not a redesign.)
- Support useful harmony choices (e.g. Analogous, Complementary, Split Complementary, Triadic, Monochrome) and distinct hue-progression behaviors.
- **Support procedural, curated and hybrid palette generation (Decision 3).** Curated palettes are three fixed roles (Primary, Secondary, Accent) selected from hand-picked, validated combinations — including combinations chosen to read well as Spider-friendly colors under Rig's current single-emitter rendering policy. Hybrid generation may seed procedural drift from a curated starting point. Color exclusively owns color generation across all three modes.
- Default toward high/full saturation and full HSV value; use master dimmers for physical intensity. Avoid washed-out white illumination caused by lowering saturation indiscriminately. (Note: the current 32-Vibe catalog pins Brightness at exactly 0.85 in every profile and never reaches 1.0 — the catalog does not yet exercise this requirement's "full HSV value" language; a catalog-authoring fact to carry into the eventual Vibe redesign, not a code gap.)
- Preserve fixture-specific rendering policy in Rig (Spider currently classifies to a single RGBW emitter; dual-emitter combinations are a future physical-test/design question).
- **Color exclusively owns color generation (Decision 3).** Wash Motion may redistribute three palette roles across six fixtures; **do not** add hue interpolation or generation to Motion. Continuous intermediate-hue gradients are deferred unless a compelling need is found.

### Open decisions
- Whether a single Color Profile can select among multiple harmonies during playback or retains one harmony per profile.
- Exact curated catalog content — which specific Primary/Secondary/Accent combinations to hand-pick, and how many. **Resolved that this is new authoring work, not recovery:** the architecture review searched this repository's full git history, stashes, branches and tags and found no prior curated-palette implementation anywhere; the only "curated" catalog in the codebase is the unrelated Laser geometry-shape catalog.
- Exact procedural modes and parameter ranges; do not assume the current Drift implementation already supports Random/Oscillate/Hue Step (confirmed by the architecture review: only Drift exists today).

## 4. Stage Engine requirements

### Agreed target
- Any individual fixture can be configured independently, including participation, color-role assignment, and intensity range/ceiling.
- Rig-style fixture chips may be grouped spatially; multi-selection is an editing convenience, **not** permanent coupling. Respect current Studio selection colors (purple primary, green secondary, gray unselected). **Reuse the Rig page's existing fixture-selection chip control and visual language in Studio's Stage tab rather than building a new one (Decision 6).**
- **Stage owns intensity as a range (Min/Max), a baseline default (the range's midpoint, used absent any Motion modulation), and an individual ceiling — not a single hardcoded value and not a time-varying behavior (Decision 1).** Fixed and Random are Stage-authored baseline selections (Random re-rolls once per generated look, at Stage's own cadence). **Rise & Hold, Oscillate and Music Reactive are not Stage behaviors.** They are time-varying modulation and belong exclusively to Motion (§5), layered on top of Stage's baseline and constrained by Stage's ceiling and the combined room-brightness budget. Stage must never duplicate Motion's music-reactive modulation.
- Explicit coordination where desired: **Synchronized, Independent, Opposing** (Decision 4 — build all three now; Opposing is modeled as a phase-offset relationship between two fixtures each running one of Motion's Oscillate-family behaviors, not a new fourth Stage behavior type). Independent fixtures may use different behaviors in the same profile.
- Fixed Vibe participation does not prevent temporary zero output under Motion choreography.
- Stage owns a **maximum combined illumination budget**, not a constant target. Natural fluctuations, build/release, and complete darkness remain possible. Never boost remaining fixtures just because fewer are on.
- Individual ceilings remain authoritative. If the composed output exceeds the budget, reduce output as necessary; start with a conservative calibrated model and refine against real room tests. Do not equate dimmer-percent sum with perceived brightness. **The budget must be evaluated after Motion's modulation pass, not immediately after Stage's own composition** — Motion can still change `Dimmer`/participation after Stage composes, and the budget must see the actual composed result (architecture review finding).
- **Fixture/Vibe compatibility (e.g., Spider C excluded during Laser Cinema) is expressed entirely through ordinary Stage Profile authoring — that Vibe's Stage Profile simply disables participation for the excluded fixture (Decision 2).** This is deliberately **not** a hardcoded ShowDirector- or Effects-level exclusion rule, so future rig changes (a different fixture, a different Vibe) never require an engine change.
- Remove or expose the current silent priority behavior when Stage groups overlap; no enabled setting should silently do nothing. (Moving to the per-fixture authoring model above is expected to eliminate the question by removing named overlapping groups as an engine concept — groups survive only as Studio-side selection presets. Confirm this during implementation rather than assuming it.)

### Open decisions
- Overlapping groups: likely moot once per-fixture authoring lands (see note above) — confirm during implementation rather than solving separately.
- Budget algorithm, cross-fixture weighting, and calibration values — these need physical-rig measurement, not a code decision.

## 5. Motion Engine requirements

### Shared principles
- **Motion is the exclusive owner of time-varying intensity modulation (Decision 1).** Fixed/Random baselines live in Stage; Rise & Hold, Oscillate and Music Reactive intensity behaviors are authored here, constrained by Stage's ranges, ceilings and combined budget. Motion may intentionally turn a participating fixture off, but must never exceed Stage's limits.
- Support **procedural patterns** and **parametric, predefined choreography templates** within reusable Motion Profiles. Selected eligible pattern families use equal selection probability, normally many/all enabled; avoid immediate repetition when possible.
- A generated pattern executes in musical steps, has a configurable target lifetime in steps, and regenerates only **after completing its natural cycle**. The target is not a hard maximum.
- Distinguish execution steps from pattern regeneration. Prefer beat/bar synchronization with lock-aware timer fallback.
- Coordinate patterns musically; avoid random, unrelated per-fixture behavior as the default. Allow occasional independent behavior where authored.
- Preserve stable choreography and recognizable Vibe identity over 10–15 minutes, with substantial parameterized variety.

### 5.1 Spider L/R — 16 lenses, four arms
- **Lens density 0–16**. All off is a valid choreographic state, including **dark repositioning** before illumination resumes.
- All 16 may be illuminated simultaneously with identical or differing colors. Lens/arm/fixture color-role relationships can be identical, mirrored, complementary, offset, or otherwise deliberately coordinated.
- Lens choreography spans 4, 8, or 16 lenses with configurable topology, scope, ordering, direction, density and rhythmic steps. Examples: Chase, Alternating, Ripple, Converge, Build/Release.
- Spider L/R need not be identical: same activation with different colors, mirrored L-A to R-B relationships, complementary arrangements, continuous cross-fixture chases, etc.
- Mechanical coordination normally uses **4 together** or **2+2** groups, with configurable pairings. Four independent arms are permitted but uncommon.
- Arm movement vocabulary: Fixed/Hold, Sweep, Step & Hold, Bounce, generated targets, **beat-stepped incremental movement**. Position, direction, distance, duration and safe bounds are constrained.
- Use probabilistic **Hold vs. Move** periods with duration ranges in beats/bars; stationary periods can last through multiple lens cycles. Coordinated or independent Hold/Move selection; coordinated default.
- Lens and mechanical movement have **independent lifecycles** but a **shared musical clock**; different beat subdivisions can remain aligned. Multi-stage templates can explicitly couple them.
- Support coherent **Build → Hold/Move → Release** sequences. Example: illuminate one corresponding lens across L-A, L-B, R-A, R-B on successive beats, incrementally step arms left/right for several bars, then extinguish sequentially. Vary lens count, order, color, duration and movement per execution.
- Ensure dark repositioning doesn't illuminate prematurely; hold or safely transition mechanical targets during Vibe handovers.

### 5.2 Spider C — eight lenses, curtain projection
- Share the choreography foundation, but treat it as a **fixed-position curtain-pattern generator**, not a moving-beam fixture.
- Arm A damaged; keep fixed. Arm B operational but commissioned at fixed angle; no generative movement for either arm.
- **Lens density 0–8**, controllable overall brightness, sparse textures, sequential/rhythmic patterns, multi-stage build/hold/release, fades and pulses.
- Consider calibrated projected-position mapping for curtain-aware ordering; this is an enhancement requiring physical validation.
- Physical tests show eight red lenses at maximum can illuminate a substantial portion of the room; density and dimmer both affect brightness.

### 5.3 Six washes
- Treat **WL, WR, L1, L2, R1, R2** as one addressable spatial canvas. Support any subset, plus convenient groups: backdrop/floor, T-bars, left three, right three, inner pair (L2/R1), outer pair (L1/R2), all six.
- Groups are conveniences, not hard limits; spatial order can be customized.
- Support intensity chases, pair exchange, alternating groups, ripple, build/release, multilevel intensity waves/trails, music pulsation, and spatial distribution of Primary/Secondary/Accent.
- Example: WL/WR → L1/R2 → L2/R1, with selected fixtures temporarily dark between steps.
- Three palette colors distributed across six washes are a sufficient first color-wave capability; do not generate additional colors inside Motion.
- Multiple simultaneous wash animations on disjoint subsets may be supported architecturally, but are **not required initially** for the current room.
- Respect Stage per-fixture and combined brightness constraints; maintain full-value color rendering and dim through the fixture master.

### Open decisions
- Common timing/stepper and pattern-cycle contract across Spider and wash patterns, without forcing identical implementations.
- Collision/ownership behavior when animation layers target the same lens or wash (prefer no ambiguous overlap initially).
- Pattern/template catalog breadth and authoring UX; avoid a complex timeline editor initially.

## 6. Transition and ShowDirector requirements

- Distinguish **within-Vibe evolution** from **between-Vibe handover** while avoiding duplicated transition machinery.
- **Color and Stage evolve independently; Motion runs its own choreography (Decision 5).** Adopt independently-timed Color and Stage layers as the architectural direction — replacing the current shared `GeneratedLook`/single blend-clock model — with the exact split (e.g., two independently-timestamped layers merged per-fixture at render time, per the architecture review's recommendation) left to the implementation plan. Motion is already structurally decoupled from the blend clock today and should remain so.
- **Transition owns scheduling, blending and Vibe handovers (Decision 5).** Transition governs cuts vs. blends and cadence; don't randomly mix cut and blend styles inside a Vibe unless explicitly authored. Vibe handover is governed by the **incoming Vibe**.
- Musical stepping should use one coherent, lock-aware beat/bar clock with timer fallback. Existing audio reliability and fallback handling should be reused rather than rewritten.
- Pattern regeneration occurs at completed pattern cycles; an explicit multi-stage choreography can coordinate lens and movement phases.
- Spider arm targets must not reset/reposition prematurely during handovers or Studio tuning. Fix this independently of large feature work. (Architecture review finding: `SetVibe` and `SetProfileOverrides` already route through the same blend-forcing code path, so one fix at that shared chokepoint covers both triggers — this is not two separate fixes.)
- Apply Stage's brightness constraints to the final composed result, including transient overlapping looks during handovers — concretely, after Motion's modulation pass, not immediately after Stage composes (see §4).
- Manual UV/strobe effects must end without destroying underlying RGB or interrupting the Vibe's progression. (**Confirmed correct as currently implemented** — the architecture review verified UV layers onto already-active fixtures without touching Color/Dimmer, and force-activates only fixtures Stage left dark; no stuck state on deactivation.)

## 7. Effects, lasers, haze, UV and strobe

- **Laser profiles remain in Effects**; no new laser engine.
- **Laser Geometry:** dedicated laser-focused Starbound Vibe; both lasers can run coordinated/complementary geometry with haze; supporting washes/Spiders subdued. Respect laser scanner complexity and safe projection zones.
- **Laser Cinema:** primarily Laser B projecting animated content onto curtains above DJ. May accompany other Vibes; **Spider C is excluded via that Vibe's own Stage Profile disabling Curtain participation — ordinary Stage authoring, not a hardcoded Effects or ShowDirector exclusion rule (Decision 2; see §4).** Supporting lights must not wash out the projection.
- Laser content/geometry and transforms remain fixture-specific semantics, not generic RGB Color or wash Motion.
- **Haze:** independently operator-controlled, not generated by Vibes; no rapid beat-driven pump control. Antari Z-350 has pump/fan control but no density feedback; commissioning remains a separate task.
- **UV and Strobe:** **manual-only**; Vibes must not trigger them automatically. Preserve additive UV with RGB and reliable restoration on deactivation. **Confirmed correct**, verified line-by-line against current code by the architecture review: UV layers onto an already-active fixture's intent without touching its Color or Dimmer, and only force-activates (and sets Dimmer) a fixture Stage left inactive — the two behaviors describe different fixture states, not a contradiction, and the fade mechanism leaves no stuck state on deactivation.
- Laser safety limits and mechanical safe positions are non-negotiable constraints, not optional artistic settings.

## 8. Studio authoring requirements

- **Keep the existing Studio page and five engine tabs; do not redesign Studio navigation (Decision 6).**
- Allow profiles to specify **ranges, permitted pattern families, spatial relationships and timing**, rather than one fixed look.
- **Stage tab: reuse the Rig page's existing fixture-selection chip control and visual language (Decision 6)** — purple primary / green secondary / gray unselected, multi-selection as an editing convenience — rather than building a new selection UI. Add independent per-fixture settings (participation, color-role, intensity range/baseline/ceiling) and controls for Stage's Fixed/Random baselines and Synchronized/Independent/Opposing coordination. Support individual and multi-fixture editing on top of the reused chip control.
- Motion tab: retain existing structure, evolve Spider lens, Spider movement, Wash animation and Music response sections — including controls for Motion's own intensity-modulation behaviors (Rise & Hold, Oscillate, Music Reactive; Decision 1). Collapsible groups; avoid overbuilding multi-layer editors before needed.
- Most profiles may permit all or almost all Spider pattern families; default to All with exclusions, equal probability, no weight sliders initially. (A directly reusable precedent already exists: `EffectsEngineControl`'s laser-shape checkbox-list control.)
- Do not introduce a new Vibe hierarchy or a repertoire editor.

## 9. Architecture review outcome

The items below were carried into the architecture review as code-verified gaps; each is now annotated with its resolution. Full detail is in `Aurora-Architecture-Review.md`; implementation order is in `Aurora-Engine-Implementation-Plan.md`.

1. Motion generates one eight-lens pattern array per Spider scope and copies it to participating fixtures; no 16-lens topology. **Confirmed unchanged; smallest extension identified is a per-fixture relationship transform (Identical/Mirrored/Complementary/Offset) over one generated array, not fixture-aware pattern generators.**
2. Motion lacks a multi-stage choreography state/cycle model and beat-stepped arm targets; existing movement is Fixed/Sweep. **Confirmed unchanged; this is genuinely new work, not a refactor.**
3. Stage samples one scalar intensity per named group and silently resolves overlapping groups by hardcoded priority. **Addressed by the per-fixture authoring model (§4) — the overlap question is expected to become moot; confirm during implementation.**
4. No combined room-brightness budget. **Confirmed unchanged; must be enforced after Motion's modulation pass, not immediately after Stage's composition (§4, §6).**
5. Color currently has Drift only, not the proposed Random/Oscillate/Hue Step modes; curated catalog not found in current source. **Curated-catalog absence is now definitive** (full git history/stash/branch/tag search) — see Decision 3; this is new work, not recovery.
6. Color and Stage share a generated look and blend clock. **Resolved by Decision 5** — independently-timed Color and Stage layers are the adopted direction.
7. Mechanical arm positions are not safely handed over as part of the existing look crossfade. **Confirmed unchanged; one fix at the shared `SetVibe`/`SetProfileOverrides` chokepoint covers both the handover and Studio-tuning trigger paths (§6).**
8. Beat stepping exists in multiple places but lacks a shared reusable primitive. **Confirmed unchanged; recommended as a shared-primitive extraction before new beat-driven Motion features are added.**
9. Spider renderer currently selects one RGBW emitter per lens; dual-emitter support is not a toggle. **No decision requested or given; stays as-is — a renderer-policy question for future physical-rig testing, not part of this round.**

The 32 differentiated Vibes are committed and present; **do not** repeat the obsolete claim that the catalog is still reset to one baseline profile. They remain the regression baseline through implementation and are not redesigned by this document or the implementation plan.

## 10. Acceptance scenarios for architectural review

1. **Two-wash atmosphere:** WL/WR display a unified color with slow hue drift and long crossfades; no Motion needed.
2. **Duet:** WL/WR display complementary palette roles and can exchange roles at a different cadence from color generation.
3. **Six-wash exchange:** WL/WR → L1/R2 → L2/R1 in musical steps; never exceed Stage budget; no automatic upward compensation.
4. **Wash color wave:** Three generated palette colors traverse an arbitrary subset of washes without Motion generating new hues.
5. **Spider coordinated 16-lens sequence:** L/R use mirrored arm mapping, identical activation and different/complementary colors.
6. **Dark reposition:** All Spider lenses off, four arms reposition safely on beat-stepped targets, then illuminate on a beat.
7. **Parametric Spider story:** Build → hold/move → release completes a natural cycle; next execution changes lens selection, colors or movement.
8. **Spider C curtain texture:** Fixed arms, 0–8 lenses, controlled intensity, slow or beat-synced patterns.
9. **Laser Geometry:** Both lasers prominent with subdued supporting fixtures and manually set haze.
10. **Laser Cinema:** Laser B projects on curtain while Spider C is guaranteed off **because that Vibe's Stage Profile disables Curtain participation (Decision 2) — not because of an engine-level exclusion rule.**
11. **Manual UV/strobe:** Operator activates and releases effect without loss of underlying Vibe color/intensity state.
12. **Handover:** Incoming Vibe controls blending; arm targets and total illumination remain safe; phase browsing alone does not change playback.

## 11. Review and implementation gates

1. **Creative fixture-family assessment:** Complete as a working target; physical tests still needed for calibration and certain behaviors.
2. **Architecture review:** **Complete** — see `Aurora-Architecture-Review.md`. No code changes were made during the review.
3. **Operator decisions:** **Complete** — six decisions recorded throughout this document (§2, §4, §6, §7, §8) and annotated against the review's findings in `Aurora-Architecture-Review.md`.
4. **Implementation:** **Next.** See `Aurora-Engine-Implementation-Plan.md` for dependency-ordered milestones, affected engine/Studio areas, data-model changes, backward-compatibility requirements and acceptance criteria. Address correctness and shared foundations first, then Color/Stage/Motion/Transition extensions in dependency order; automated and rig tests at each increment.
5. **Profile/Vibe redesign:** Only after new capabilities are validated. Existing 32 Vibes serve as regression baseline and creative reference, and are **not** rebuilt by the implementation plan.

**Explicit non-goals now:** redesigning Effects in depth, automatically triggering UV/strobe/haze, wholesale Studio rewrite, new sixth engine, repertoire hierarchy, prematurely authoring a new 32-Vibe catalog, or claiming untested physical calibration values.
