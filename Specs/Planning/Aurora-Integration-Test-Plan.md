# Aurora — Integration Test Plan (M0–M11)

**Status:** prepared, **not yet executed**. Nothing below has been run on the rig or in a running Studio; every "Expected" is a prediction from the specs and the automated tests, not an observation. Do not mark the engine program validated until this plan has been worked through and its findings log closed.

**Purpose.** The engine milestones were each tested in isolation by automated tests. This plan covers what automation cannot: the running Studio, physical fixtures, perception, and long-running or degraded operation — and the interactions between milestones that were only tested pairwise. It deliberately does **not** repeat what the automated suite already proves; each section names that coverage so a tester can skip it.

**Out of scope.** Redesigning the 32 Vibes. Findings feed that work; they do not start it.

---

## 0. How to use this plan

### 0.1 Automated baseline (run first, every session)

```
dotnet test Aurora.Show.Tests/Aurora.Show.Tests.csproj          # expect all pass (707 at M11)
MSBuild Aurora.UI/Aurora.UI.csproj -p:Platform=x64               # VS MSBuild; dotnet build cannot build Aurora.UI
```

`GoldenRegressionTests` is the tripwire: seeded per-tick hashes of all 32 vanilla Vibes. If it fails, stop — something changed single-cadence output, and no physical result is comparable until that is understood.

### 0.2 Test record format

Each test has: **ID · Rig** (R = physical rig required, P = preview/Studio only, A = automated, A+R = automated for logic, rig for perception) · **Setup · Procedure · Expected · Pass/fail**. Tests marked **A** are listed so you know they exist; do not repeat them by hand.

### 0.3 Priority

- **P1** — high-risk interaction or safety (arms, brightness, blackout, long-run). Do first.
- **P2** — core capability on the rig.
- **P3** — polish and perception.

### 0.4 Rig and tooling notes

- Fixtures: washes WL, WR, L1, L2, R1, R2; Spot; Spider L, Spider R, Spider C; two lasers (front, back); haze (Atmosphere, address 510).
- **Spider C Arm A is damaged and must never move; Arm B is fixed by design.** Any test that shows Spider C arm motion is an immediate **P1 fail** — stop the run.
- Use `Studio → TUNED` (copies source) to capture any synthetic profile worth keeping; Studio overrides are session-only.
- Use time scale 1× for perception tests, 10×/50× only for cadence/endurance observation.
- Photograph or screen-record Studio states you want to compare later; there is no screenshot harness.

### 0.5 Findings log

Record every deviation in the table at the end of this file (§11) the moment it is seen, with the test ID. A finding is closed only when a correction is committed **and** the originating test is re-run. Severity: **S1** safety/data loss/hardware risk; **S2** wrong behaviour; **S3** UX/perception; **S4** note.

---

## 1. Studio functionality and profile editing

*Automated:* `ProfileValuesTests` (value matching, nested equality, null≡empty, scope-preserving `WithEntry`, movement-mode round trip, per-engine override removal, director look-change detection), `ProfileSourceTests` (every catalog profile emits every set property), `CuratedPaletteTests` (Color profile matching), `LayerCadenceTests` (source emission of `StageCadence`). *Not automated: anything on screen.*

| ID | Rig | P | Test |
|---|---|---|---|
| 1.1 | P | P1 | **Picker truthfulness after load.** Setup: Studio, no overrides. Procedure: for each of the five tabs select every catalog profile in turn, navigate to another tab and back. Expected: the picker names the profile just chosen (including "twin" profiles: a Color `…Muted` variant, the Transition entries that share settings) — never a neighbour. Pass: name matches every time. |
| 1.2 | P | P1 | **Tuned marks and un-marks.** Procedure: on each tab move one control; picker → "— custom —", footer shows TUNED. Move it back to its catalog value. Expected: picker names the catalog profile again. Fail: picker stays custom after an exact return, or keeps a catalog name while a value differs. |
| 1.3 | P | P1 | **Edit preserves the rest.** Setup: Motion `Curtain · Static Position`. Edit Spiders-scope movement (enable, Sweep, change range). Expected: Spider C stays at its commissioned position (Arm A 0°, Arm B −6°) — verify on the rig with a tape/angle gauge; use the Curtain profile in Preview first. Fail: Spider C moves or changes position. (**S1** if Arm A moves.) |
| 1.4 | P | P1 | **Motion movement modes.** Setup: any Motion profile. Procedure: Fixed → set Arm A/B tilts → Sweep → Beat-stepped → back to Fixed. Expected: each mode shows its own controls; the Fixed tilts are still what was set; switching modes never changes another mode's values; a profile authored Fixed loads as Fixed. |
| 1.5 | P | P2 | **Lens-animation scope switch.** Procedure: enable lens animation on Spiders, set pattern X; switch scope to Curtain, set pattern Y; switch back. Expected: each scope keeps its own settings; Curtain does not inherit Spiders'. |
| 1.6 | P | P2 | **Reset Vibe vs Reset Engine.** Setup: tune Color and Stage. On Stage tab choose **Reset Stage**. Expected: Stage returns to the Vibe's own profile, Color stays tuned, TUNED still shown; Reset Stage is now disabled; **Reset Vibe** clears everything, returns time to 1× and clears UV/Haze/Strobe previews. Also: Reset Engine is disabled on a tab with no override and hidden on Vibes/Rig. |
| 1.7 | P | P2 | **Stage fixture roster.** Select one, several, mixed-configuration fixtures; check the "(mixed)" labels, baseline midpoint text, enabled dimming, coordination partner list (excludes self), horizontal scrolling at the smallest window you use. Edit Min on a mixed selection: only Min changes on each; Spider LensRoles survive. |
| 1.8 | P | P2 | **Transition tab.** Linked ↔ Separate; Color and Stage editors; Timer/Music/Manual conditional sections; Quiet Suppression appears only when a layer is on Music; the "within a Vibe only" caption is visible. Switch a Music cadence to Timer and back: music quantization/reliability authored in a catalog profile are retained (inspect via TUNED source). |
| 1.9 | P | P3 | **Visual pass (all tabs).** Spacing, clipping, scroll behaviour, caption/label consistency, tab-switch speed, no stale values after Reset, window resize. Record anything uneven. This is the pending "visual check" from M2–M11. |
| 1.10 | P | P2 | **TUNED source.** Tune each engine, press TUNED, paste into a scratch file: compiles-looking C#, contains every changed setting, no leftover catalog `Name`. |

---

## 2. Color generation — procedural and curated

*Automated:* `ColorEngineProgressionTests` (Drift full-wheel travel, Random minimum separation and coverage, Hue Step, Harmony, saturation, removed-feature guard), `CuratedPaletteTests` (catalog integrity, exact curated output, equal probability, no immediate repeat, determinism, Spider-distinct flags rendered through the real Spider renderer), golden hashes (procedural unchanged). *Not automated: perception and the preview.*

| ID | Rig | P | Test |
|---|---|---|---|
| 2.1 | P | P2 | **Preview honesty.** For each source (Procedural Drift, Procedural Random, Curated) read the preview caption: Drift and Random say "illustration only", Curated says random picks. Watch several real looks (10×): none is promised by the preview. |
| 2.2 | P | P2 | **Source switching.** Procedural → Curated → Procedural: only the configuration region changes; the swatches, wheel and sample strip stay at the same screen position and size. |
| 2.3 | R | P1 | **Curated palettes on the Spider (the reason for curating).** Setup: a stage lighting Spider L/R with LensRoles; Curated, all palettes then Spider-friendly subset. Procedure: step through each palette. Expected: Spider-distinct palettes show three distinguishable colours on the lenses; wash-leaning palettes (`ember-gradient`, `deep-ocean`, `orchid`, `meadow`, `cobalt-mono`, `rose-gold`) collapse to near one colour on the Spider and read well on washes. Pass: your eye agrees with the flags. Record any palette whose flag you dispute (S3). |
| 2.4 | R | P2 | **Pale accents.** `red-alert`, `green-machine`, `blush`, `citrus` have pale accents that should render as the white emitter on a Spider. Confirm they read as white, not as a dull colour. |
| 2.5 | R | P2 | **Random feel.** Procedural Random at each Hue Step on a Spider for 5 minutes. Expected: every look is a clear change from the last (never a near-repeat) and uses the whole wheel. |
| 2.6 | R | P3 | **Brightness/dimmer interaction.** Brightness (HSV) vs Stage intensity: lowering Brightness shifts colour on washes (known); confirm it is acceptable, or note for the Brightness-vs-Dimmer ownership decision still open from the colour plan (S4). |

---

## 3. Stage participation, intensity envelopes and coordination

*Automated:* `StageEngineTests` (Fixed/Random envelopes, ceilings, Synchronized/Opposing, disabled fixtures, role rolls), `LayerCadenceTests` (participation and ceilings across overlapping blends), `GoldenRegressionTests`. *Not automated: how it looks and the roster UX.*

| ID | Rig | P | Test |
|---|---|---|---|
| 3.1 | R | P2 | **Envelope reads as intended.** A Stage with washes Random 0.2–1.0 and others Fixed. 5 minutes at 1×. Expected: levels visibly vary within bounds; Fixed fixtures stay constant; individual ceilings (set WL 0.5) are never exceeded when measured with a lux meter or by comparison. |
| 3.2 | R | P2 | **Coordination.** WL↔WR Synchronized then Opposing. Expected: the pair moves together/inversely; delete the partner → falls back to Independent (no error). |
| 3.3 | R | P2 | **Disabled/absent fixtures stay dark** through every blend and Vibe handover (also covered by automation; this confirms nothing flickers on at the hardware). |
| 3.4 | R | P2 | **Role colours.** Wash colour weights 100% Primary on some, mixed on others: roles hold for a composition and only change at Stage's cadence. |

---

## 4. Motion intensity modulation and musical synchronization

*Automated:* `MotionModulationTests`, `MusicalSteppingTests` (clock, step counter, fallback at last tempo), golden hashes. *Needs a real music source for the rest.*

| ID | Rig | P | Test |
|---|---|---|---|
| 4.1 | R | P2 | **Modulation kinds** (Rise & Hold, Oscillate, Music-reactive) scoped to different fixtures, with music at 100–140 BPM. Expected: each rule moves only its fixtures; first-listed rule wins where two name one fixture; no stacking. |
| 4.2 | R | P1 | **Beat lock loss and recovery.** Play steady music, start a beat-stepped chase/lens animation, then stop the music (or unplug audio). Expected: stepping continues at the last tempo (no stall, no burst); on resume it re-locks without a visible jump. Pass/fail on perception; note recovery time. |
| 4.3 | R | P2 | **Quiet suppression.** Music on a Music-trigger Transition; pause music > the suppression window. Expected: no look changes while quiet; resumes after. |
| 4.4 | R | P3 | **Timer-only fallback** (no audio device): the whole show runs on timers; nothing waits for audio. |

---

## 5. Spider L/R and Spider C choreography

*Automated:* `SpiderChoreography*Tests`, `SpiderPatternGeneratorTests`, `MotionEngineSpiderTests`, `SpiderSuppressionTests`, `SpiderCExperimentalProfileIntegrationTests`, `LayerCadenceTests` (arms undisturbed by Color/Stage regeneration; held until every forced blend settles). *The mechanical parts are only testable on the rig.*

| ID | Rig | P | Test |
|---|---|---|---|
| 5.1 | R | P1 | **Arm range and limits.** Beat-stepped movement with band ±22.5° (default) then the widest you intend to use, on all four L/R arms. Expected: no stalling, grinding, or hitting a stop; ±45° is the hardware maximum. Record each arm's usable range. |
| 5.2 | R | P1 | **Spider C never moves.** Run every Vibe/profile that touches the Curtain scope, plus a Spider choreography and beat-stepped movement on Spiders. Expected: Spider C arms stay at the commissioned positions throughout. |
| 5.3 | R | P1 | **Handover arm protection.** Sweeping/choreographed Spider L/R; press a new Vibe, Phase, Next, and tune a Color/Stage profile. Expected: arms hold (no snap to a new target) and resume smoothly once the blend ends. Repeat with separate Color/Stage cadences (blend 4 s / 1 s): arms stay held for the **longer** blend. |
| 5.4 | R | P2 | **Logical 16-lens order against the real pair.** Which lens is physically first on each Spider; whether Mirrored reads as stage-centre mirror; each unit's REV/tilt-inverse. Author the mapping before using any global pattern for real (S2 if the order is wrong — it is a Rig-patch fix, not a Motion one). |
| 5.5 | R | P2 | **Choreography over 10–15 minutes.** Build → Hold/Move → Release with dark repositioning enabled. Expected: musical, non-repetitive, repositioning invisible to an audience viewpoint (stand where guests do). |
| 5.6 | R | P2 | **Motion-suppressed Spider** stays dark while its arms hold or move; a Stage-disabled Spider parks at centre. |
| 5.7 | P | P3 | **Relationship vs Global topology authoring in Studio**, parametric template selection, nested settings through Tuned/Reset. |

---

## 6. Six-wash spatial choreography

*Automated:* `WashChoreographyTests` (patterns, direction, subsets, Stage participation, colour modes, shared clock).

| ID | Rig | P | Test |
|---|---|---|---|
| 6.1 | R | P2 | **Pair exchange** (WL/WR → L1/R2 → L2/R1), **ripple**, **build/release**, **intensity wave** at 1 beat and 2 beats. Expected: the physical order matches the fixture names; brightness stays within Stage's limits through every step. |
| 6.2 | R | P2 | **Three-colour travel.** Colours deal in turn along the order; read as intentional, not random. |
| 6.3 | R | P1 | **Choreography + Stage regeneration.** A running chase while Stage recomposes every 8 s (separate cadence). Expected: the chase does not restart or skip (automation proves the logic; confirm by eye). |
| 6.4 | P | P3 | **Studio:** fixture chips, click-order, presets, direction, clock, Tuned/Reset. |

---

## 7. Independent Color/Stage cadences and Vibe handovers

*Automated:* `LayerCadenceTests` (independent timers/blends/progress, Color-only and Stage-only regeneration, role stability, no torn frames, motion continuity on every Vibe's Motion plus synthetic sweep/choreography/chase profiles, handovers, music-driven layers, linked/separate switching, determinism), `GoldenRegressionTests` (all 32 Vibes byte-identical).

**Synthetic profile (use as written):** Transition override, **Separate**: Color Timer 20 s / blend 4 s; Stage Timer 8 s / blend 1 s. Stage override: six washes Random 0.2–1.0, colour weights 1/1/1. Color: Procedural Drift, Fast, Triadic, Saturation/Brightness 100%.

| ID | Rig | P | Test |
|---|---|---|---|
| 7.1 | R | P1 | **Reads as intentional.** Run the synthetic profile 10 minutes. Expected: palette changes slowly, composition changes faster, neither stalls the other; no flash, no half-changed frame. This is the one mechanism check M10 left for the rig. Record your verdict (S3 if it reads as glitchy). |
| 7.2 | R | P2 | **Blend landing mid-blend.** Watch for Stage changes that complete while a Color blend is in progress: colour should continue smoothly. |
| 7.3 | R | P1 | **Handover with separate cadences.** Switch Vibe repeatedly (including mid-blend). Expected: both layers blend to the incoming Vibe together; cadences resume afterwards; no fixture lights that neither Vibe lights. |
| 7.4 | P | P2 | **Linked ↔ Separate toggled live in Studio** while running: no freeze, no stuck blend, picker/readout sensible. |
| 7.5 | R | P2 | **Music-driven Stage** (Beat trigger, cooldown 6 s) with Color on a timer: Stage changes on the beat, Color unaffected; with no audio, Stage waits. |
| 7.6 | R | P3 | **Equal-cadence sanity.** Run an unmodified vanilla Vibe 10 minutes: indistinguishable from before M10 (the golden test proves it; this is the human check). |

---

## 8. Combined room-brightness budgeting

*Automated:* `RoomBudgetTests` (estimate, enforcement, exemptions, release), `LayerCadenceTests` (budget holds on every frame during overlapping blends). **All weights and the ceiling are provisional; nothing here is calibrated until 8.1–8.3 are done.**

| ID | Rig | P | Test |
|---|---|---|---|
| 8.1 | R | P1 | **Measure fixture contributions.** With a lux meter at the dance floor and the room dark: each wash at full white, Spot, each Spider (all lenses lit), UV. Compute relative contribution; compare with the provisional weights (Wash 1.0, Spot 0.6, Spider 1.2, UV 0.15). Record measured values (finding S3 per large discrepancy). |
| 8.2 | R | P1 | **Set the ceiling for the room.** Representative scenes (all washes full, Spiders + Spot, strobe-free). Find the maximum combined brightness acceptable for the space, then enable the limit at that level. |
| 8.3 | R | P1 | **Enforcement is invisible below, firm above.** Below the limit output is unchanged; above it everything dims together with relative balance kept; easing back takes the configured seconds; a fixture switching off does not make the rest leap brighter. |
| 8.4 | R | P2 | **Exemptions.** A manual white strobe burst and UV lighting a dark wash are not reduced; lasers and haze unaffected; a strobe or UV on a *lit* wash **is** budgeted with it. |
| 8.5 | P | P2 | **Live readout** (Stage tab) agrees with what you see: estimate, "turned down to N%". |
| 8.6 | R | P1 | **Budget during handovers and separate-cadence overlaps:** no frame brighter than the limit (use a camera on a fixed exposure and compare against a locked-ceiling run). |

---

## 9. Effects, manual controls and precedence

*Automated:* `EffectsEngine*Tests` (Laser, UV, Strobe, Atmosphere), `RoomBudgetTests` (exemptions), `LayerCadenceTests` (Blackout wins over both layers; manual UV unaffected by cadences).

| ID | Rig | P | Test |
|---|---|---|---|
| 9.1 | R | P1 | **Blackout precedence.** Press Blackout during blends, strobe, UV, laser, and a Spider choreography. Expected: everything dark at once (haze keeps its pump state by design); the show resumes underneath on release with no restart. |
| 9.2 | R | P2 | **UV** Washes Glow vs Full Room (blacklight: Spot and Spiders go dark); fades rather than snaps; per-fixture UV intensity still an open item (S4). |
| 9.3 | R | P2 | **Strobe** White (wins the burst) and Current-colour (merges onto show-lit washes); Spider strobe is not reached (by design). |
| 9.4 | R | P2 | **Lasers**: front/back clip content, shuffles, and the clip companion bank; Effects tab Tuned/Reset; lasers unaffected by Stage/Color cadences. |
| 9.5 | R | P2 | **Haze** presets hold and are re-emitted; density commissioned in the dark; Blackout does not purge. Confirm the pump/fan DMX behaviour against the fixture. |
| 9.6 | R | P2 | **Manual (Rig page) override** + a running show: manual wins for selected fixtures, nothing else disturbed; leaving Manual restores the show. |

---

## 10. Full-system endurance and failure scenarios

*Automated:* `ShowServiceTests` (fault → all-dark intent, shutdown), golden hashes. *Soak and degradation are rig-only.*

| ID | Rig | P | Test |
|---|---|---|---|
| 10.1 | R | P1 | **Four-hour soak.** All five engines live: a representative Vibe sequence, music, haze, one Spider choreography Vibe, budget enabled. Watch CPU/memory, DMX output stability, thermal state of fixtures, arm temperature/wear sounds. Pass: no drift in behaviour, no leaks, no dropped output. |
| 10.2 | R | P1 | **No audio / audio lost mid-show.** Expected: falls back to timers, no freeze, recovery on reconnect. |
| 10.3 | R | P1 | **No DMX hardware / interface unplugged / replugged.** Preview keeps running; reconnect resumes. |
| 10.4 | R | P2 | **Failed fixture** (unplug one wash, then Spider L): it goes dark; the rest are unaffected; haze pump closed if the haze fixture is lost. |
| 10.5 | R | P1 | **Rapid operator abuse.** Click Vibes/Phases/Next quickly, toggle Linked/Separate, Reset Engine/Reset Vibe, Blackout on/off while blending. Expected: no exception, no stuck freeze (arms eventually move), no stuck blend. |
| 10.6 | R | P2 | **Shutdown/restart** during a blend and during Blackout: clean exit, lights safe, relaunch starts clean. |
| 10.7 | R | P2 | **Party-length run (~4 h) on the 32 vanilla Vibes** by phase (Sunset → Afterglow) at 1×: note which Vibes feel wrong — raw input for the Vibe redesign, not fixes. |

---

## 11. Findings log

Copy a row per finding. Keep the closed rows; they are the record of what the program found.

| # | Test ID | Date | Observer | Sev | What was seen | Expected | Suspected cause | Correction (commit) | Re-test result |
|---|---|---|---|---|---|---|---|---|---|
| F1 | | | | | | | | | |

**Closing criteria.** All P1 tests executed and passed or their findings closed; all S1/S2 findings closed and re-tested; 8.1–8.3 done (budget calibrated) or the budget explicitly left disabled; Studio visual pass (1.9) recorded; `Aurora-Engine-Implementation-Plan.md` "Pending validation" list updated to match. Only then may the engine program be recorded as validated and the Vibe redesign begin.
