# Aurora — Engine Implementation Plan

**Status:** M0–M7 complete and committed (M3 `544de57`, M4 `18b329e`, M5 `c86091b`, M6 `a6fcec2`, M7 `2d1d7ad`); M8 `d60af04` mechanism implemented, committed and pushed — **not operationally calibrated** (all budget weights and the ceiling are provisional); M9 `9d0464f` implemented, committed and pushed (Studio validation and physical palette testing pending); M10 `cdeedb3` implemented, committed and pushed (Studio Transition tab and differential-cadence rig validation pending); M11 implemented, tested, committed and pushed, with the Studio changes below unverified in a running app. The engine program is **not** validated end to end — comprehensive integration and physical-rig testing is still to be done.
**Pending validation (not yet done — do not read as completed):**
- M3: creative feel of the Drift/Random hue progressions on the rig (Oscillate and Hue Range were removed in the Color simplification).
- M4: the operator reported M4 physically tested and approved (at M5 authorization); not independently verified by the assistant. Still not specifically reported: whether the Audio-page pulsation sliders lost functionality (they no longer feed a Motion profile; the page was left unchanged), and evaluation of the one-rule-per-fixture limitation.
- M5: Studio Motion tab — Spider Movement mode/grouping controls, Spider L/R topology controls (relationship vs global, order and roles entry), conditional visibility, Tuned/Reset.
- M5: the logical 16-cell order against the real Spider L/R pair — which lens is physically first, whether Mirrored reads as a stage-centre mirror, and each unit's REV and tilt-inverse settings — before authoring any global pattern for real use.
- M5: beat-stepped arm movement on the rig — perceptibility without jarring, the 2+2 groupings, and that mechanical limits are respected (band defaults ±22.5°).
- M6: Studio Motion tab — Spider Choreography card (template loading, pools, ranges, Expander sections, Tuned/Reset) in the running app.
- M6: a full Build → Hold/Move → Release sequence on the rig — whether it reads as musical and non-repetitive over 10–15 minutes, and whether dark repositioning is actually invisible to the audience; the arms' travel and mechanical limits on all four arms.
- M6: the corrected Spider suppression on the rig — a Motion-suppressed Spider stays dark while its arms hold or move (and a Stage-disabled one still parks at centre).
- M7: Studio Motion tab — Wash Choreography card (fixture chips and click-order, presets, patterns, direction, colours, clock, Tuned/Reset) in the running app.
- M7: the six-wash patterns on the rig — pair exchange (WL/WR → L1/R2 → L2/R1), ripple, build/release and the intensity wave; that brightness stays within Stage's limits through the steps; that the three-colour travel reads as intended.
- M8: Studio Stage tab — Room Brightness Limit card (enable, ceiling, collapsed weights, per-selection override, live readout, Tuned/Reset) in the running app.
- M9: Studio Color tab — Procedural / Curated selector, palette list (All / Spider-friendly), Tuned/Reset and profile-picker matching in the running app (Hybrid was removed in the Color simplification).
- M11: Studio footer — **Reset Vibe** versus **Reset &lt;Engine&gt;** (label, enabled state per tab, effect on the other four engines), and the Motion editor's new **Fixed** mode (tilt sliders, mode switching keeping each mode's parameters, a Fixed Spiders-scope catalog profile loading as Fixed).
- M11: every Studio tab in the running app — pickers naming the catalog profile whose settings match (after loading, after an edit, after Reset), Motion's lens-animation scope switch, Stage's budget caption, the Color preview's forecast caption per mode, and a general pass for spacing, clipping and scrolling that static checks cannot give.
- M10: Studio Transition tab — the Linked / Separate selector, the Color and Stage cadence editors (trigger, interval, blend, Music settings), conditional visibility, Quiet Suppression visibility, profile picker, Tuned/Reset in the running app.
- **M10: a differential-cadence profile on the rig** — that Color changing every ~20 s while Stage recomposes every ~8 s reads as intentional rather than glitchy (no catalog Vibe uses it yet; the mechanism is demonstrated only with synthetic test profiles), and that a Stage blend landing mid-Color-blend looks right.
- **M10: Spider arm hold at a handover** with separate cadences — arms stay held until the *longer* blend settles.
- **M9: Spider-friendliness of the curated combinations on the real fixture** — the whole justification for curating. The `SpiderDistinct` flags are verified against the renderer in software only; whether those combos actually read better than arbitrary procedural draws, and whether the wash-leaning palettes are worth keeping, needs eyes on the rig.
- **M8: operational calibration (outstanding, separate from the mechanism).** Measure or judge each fixture's contribution on the rig; tune the ceiling for the actual room; validate representative combinations of washes, Spiders and Spot. Until then the budget runs on provisional placeholder weights.

**Scope:** Translates the six resolved operator decisions in `Specs/Planning/Aurora-Engine-Requirements.md` and the findings in `Specs/Planning/Aurora-Architecture-Review.md` into a dependency-ordered sequence of small, independently testable milestones.
**Development policy, revised after M1 (supersedes the constraint this section originally carried):** clean architecture and future creative capabilities take precedence over backward compatibility with any specific existing Vibe's authored content. M1's legacy-compatibility shim (the 8 named-group fields and their expansion function) has been **removed outright**, not retired on the original schedule — see M1's own section below for what changed and why. The 32-Vibe catalog's **identity** (four phases, eight Vibes each, in order, with every Id/Name/DisplayName preserved exactly) remains mandatory; its **authored content** does not, and has been reset to a small set of vanilla profiles pending a creative redesign after engine development. See `Specs/Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md` for what the reset replaced. Milestones from here on validate engine correctness and creative capability against this vanilla baseline, not against reproducing any specific retired Vibe's output.

## 1. Milestone sequence

| # | Milestone | Depends on | New creative surface? |
|---|---|---|---|
| M0 | Correctness & safety foundation | — | No |
| M1 | Stage per-fixture data model | M0 | No (behavior-preserving) |
| M2 | Stage behaviors & coordination modes | M1 | Yes — Fixed/Random baselines, Synchronized/Independent/Opposing |
| M3 | Color procedural breadth (Random) | M0 | Yes |
| M4 | Shared beat-stepping primitive + Motion intensity-modulation ownership | M2 | Yes — Rise & Hold/Oscillate/Music Reactive move to Motion |
| M5 | Spider unified 16-lens topology (relationship transforms + global cross-fixture patterns) + beat-stepped movement | M4 | Yes |
| M6 | Spider multi-stage choreography (Hold/Move, Build→Release) over M5's unified topology | M4, M5 | Yes |
| M7 | Six-wash arbitrary canvas | M4 | Yes |
| M8 | Combined room-brightness budget | M2, M4–M7 | No (safety ceiling only) |
| M9 | Color curated palettes | M3 | Yes |
| M10 | Transition: independent Color/Stage cadences | M2, M3, M9 | No (same creative surface, new scheduling) |
| M11 | Studio consistency pass (controls for M2–M9 ship within their own milestones, not here) | M2, M3, M5, M6, M7, M9 | No (consistency/polish only) |

M1–M2, M3, and the Stage-tab portion of Studio work (folded into M2) can proceed in parallel once M0 lands, since they touch disjoint files. M4 onward is serial because each depends on Stage's per-fixture model (M2) being stable. M10 is deliberately last among the structural items — the architecture review's own reasoning was that decoupling Color/Stage cadences is easier to design correctly once there's concrete Stage (M2) and Motion (M4–M7) behavior to decouple cadences *for*, rather than decoupling an empty pipe. M9 (curated/hybrid Color) is sequenced before M10 so M10's layer-split design accounts for the final `ColorProfile` shape, not an intermediate one.

**Studio controls ship within the same milestone as the engine capability they expose (M2, M3, M5, M6, M7, M9), not deferred to the end.** This is required so each new capability can be tested interactively on the physical rig as soon as it exists, rather than batching all rig verification until every engine milestone is done. M11 is repurposed accordingly: it is a final consistency pass over the Studio controls M2–M9 already shipped (one idiom per control type, no leftover placeholder), not the place those controls are first introduced.

**M1's group-based `StageProfile` fields are a temporary, time-boxed compatibility shim, not a second permanent authoring model** — see M1's own section for the explicit retirement criterion. **M5 now establishes a single topology spanning all 16 Spider lenses across both fixtures**, not just a per-fixture transform — see M5's own section; this is what lets M6's choreography state machine, and any future pattern, operate on one consistent contract regardless of which fixture(s) a pattern spans.

## 2. Milestone detail

### M0 — Correctness & safety foundation

**Scope.** The two smallest, highest-confidence fixes identified by the review — neither depends on anything else, both remove live risk without touching any Vibe's authored behavior.

- Spider arm mechanical protection: hold the last-known arm target for Spider-involving Vibes across a forced blend. One fix at the shared chokepoint both `ShowDirector.SetVibe` and `ShowDirector.SetProfileOverrides` already route through (`SnapBlendToCompletion`/`ForceNextLook`) — not two separate fixes.
- `ColorEngine`'s `HueDriftSpeed` renamed to `HueStep` (same three bands, same semantics — distance-per-step only). No change to `ShowDirector.GenerateLook`'s cadence ownership, since that split already exists.

**Engine/Studio areas affected.** `Aurora.Show.ShowDirector` (blend-force path only); `Aurora.Show.Engines.ColorEngine`, `Aurora.Show.Models.Profiles` (`HueDriftSpeed` → `HueStep` rename), `Aurora.Show.Catalog.Profiles.ColorProfiles` (field references only, no value changes). No Studio UI change — the rename is internal/API-level unless a Studio control reads the enum by name, in which case update the label only.

**Reuse/refactor.** Refactor only; no new types.

**Data-model changes.** `HueDriftSpeed` enum renamed (values unchanged: Slow/Medium/Fast). No other model change.

**Backward compatibility.** Pure rename plus a non-visible mechanical-safety fix — every one of the 32 Vibes must produce byte-identical `DmxUniverse` output before and after, except during a forced blend involving a Spider-authoring Vibe, where the arm no longer jumps.

**Automated tests.** A test asserting arm tilt is unchanged across `SetVibe` and across `SetProfileOverrides` when the outgoing and incoming Vibe both author Spider movement. A rename-only compile/test pass for `HueStep` (existing `ColorEngine`/`ColorProfiles` tests should pass unmodified beyond the symbol rename).
**Physical-rig validation.** Confirm on the real Spider C (damaged Arm A, fixed Arm B) that a Vibe switch or Studio override no longer produces a visible arm snap.

**Acceptance criteria.** All 32 Vibes regression-pass with identical DMX output (barring the arm fix's intended effect). No Studio control references the old `HueDriftSpeed` name.

---

### M1 — Stage per-fixture data model

**Status: complete, then superseded.** M1 shipped exactly as scoped below — the compatibility shim
expanding the 8 legacy named-group fields into the per-fixture model, preserving the 32 Vibes'
output byte-for-byte. The operator then approved a policy change (see this document's header):
backward compatibility with specific Vibe content is no longer required. The shim described below
was **removed outright** as part of M2, ahead of its originally planned retirement at the
Profile/Vibe redesign gate — not retired on schedule. `StageProfile` is now directly the
per-fixture dictionary; there are no 8 named fields left to expand. The rest of this section is
preserved as a record of M1's actual scope and reasoning, not as the current data model — see M2
below and `Specs/07-Profiles.md` for what replaced it.

**Scope.** Replace `StageEngine`'s 8 fixed named groups with a per-fixture-keyed model (participation, `ColorWeights`, intensity range/ceiling per fixture — the washes, Spot, and the three Spiders; lasers and haze are never Stage-governed). This is the rework the review found to be a net *simplification*: `PickPattern`, `PickColor`, `MirrorIndex` and `FindGroupState`'s hardcoded priority array can all be deleted, because "which group does this fixture belong to" stops being a question the engine asks.

**Backward compatibility — the central design decision for this milestone.** The existing 32 Vibes author `StageProfile` using 8 named group fields (`Backdrop`, `TBars`, `Spiders`, `Spot`, `Curtain`, `TBarOutsidePair`, `TBarInsidePair`). None of their authored code should need to change. Recommended approach: keep the 8 named fields on `StageProfile` as an **authoring convenience** that expands into the new per-fixture dictionary via a pure function (`StageProfile → per-fixture map`) at profile-construction or `StageEngine.Plan` time — the same "groups are a convenience, not an engine concept" framing Decision 6 already applies at the Studio UI layer, applied here at the data-model layer. New Vibes may author per-fixture directly once this ships; none of the 32 existing ones need to.

**Retirement plan for the compatibility shim.** The 8 named-group fields and their expansion function are explicitly temporary, not a second permanent authoring model — this directly protects the target architecture the operator has approved (individual fixture configuration as the only engine-level model; groups as Studio-side presets only). Retirement criterion: the shim is deleted once no catalog Vibe references the named-group fields directly, which happens at the Profile/Vibe redesign gate (requirements §11, gate 5) — not during this implementation sequence, since this plan explicitly does not rebuild the 32-Vibe catalog. Until then: (a) the expansion function is the *only* permitted reader of the 8 named fields anywhere in the codebase — no engine or Studio code in any later milestone may read them directly; (b) any overlap-resolution logic the expansion function needs internally to reproduce today's exact output (effectively a private copy of today's `FindGroupState` priority order) is scoped entirely inside that one function, is never exposed as a general engine mechanism, and is deleted along with the function itself at retirement — confirm during implementation whether any of the 32 Vibes actually author overlapping enabled groups in practice; if none do, this overlap-resolution logic is dead code from day one and can be simplified rather than faithfully ported; (c) every milestone after this one, including Studio's rebuilt Stage tab (M2), must author and read the per-fixture model directly and must never special-case a named group.

**Engine/Studio areas affected.** `Aurora.Show.Engines.StageEngine` (`Plan`, `BuildColorMap`, removal of `PickPattern`/`PickColor`/`MirrorIndex`/`FindGroupState`'s priority array), `Aurora.Show.Models.Profiles` (`StageProfile`, `StageGroupRules` — new per-fixture representation alongside the preserved named-group fields). No Studio change in this milestone — `StageEngineControl` keeps working against the same 8-field `StageProfile` shape until M2.

**Reuse/refactor.** Extend the existing `ColorWeights` mechanism (already does real per-fixture stochastic color work for Spot/Curtain today) to every Stage-governed fixture, rather than inventing a new per-fixture color model.

**Data-model changes.** New internal per-fixture representation inside `StageEngine`; `StageProfile`'s public 8-field shape is preserved, not removed, for this milestone.

**Automated tests.** For every one of the 32 Vibes, assert the new per-fixture-expanded composition produces the same `GeneratedLook`/`FixtureIntent` set as the old group-based composition, fixture-by-fixture. A targeted test for the Laser Cinema exclusion case (per Decision 2): a Stage Profile with Curtain participation disabled continues to produce an inactive Spider C regardless of which code path computed it.
**Physical-rig validation.** None required for this milestone specifically — it's a pure refactor; defer to M2's validation once new authoring surface exists.

**Acceptance criteria.** Byte-identical DMX output across all 32 Vibes. `FindGroupState`'s priority array, `PickPattern` and `PickColor` are deleted, not merely unused.

---

### M2 — Stage behaviors & coordination modes, and Studio Stage tab

**Status: complete, pending review.** Implemented as scoped below, with two deliberate deviations
from the original sketch, both recorded here rather than silently resolved:

1. **Coordination does not wait for M4.** The original "Data-model changes" note below assumed
   `Opposing` would be a phase-offset field tied to Motion's eventual Oscillate behavior. Built
   instead as a self-contained Stage mechanism: `StageCoordination.Synchronized`/`Opposing`
   re-derive a fixture's sampled baseline from a named partner's result for the *same look*,
   expressed via each fixture's own envelope fraction — a static, per-look relationship with no
   dependency on Motion's time-varying modulation at all. This is "the M2 configuration and
   behavior that can operate meaningfully before M4" the operator asked for, and needed no change
   once M4 actually ships.
2. **The legacy compatibility shim was removed, not retired on schedule** — see M1's status note
   above.

**Scope.** Add Stage's own behaviors — Fixed and Random baseline selection (Random re-rolling once per generated look) — plus Synchronized/Independent/Opposing coordination (Decision 4), on top of M1's per-fixture model. Rebuild Studio's Stage tab to reuse the Rig page's existing `FixtureRoster`/`FixtureEditor` chip control (Decision 6) instead of the current hardcoded per-group panels.

**Engine/Studio areas affected.** `Aurora.Show.Engines.StageEngine` (behavior application), `Aurora.Show.Models.Profiles` (per-fixture intensity range/baseline/ceiling, coordination fields). `Aurora.UI` — replace `StageEngineControl`'s hardcoded `LoadGroup`/`LoadSpotGroup`/`LoadCurtainGroup` panels with a reuse of the Rig page's chip control, adding per-fixture range/baseline/ceiling/coordination editors.

**Reuse/refactor.** The Rig page's `FixtureRoster`/`FixtureEditor` is reused wholesale for fixture selection, not redesigned. While rebuilding the Curtain-specific panel, fix the pre-existing defect the review surfaced: `LoadCurtainGroup` silently drops a `LensRoles`-based per-lens assignment back to a plain `ColorWeights` the moment any Curtain slider is touched — this bug disappears naturally if the new panel is built on the per-fixture model rather than inherited, but must be explicitly tested, not assumed fixed. The rebuilt Stage tab authors the per-fixture model directly and never writes to `StageProfile`'s 8 legacy named-group fields (see M1's retirement plan) — it is one of the "every surface after M1" producers that keeps the shim's caller count shrinking rather than growing.

**Data-model changes.** `Opposing` coordination is modeled as a phase-offset field on a pair of fixtures' Oscillate-family behavior (defined fully in M4, since Oscillate itself is a Motion behavior per Decision 1) — Stage's role here is only to record which two fixtures are paired and the offset; Stage does not implement the oscillation itself.

**Relationship to Motion's suppression model (M4).** Stage's intensity range Min is a floor on *illuminated* output only — it does not constrain Motion's deliberate complete-suppression states (a fixture Motion is presenting as off for choreographic reasons, e.g. a chase gap or dark repositioning). M2 only needs to define the floor here; M4 defines the exception in full. Implementers should not read a below-floor `Dimmer` value from Motion as a Stage violation without first checking whether the fixture was intentionally suppressed.

**Backward compatibility.** All 32 Vibes' authored `StageProfile`s continue to resolve to Fixed-equivalent baselines (their current `SampleIntensity` behavior is a special case of "Random, re-rolled once per look" — confirm this mapping explicitly in tests rather than assuming it).

**Automated tests.** Per-fixture Fixed/Random baseline tests; a test confirming `LoadCurtainGroup`'s `LensRoles`-drop defect is actually fixed (author a Curtain `LensRoles` assignment, touch an unrelated per-fixture slider, assert `LensRoles` survives). UI logic tests are limited by `Aurora.UI` having no test project — note this as an existing, unchanged limitation, not a regression to fix in this milestone.
**Physical-rig validation.** Visual confirmation that the rebuilt Stage tab's chip-based editing produces the same on-rig result as the old group panels for at least one Vibe per Phase.

**Acceptance criteria.** Stage tab operates entirely on fixture chips; no named-group-only control remains. Opposing is selectable for at least one fixture pair in a test profile (not yet in a shipped Vibe — Vibe authoring is out of scope per the requirements document).

---

### M3 — Color procedural breadth (Random)

> **Superseded in part (Color simplification).** `Oscillate` and the hue range (`HueRangeStart`/`HueRangeSpan`) were removed. Procedural Color has exactly two progressions, `Drift` and `Random`, both over the whole wheel; `Random` keeps at least a Hue Step from the last hue. The text below is the original milestone as built.

**Scope.** Add `Random` and `Oscillate` generative hue modes alongside the existing `Drift`, per the requirements document's open decision in §3. Independent of Stage/Motion work — can run in parallel with M1–M2.

**Engine/Studio areas affected.** `Aurora.Show.Engines.ColorEngine` (`AdvanceSeed` gains two new cases), `Aurora.Show.Models.Profiles` (new hue-progression-mode enum alongside `HueStep`). Studio's Color tab gains mode selection **within this same milestone** — ships alongside the engine capability, not deferred, so Random/Oscillate can be exercised interactively on the rig as soon as they exist.

**Reuse/refactor.** Extends `AdvanceSeed`'s existing switch; no change to how `ShowDirector.GenerateLook` calls it.

**Data-model changes.** New hue-progression-mode field on `ColorProfile` (name TBD during implementation — avoid overloading `HueStep`, which should remain purely the distance parameter per M0's rename).

**Backward compatibility.** All 23 current `ColorProfiles` entries continue to specify `Drift` explicitly; the new modes are additive, not a default change.

**Automated tests.** Per-mode unit tests on `AdvanceSeed`'s output distribution/trajectory. Full-catalog regression confirming no existing profile's output changes.
**Physical-rig validation.** Output reaching Rig is unchanged in kind (still three HSV-derived roles), so no new Rig-level validation is required; a Studio walkthrough of the new mode picker against the live rig is required instead (`Aurora.UI` has no test project, so this is the only verification the UI control gets). Visual confirmation of the new modes' creative "feel" remains a concern for the eventual Vibe redesign, not this milestone's acceptance bar.

**Acceptance criteria.** Random and Oscillate are selectable and produce visibly distinct hue-evolution behavior in a test harness; no existing Vibe's output changes; the Studio Color tab's mode picker is present and walked through against the live rig.

---

### M4 — Shared beat-stepping primitive + Motion intensity-modulation ownership

**Scope.** Formalizes Motion's exclusive ownership of *all* time-varying intensity behavior — pulsation (Music Reactive), oscillation, chases (wash and Spider lens/arm) and deliberate dark repositioning/suppression — as one coherent model, not four unrelated per-feature special cases. Two related changes, sequenced together because the second depends on the first: (1) extract the beat-wrap-detection-with-fallback logic currently duplicated between `MotionEngine.AdvanceChaseStep` and `AdvanceLensPhase` into one shared primitive; (2) build Motion's intensity-modulation vocabulary on top of it — modulation around Stage's baseline (Oscillate), one-directional movement toward/away from a target (Rise & Hold), beat-driven scaling (Music Reactive) — each constrained by the per-fixture range/baseline/ceiling M2 introduced in Stage, replacing/formalizing the current `MusicPulsationSettings`.

**The floor applies to illuminated states, not to intentional choreography blackouts.** Stage's configured intensity floor (the range's Min) constrains Motion's *modulation* of a fixture Motion is presenting as lit; it does not constrain Motion deliberately taking a fixture fully dark for a choreographic reason — a chase's non-runner positions (M7), a Spider's dark repositioning before illumination resumes (M5/M6), or any other intentional complete-suppression state. This distinction must be enforced structurally, not by convention: suppression sets a fixture to inactive/zero through a separate code path from the floor-checked modulation path, so a below-floor `Dimmer` value is never produced *by modulation* underflowing, and a suppressed fixture is never mistaken, in code or in a future test, for a floor violation. M7's existing wash-chase behavior (non-runner fixtures already go `IsActive = false`) and M5/M6's dark-repositioning requirement are both instances of this one suppression primitive, not independent behaviors each milestone reinvents — M4 should ship the primitive early enough that M5, M6 and M7 consume it rather than duplicate it.

**Engine/Studio areas affected.** `Aurora.Show.Engines.MotionEngine` (new shared stepper type; new intensity-modulation behavior application, reading Stage's per-fixture bounds as an input constraint — confirm during implementation exactly how Motion accesses Stage's composed bounds, since Motion currently runs on `ShowDirector`'s already-composed `intents` dictionary and may already have what it needs). `Aurora.Show.Models.Profiles` (`MusicPulsationSettings` superseded by a richer per-fixture-scopable modulation-behavior type — this is also where the long-standing "pulsation is global, not scopable per fixture-family" limitation gets resolved, since a per-fixture behavior is scoped by construction).

**Reuse/refactor.** The shared stepper reuses the existing beat-wrap/fallback logic verbatim where possible — this is an extraction, not a rewrite of the underlying math. `MusicPulsationSettings` is refactored into the new behavior type rather than left running alongside it (avoid two pulsation mechanisms coexisting).

**Data-model changes.** New shared stepper type (internal to `MotionEngine`). New Motion intensity-behavior model (Fixed-equivalent is Stage's; Rise & Hold/Oscillate/Music Reactive are Motion's, each parameterized and scopable to a fixture or fixture set — directly resolving the backlog's "pulsation scope" wish), plus a structurally distinct suppression state (not a modulation value) used by chases and dark repositioning alike. The combined brightness budget (M8) runs after this milestone's output and sees a suppressed fixture as contributing zero — never something to "compensate" for by raising other fixtures, consistent with the requirements document's "never boost remaining fixtures" rule.

**Backward compatibility.** Every Vibe currently using `Pulsation`/`PulsationGentle` must be re-expressed in the new model with equivalent visual output — this is the one place in this milestone with real regression risk, since the requirements document explicitly calls out that Motion's existing global pulsation is being formalized/scoped, not just renamed. Test this pairing explicitly, fixture by fixture, not just "a pulsation happens."

**Automated tests.** Shared-stepper unit tests (wrap detection, fallback timing, reacquisition) run once against the extracted class rather than duplicated per call site. Per-behavior modulation tests (Rise & Hold timing, Oscillate waveform, Music Reactive's beat response) each confirming the result never exceeds Stage's per-fixture ceiling or the (not-yet-implemented until M8) combined budget's eventual input range. Full regression against all `Pulsation`/`PulsationGentle`-using Vibes.
**Physical-rig validation.** Confirm the reworked pulsation reads the same on the real washes/Spiders as the current global pulsation for at least the Vibes that used it before.

**Acceptance criteria.** No duplicate beat-wrap-detection code remains in `MotionEngine`. Stage has zero intensity-modulation code paths — confirm by code search, not inspection. All pulsation-using Vibes regression-pass. A deliberate complete-suppression state is structurally distinct from a modulation value in code (not merely "a modulation value that happens to read zero") and a test confirms a suppressed fixture is never flagged as a floor violation.

---

### M5 — Spider unified 16-lens topology + beat-stepped movement

**Scope.** Per the operator's refinement, a per-fixture relationship transform is useful but not sufficient as the sole architecture — it can only ever *derive* one fixture's pattern from the other's, which cannot express the requirements document's own worked example (one lens lit at a time, stepping L-Arm-A → L-Arm-B → R-Arm-A → R-Arm-B on successive beats). M5 therefore establishes **one flat, ordered 16-cell topology spanning both Spider L/R fixtures** (4 arms × 4 lenses: effectively `[L-A1..4, L-B1..4, R-A1..4, R-B1..4]`, exact physical ordering confirmed against the rig during implementation — see §3), replacing the current per-fixture-only 8-cell model. Two pattern-authoring modes sit on top of this *one* topology, not as separate architectures:

1. **Relationship-derived patterns** — author one 8-cell base pattern (reusing `SpiderPatternGenerator`'s existing five functions unchanged) and derive the other fixture's 8 cells via a transform (Identical/Mirrored/Complementary/Offset). The cheap, common case for symmetric choreography — carried over unchanged from the prior draft of this milestone.
2. **Global patterns** — author or generate a sequence directly over all 16 cells in arbitrary order, including cross-fixture, non-symmetric sequences such as the requirements document's own arm-to-arm stepping example. This is what makes genuinely coordinated, mirrored, complementary *and* occasionally independent cross-fixture behavior possible within one model, per the operator's explicit requirement to preserve all four.

Both modes produce the same shape of output — one ordered 16-cell color/activation array — so M6's choreography state machine, and any future pattern family, consumes exactly one contract regardless of which mode produced it. **This is the specific guard against implementing individual patterns as unrelated special cases:** a new pattern family is a new *producer* of a 16-cell array, never a new *consumer* contract. Also includes, unchanged from the prior draft: a new `SpiderMovementMode.BeatStepped` value reusing M4's shared stepper to produce discrete per-beat target jumps instead of Sweep's continuous oscillation — orthogonal to lens topology.

**Engine/Studio areas affected.** `Aurora.Show.Engines.MotionEngine` — `ApplySpiderLensAnimation` restructured around a new 16-cell topology type (replacing the per-fixture-only `SpiderLensLayout` as the Spider-L/R addressing contract; Spider C, which has no sibling fixture, keeps its existing 8-cell model unchanged), with a final split step producing each fixture's own 8-cell `SegmentColors` for Rig — Rig itself is unaffected, since it already receives one `SegmentColors` list per fixture regardless of how the Show layer computed it. `ApplySpiderMovement`'s mode switch gains `BeatStepped`. `Aurora.Show.Models.Profiles` (`SpiderMovementMode` gains `BeatStepped`; new relationship-transform field; new global-pattern authoring shape). **Studio's Motion tab gains controls for both pattern-authoring modes and beat-stepped movement within this same milestone** — not deferred — since interactive rig testing of exactly this capability is the explicit reason incremental Studio delivery matters.

**Reuse/refactor.** `SpiderPatternGenerator`'s five pattern functions remain untouched and fixture-agnostic, per the review's explicit recommendation against making them fixture-aware — both the transform step and the global-pattern mode are new, separate steps applied after (or instead of) calling them.

**Data-model changes.** New flat 16-cell topology addressing type. Relationship-transform enum/field (unchanged from the prior draft). New global-pattern authoring shape — whether that's a hand-authored ordered list, a small number of global pattern-generator functions analogous to the existing five, or both, is implementation design not fixed by this plan; the requirements document's own worked example is the minimum global pattern M5 must support directly, not merely enable in principle. New `SpiderMovementMode` value.

**Backward compatibility.** Default relationship is Identical (today's behavior) for any Vibe that doesn't author otherwise — all 32 existing Vibes continue producing mirror-identical L/R output unless/until a future Vibe redesign opts into a different relationship or a global pattern.

**Automated tests.** Transform unit tests (each of Identical/Mirrored/Complementary/Offset against a known base array). A test constructing the requirements document's own worked example end-to-end (L-Arm-A → L-Arm-B → R-Arm-A → R-Arm-B, one beat per step) as a global pattern, confirming correct per-fixture `SegmentColors` splitting from the unified 16-cell array. `BeatStepped` tests confirming discrete jumps aligned to detected beats, using M4's shared stepper's existing test harness as a base.
**Physical-rig validation.** Confirm the 16-cell topology's physical ordering (which arm is "first," DMX addressing direction) against the real Spider L/R pair before authoring any global pattern against it — an open implementation decision, not assumed here (see §3). Visual confirmation that Mirrored/Complementary/Offset and the global arm-to-arm example all read as intentional rather than broken, and that beat-stepped movement is perceptible without being jarring.

**Acceptance criteria.** All 32 Vibes unchanged (Identical default). A test profile demonstrates each of the four relationship types, the requirements document's worked global-pattern example, and `BeatStepped` movement. Studio's Motion tab exposes both pattern-authoring modes and is walked through against the live rig.

---

### M6 — Spider multi-stage choreography (Hold/Move, Build→Release)

**Scope.** The single largest new-code item in this plan: a state machine (hold-timer → active pattern/movement call → release-timer → regenerate) wrapping — not replacing — the existing pattern/movement functions and M5's unified 16-cell topology, reusable for both Spider L/R and Spider C. This is genuinely new work, not a refactor, per the review's explicit framing. The state machine operates generically over "the current pattern's 16-cell array," indifferent to whether M5's relationship-transform mode or global-pattern mode produced it — this is what M5's unified contract was built to enable. Coordinated, mirrored, complementary and occasional independent behaviors (the operator's explicit list) must all remain selectable pattern families within this one model, not reintroduced as separate mechanisms.

**Engine/Studio areas affected.** `Aurora.Show.Engines.MotionEngine` (new choreography state type, reusing the per-scope dictionary storage pattern already used for `_lensState`/`_movementSweepPhase`). `Aurora.Show.Models.Profiles` (new choreography-template authoring shape — hold/move duration ranges in beats/bars, probabilistic hold-vs-move selection, coordinated-vs-independent selection per the requirements document §5.1). **Studio's Motion tab gains template authoring controls within this same milestone** — default-to-all-with-exclusions, reusing the `EffectsEngineControl` laser-shape checkbox-list precedent per the requirements document §8 — not deferred to M11.

**Reuse/refactor.** Wraps M5's transform layer and the existing pattern/movement functions; does not modify them.

**Data-model changes.** New choreography-template type (the "Build → Hold/Move → Release" shape named in the requirements document §5.1, with configurable lens count/order/color/duration/movement per execution). Cycle-completion semantics (regenerate only after completing the natural cycle, target lifetime in steps as a soft target, not a hard maximum) are new engine state, not new profile fields alone.

**Backward compatibility.** No existing Vibe authors anything resembling this today (confirmed: no stage/cycle concept exists in the current catalog) — this milestone is purely additive; all 32 Vibes are unaffected until a future Vibe opts in.

**Automated tests.** State-machine transition tests (hold→move, move→release, release→regenerate, including the "target lifetime is not a hard maximum" semantics). Dark-repositioning tests (lenses off while arms safely reposition, no premature illumination — the requirements document's explicit §5.1 concern — using M4's suppression primitive, not a bespoke on/off flag). Cycle-completion tests confirming no mid-cycle regeneration. A test confirming each of coordinated, mirrored, complementary and independent behavior is reachable as an authored pattern family within this one state machine.
**Physical-rig validation.** This is the item most dependent on physical confirmation: whether a full Build→Hold/Move→Release sequence reads as musical and non-repetitive over 10–15 minutes (the capability matrix's own acceptance bar), and whether dark repositioning is actually invisible to the audience as intended.

**Acceptance criteria.** A test choreography completes a full Build→Hold/Move→Release cycle with varied lens count/color/order/duration across repeated executions, with no mid-cycle regeneration and no premature illumination during dark repositioning.

---

### M7 — Six-wash arbitrary canvas

**Scope.** Replace `BuildChaseSequence`'s hardcoded two-case switch (`TBarsOnly`/`AllWashes`) with a profile-authored ordered fixture list; add pair-exchange, ripple and multilevel-wave patterns operating generically over that list, reusing M4's shared stepper for timing. `ApplyChase`'s existing runner/stepping/color-distribution logic already treats its input as an opaque ordered list, so this is a config-shape change, not an engine rewrite.

**Engine/Studio areas affected.** `Aurora.Show.Engines.MotionEngine` (`BuildChaseSequence` replacement; new pattern functions for pair-exchange/ripple/wave, all using M4's suppression primitive for non-runner fixtures rather than each reinventing an on/off flag). `Aurora.Show.Models.Profiles` (`WashChaseSettings`/`ChaseScope` replaced or extended with an authored ordered-list representation, plus named-group convenience presets — backdrop/floor, T-bars, left three, right three, inner pair, outer pair, all six — per requirements §5.3). **Studio's Motion tab gains wash-canvas authoring controls within this same milestone** — not deferred to M11.

**Reuse/refactor.** `ApplyChase`'s core stepping loop is reused unmodified; only the sequence-construction step changes. Confirm during implementation that `ApplyChase`'s existing Stage-active filter (it already only ever treats Stage-granted-active fixtures as candidates) generalizes cleanly to the new arbitrary-subset model without change — the review found no code change needed here, only that the ownership split (Stage decides *which* fixtures may ever light this Vibe; Motion decides *which instant*) should be stated explicitly in the eventual spec update.

**Data-model changes.** New ordered-fixture-list authoring shape, with named-group presets as a convenience layer (mirroring M1's Stage group-to-per-fixture convenience pattern) — groups are never a hard limit per requirements §5.3.

**Backward compatibility.** `TBarsOnly` and `AllWashes` become two of the named presets rather than hardcoded cases — all 32 existing Vibes' current `WashChaseSettings` usage must resolve to the same ordered sequence as today.

**Automated tests.** Sequence-construction tests for each named preset plus at least one arbitrary custom subset. Pair-exchange/ripple/wave pattern tests. A regression test confirming the three-role (Primary/Secondary/Accent) distribution across six fixtures without Motion generating any new hue — direct enforcement of Decision 3's "Motion must not generate hues" boundary.
**Physical-rig validation.** Visual confirmation of pair-exchange (WL/WR→L1/R2→L2/R1) and wave/ripple patterns on the real six-wash rig, and that the brightness stays within whatever provisional ceiling Stage currently enforces during the transition steps.

**Acceptance criteria.** All 32 Vibes' wash-chase output unchanged. A test profile demonstrates pair-exchange, ripple and an arbitrary 3-fixture subset.

---

### M8 — Combined room-brightness budget

**Scope.** A post-composition clamp-down pass enforcing a maximum combined illumination budget, placed **after** Motion's modulation pass (M4–M7), not immediately after Stage's own composition (M2) — the review's key placement correction, since Motion can still change `Dimmer`/participation after Stage composes, and the budget must evaluate the actual composed result per the requirements document §4.

**Engine/Studio areas affected.** `Aurora.Show.ShowDirector` (new step after `_motionEngine.Evolve`, before the result reaches Rig). `Aurora.Show.Models.Profiles` (budget configuration — a single ceiling value plus per-fixture luminosity weights, since dimmer-percent-sum must not be equated with perceived brightness per the requirements document).

**Reuse/refactor.** New composition step; does not modify Stage's or Motion's own logic, only scales their already-composed output down when needed.

**Data-model changes.** New budget/weighting configuration, almost certainly living on `StageProfile` (Stage owns the budget per Decision 1/§2) but evaluated by `ShowDirector` after Motion runs — confirm the exact field placement during implementation; the ownership (who configures it) and the evaluation point (where it runs) are deliberately different per the review's finding, and both must be made clear in code, not just in this plan.

**Backward compatibility.** With no calibrated weights yet, the budget should ship with a conservative placeholder ceiling (per the requirements document's "start with a conservative calibrated model and refine against real room tests") that does not visibly clamp any of the 32 existing Vibes at their current output levels — verify this explicitly, since an overly aggressive placeholder would silently dim the existing regression baseline.

**Automated tests.** Clamp-down-only tests: combined output under budget is never scaled; combined output over budget is scaled down proportionally, never up; individual per-fixture ceilings remain authoritative even under budget scaling (never exceeded, never used as license to redistribute "saved" budget to other fixtures — the requirements document's explicit "never boost remaining fixtures" rule). Full regression confirming no existing Vibe is clamped at the placeholder ceiling.
**Physical-rig validation.** This milestone's numbers are entirely a physical-rig exercise — per-fixture luminous output measurement is required before the placeholder ceiling can become a real one. Ship the mechanism now; the calibration is a separate, explicitly flagged follow-up task, not part of this milestone's completion.

**Acceptance criteria.** Per the operator's explicit refinement, this milestone has two separate completion criteria that must never be conflated in status reporting, commit messages, or Studio UI labels — a placeholder budget must never be described as operationally calibrated:

- **Mechanism complete** (this milestone's actual scope): post-Motion budget enforcement implemented; individual fixture ceilings respected under all scaling; combined output never exceeds the configured budget; no upward compensation when fewer fixtures are active; automated tests validate the mechanism against synthetic over/under-budget scenarios; placeholder ceiling verified not to clamp any of the 32 Vibes.
- **Operationally calibrated** (explicitly out of scope for this milestone, tracked as a separate follow-up): fixture output characteristics measured on the physical rig; room brightness budget calibrated from those measurements; representative Vibes physically validated against the calibrated budget. Do not mark this milestone "done" in a way that implies this second state — flag it as outstanding every time the mechanism-complete state is reported.

---

### M9 — Color curated palettes

> **Superseded in part (Color simplification).** `Hybrid` generation (and `HueVariation`, `SaturationVariation`, `ReseedLooks`) was removed. Color has exactly two palette sources, Procedural and Curated, shown in Studio as PROCEDURAL / CURATED. The text below is the original milestone as built.

**Scope.** Add a curated palette catalog (hand-picked Primary/Secondary/Accent triples, including combinations chosen for Spider-friendliness under the current single-emitter renderer) and a hybrid mode seeding procedural drift from a curated starting point, per Decision 3. Confirmed by the architecture review to be new work — nothing to recover from history.

**Engine/Studio areas affected.** `Aurora.Show.Engines.ColorEngine` (new curated-lookup and hybrid-seeding paths alongside procedural generation). `Aurora.Show.Catalog` (new curated-palette catalog file, analogous in shape to the existing Laser geometry-shape catalog — a list of named, validated triples). `Aurora.Show.Models.Profiles` (`ColorProfile` gains a generation-mode selector: Procedural/Curated/Hybrid). **Studio's Color tab gains mode selection and curated-palette picking within this same milestone** — not deferred to M11, since the physical-rig validation this milestone needs (Spider-friendliness of curated combinations) depends on being able to pick them interactively.

**Reuse/refactor.** None directly reusable from history (confirmed absent); the Laser geometry-shape catalog is a structural precedent to follow (named catalog entries, not a new authoring paradigm), not code to share.

**Data-model changes.** New curated-palette catalog type; `ColorProfile` generation-mode field.

**Backward compatibility.** All 23 existing `ColorProfiles` entries default to Procedural mode explicitly; curated/hybrid are additive.

**Automated tests.** Curated-lookup tests (a named entry resolves to its fixed triple exactly). Hybrid tests (drift originates from the curated seed, diverges correctly over subsequent steps). A Spider-rendering test confirming at least one curated entry produces an acceptable single-emitter classification on each lens role (ties this milestone's output back to Rig's actual rendering policy rather than testing Color in isolation).
**Physical-rig validation.** Visual confirmation that curated Spider-friendly combinations actually read better under the single-emitter renderer than an arbitrary procedural draw — this is the entire justification for curating in the first place, and needs the real fixture to confirm.

**Acceptance criteria.** At least a handful of curated entries ship, each tested against Rig's actual Spider rendering; hybrid mode demonstrably starts from a curated seed and drifts procedurally afterward.

---

### M10 — Transition: independent Color/Stage cadences

**Scope.** The most structurally invasive change in this plan. Split the current shared `GeneratedLook`/single-blend-clock model into two independently-timestamped layers (a Color layer, a Stage layer), each blended on its own clock and merged per-fixture at render time — the review's recommended design, chosen over running two `TransitionEngine` instances writing into one shared object (which risked a half-updated-state read mid-tick that nothing in the current code makes safe).

**Engine/Studio areas affected.** `Aurora.Show.Engines.TransitionEngine` (potentially two cooperating instances or one instance managing two independent clocks — exact shape is implementation design, not fixed by this plan). `Aurora.Show.Models.ShowDirectorModels` (`GeneratedLook` split into two layers). `Aurora.Show.ShowDirector` (`GenerateLook`, `BlendLooks`, `BuildBlendedIntent` updated to merge two independently-blended layers per fixture). Motion is unaffected — it remains decoupled from both clocks, as it already structurally is today.

**Reuse/refactor.** `TransitionEngine` itself is confirmed by the review to have no Color/Stage-specific logic — it's a reusable blend-clock primitive already; this milestone is about how many instances of it run and what each one blends, not about rewriting it.

**Data-model changes.** `GeneratedLook` (or its successor) becomes two independently-timestamped records rather than one. Any code reading `GeneratedLook` as a single atomic snapshot must be updated to read the merged, per-fixture result instead — audit all call sites, not just `ShowDirector`'s own.

**Backward compatibility.** When a Vibe's `TransitionProfile` specifies the same cadence for Color and Stage (true of all 32 existing Vibes today, since the distinction didn't exist until now), the two-layer model must produce output identical to the current single-clock model. This is the regression bar for this milestone, and it is a strict one — any visible difference for an existing Vibe is a defect.

**Automated tests.** Equal-cadence regression (all 32 Vibes, byte-identical output). Differential-cadence tests (a synthetic profile with Color blending faster than Stage, confirming no half-updated read and no visual tear). Handover tests confirming the combined-budget check (M8) still sees the correct transient composed output during an active blend, per the requirements document's explicit "including transient overlapping looks during handovers."
**Physical-rig validation.** Visual confirmation that a differential-cadence Vibe (once one is authored, post-plan) reads as intentional rather than glitchy — deferred to the eventual Vibe redesign, but the underlying mechanism should be demonstrated on the rig with a test profile before that redesign begins.

**Acceptance criteria.** All 32 Vibes byte-identical. A synthetic differential-cadence profile demonstrates independent Color/Stage evolution with no correctness regression under the combined budget or during a handover.

**Implemented design (M10).** The open mechanism question resolved as *one `TransitionEngine` instance per layer*, owned by `ShowDirector` (`_colorClock`, `_stageClock`) — the engine is unchanged apart from a seedable constructor, and no new engine exists. `GeneratedLook` is gone: `ColorLook` (palette, seed hue) and `StageLook` (a `StageComposition`) each have their own current/next pair. Because a colour belongs to *both* layers (Stage's role, Color's palette), each colour-weighted fixture's palette **role is now rolled by `StageEngine.Plan`** (`StageFixtureState.Role`, same draws in the same order as before) and colours are resolved at frame time against the live palette. `TransitionProfile.StageCadence` (`LayerCadence?`, null in every catalog profile) is the opt-in: null → *linked* — Stage reads Color's clock, one blend starts both, and the frame is built exactly as before (the equal-cadence bar is enforced by `GoldenRegressionTests`: seeded hashes of every tick for all 32 Vibes through a handover, a forced look, a tuned Color override and a second handover, recorded from the single-clock director before M10 and unchanged after). Set → the profile's own fields schedule Color and `StageCadence` schedules Stage. Handovers, Next and linkage changes force both layers; tuning one profile forces only its layer when separate. The Spider-arm hold is released when every *forced* blend has settled.

---

### M11 — Studio consistency pass

**Scope.** Per the operator's explicit refinement, Studio controls for M3, M5, M6, M7 and M9 each ship within their own milestone, not here — M11 is no longer where new controls are first introduced. Its scope is now a final audit across everything M2–M9 already added to Studio: confirm one consistent idiom per control type (fixture chips from M2's Stage-tab reuse, checkbox-lists from the Effects precedent used by M6/M7/M9, range/probability sliders), confirm collapsible-section usage is consistent across the Motion and Color tabs rather than ad hoc per milestone, and remove any placeholder or inconsistent control left over from incremental delivery. This milestone produces no new engine capability and exposes nothing that wasn't already live and rig-tested by the time it starts.

**Engine/Studio areas affected.** `Aurora.UI`'s `MotionEngineControl`, `ColorEngineControl` and `StageEngineControl` — audit and polish only, no new engine changes.

**Reuse/refactor.** Nothing new to reuse — this milestone's job is confirming M2–M9 already reused the right precedents (Rig-page chips, `EffectsEngineControl`'s checkbox-list) consistently, not introducing another one.

**Data-model changes.** None — this milestone is Studio-only consistency work.

**Backward compatibility.** `Aurora.UI` has no test project; verified by build and manual walkthrough only, same limitation the project already carries for all prior Studio work (noted repeatedly in `BACKLOG.md`, not a new gap introduced here).

**Automated tests.** None possible at the UI layer per the existing project constraint; nothing new to validate at the engine level either, since M2–M9 already own that.
**Physical-rig validation.** One full walkthrough of every Studio tab touched by M2–M9, confirming consistent idiom and no regressions introduced by the audit itself.

**Acceptance criteria.** Every control added in M2, M3, M5, M6, M7 and M9 uses one of the established idioms (chip selection, checkbox-list, range/probability slider) with no bespoke one-off control remaining; collapsible-section usage is consistent across tabs; no placeholder control from incremental delivery is left in place.

**Implemented (M11).** Scope held to correctness and consistency; no engine capability was added. (1) `ProfileValues` (`Aurora.Show`) — reflection-based value comparison of profiles, because record equality compares lists and dictionaries by reference; it replaces name- and reference-based matching in every tab's picker and in the director's look-change checks (fixing the Stage fixture-map issue found at M10, and a related one for Color's palette list). Pickers are re-evaluated after each edit, prefer the profile's own name when catalog entries share settings, and no longer keep a catalog name on an edited Stage profile. (2) Data preservation: Motion no longer drops the other scope's Spider movement or lens animation on an edit (the scope switch used to copy one scope's settings into the other); the Transition cadence editor keeps music quantization and minimum reliability, which it does not expose. (3) Honest preview: the Color tab states, per mode, that the future columns are an illustration (random draw) or absent (Hybrid). (4) Stage tab: the budget card names what is exempt. Follow-up corrections: the Motion editor now loads and saves Fixed, Sweep and Beat-stepped as themselves (a Fixed scope used to load as Sweep and was saved back that way); and Studio gained **Reset &lt;Engine&gt;** next to the whole-Vibe Reset (renamed **Reset Vibe** on Studio), because the picker cannot say which catalog entry is the Vibe's own. Visual consistency was audited from source (caption/label/heading sizes, segmented-button idiom, conditional visibility) — no change was needed beyond the above; running-app review is pending.

## 3. Cross-cutting risks and genuinely unresolved decisions

- **M4's pulsation-to-modulation migration carries real regression risk.** It's the one place where "formalize and scope the existing behavior" could drift into "change the existing behavior" if the re-expression of `Pulsation`/`PulsationGentle` isn't verified fixture-by-fixture against the current global behavior. Flagged as the highest-risk single step in the early milestones.
- **M8's budget-ownership field placement needs an explicit implementation decision**, not just a plan-level note: who configures the budget (Stage, per Decision 1) and where it's evaluated (`ShowDirector`, after Motion, per the review's finding) are different places in the code, and the field needs to live somewhere that makes that split legible rather than accidental.
- **M10 is the largest open structural question in this entire plan.** This plan adopts the review's recommended design (two independently-timestamped layers) per Decision 5, but "subject to technical design" in the decision's own wording means the exact mechanism — one `TransitionEngine` managing two clocks vs. two cooperating instances — is not fixed here and should be a short, explicit design step before M10's implementation begins, not discovered mid-implementation.
- **Decision 2's accepted safety trade-off (no hardcoded Spider-C/Laser-Cinema guard) should be re-confirmed once Laser Cinema is physically authored and tested**, per the architecture review's own note — this plan does not revisit that decision, but flags it as worth a deliberate "does this still feel right" check once there's a real Vibe to test it against, not just the Stage-authoring mechanism in isolation.
- **No decision was given on Spider's single-emitter-vs-dual-emitter rendering policy** (gap assessment item 9) — this plan does not schedule any work against it. If a future physical-rig session reopens the question, it would land as a Rig-layer change orthogonal to every milestone above, not a reason to resequence this plan.
- **Physical-rig calibration numbers (M8's budget ceiling, M6's choreography "feel," M5's beat-stepped movement perceptibility, M9's curated-palette Spider-friendliness) are the plan's actual critical path for creative validation**, even though they don't block code from shipping. Each milestone ships its mechanism without its numbers; treat "mechanism shipped" and "validated on the rig" as two distinct, separately-tracked completion states per milestone, not one. M8 in particular must never report "mechanism complete" as "operationally calibrated" — see M8's acceptance criteria.
- **M5's 16-cell topology's physical ordering is an open implementation decision, not assumed by this plan.** Which arm is addressed first, and in which direction, needs confirming against the real Spider L/R pair's DMX addressing before any global pattern is authored against it — get this wrong and a "left to right" pattern reads as arbitrary on the rig. Flagged for confirmation during M5, not blocking approval of this plan.
- **M5's global-pattern authoring shape (hand-authored ordered list vs. a small set of generator functions, or both) is deliberately left as an implementation-time design choice**, not fixed here — this plan commits only to the minimum bar (the requirements document's own worked example must run end-to-end), not to a specific authoring mechanism.
- **M1's compatibility-shim overlap-resolution logic may turn out to be dead code.** Whether any of the 32 existing Vibes actually author two enabled, overlapping Stage groups simultaneously (as opposed to the priority mechanism merely existing to resolve a case nothing currently exercises) is unconfirmed — check this early in M1, since if nothing exercises it, the shim's internal resolution logic can be simplified rather than faithfully ported.
