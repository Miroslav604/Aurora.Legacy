# Aurora — Fixture Creative Capability Matrix

**Status:** Working design assessment for operator review and Claude code verification  
**Purpose:** Assess creative potential by fixture family, identify gaps between hardware and Aurora, and prioritize engine improvements before redesigning 32 Vibes.  
**Evidence labels:** **Observed** = reported physical test; **Code-reviewed** = implementation shared or assessed in conversation (may have changed); **Proposed** = design direction, not implemented; **Verify** = requires source inspection or rig test.

## 1. Operating principles

- Aurora is a **DJ/house-party lighting system**. Optimize for musicality, visual distinction, autonomous 10–15 minute Vibes, and controlled room illumination.
- Preserve **Vibe → one profile per engine** and the existing five Studio tabs. Enrich profiles with permitted generative ranges, behaviors and optional parametric templates; **do not add a repertoire of sub-Vibes**.
- **Color** produces Primary/Secondary/Accent; **Stage** owns fixture participation, intensity behavior and room brightness; **Motion** owns spatial animation, lens choreography and arm movement; **Transition** owns change scheduling/blending; **Effects** remains operator-controlled; **ShowDirector** coordinates.
- Fixture participation is fixed within a Vibe; temporary illumination changes during chases are Motion, not participation changes.
- Transition supports independent Color/Stage/Motion cadences and a unified handover mechanism; the **incoming Vibe** defines its handover.
- Sunset/Moonlight/Starbound/Afterglow indicate the **party's energy progression**, not required hue families. Operator selects Vibes manually.
- Calibration and mechanical/laser safety constrain creative output. Do not treat a mathematical DMX setting as a validated visual result.

## 2. Fixture-family capability matrix

| Family / inventory | Physical creative vocabulary | Observed / evidenced Aurora support | Desired creative tests | Gaps / verification needs |
|---|---|---|---|---|
| **Spider L/R — 2 × dual-arm RGBW Spiders (16 lenses total)** | Four independently moving arms, four discrete RGBW emitters per arm; narrow beams; lens activation order, density, color, trajectories, holds, music response. Haze can enhance visible beams. | **Code-reviewed:** Fixed/Sweep movement; lens patterns Chase, Alternating, Mirror, CenterOut, Converging; direction, runner size, envelope and beat/bar/timer settings. **Observed:** repetitive left/right sweeps and simple chases in Starbound. | Full 16-lens synchronized/mirrored/offset/continuous patterns; beat-stepped arms; stationary holds with active lenses; generative patterns and parametric build→move→release sequences; kick/snare accents; safe target-angle generation. | **High:** shared musical clock and event consumption; spatial lens topology; coordinated pattern-cycle regeneration; multiple compatible choreography families; movement trajectories beyond Sweep; arm/fixture relationships; fixture-specific output color policy. **Verify:** actual independent DMX lens and arm control, travel/speed limits. |
| **Spider C — 1 × dual-arm RGBW Spider behind curtain (24 lenses across all three Spiders)** | Crisp light patterns projected on curtain; discrete emitters are visible as separate colored dots when mixed. Arm movement has little value for room beams. | **Observed:** Arm A damaged, nominal fixed 0°; Arm B fixed −6°; good curtain chase/ambient layer; WL/WR often overpower curtain. **Code-reviewed:** lens roles and scoped lens animation. **Observed bug:** tuning sometimes resets B arm; fade-out may reposition arm too early. | Sparse atmospheric patterns, beat-linked build/hold/release, cascading lens patterns, color changes without muddy mixed-emitter dots; balance curtain against washes. | **High:** fixture-specific mechanical lock, arm-position preservation through tuning/handover, precise curtain intensity hierarchy, parametric lens choreography. **Verify:** exact lens ordering and color-rendering choices on curtain. |
| **Washes — 4 T-bar + WL/WR, 6 × Betopper LPC1218 RGB+Lime+Amber** | Broad colored illumination; spatial gradients, traveling color waves, intensity chases, pair exchanges, gentle ambient drift and music response. Richer continuous color mixing than Spiders. | **Code-reviewed:** group Stage intensity bands and Same/Split/Alternating/Mirror; limited Wash Chase. **Observed:** WL/WR Color Flow/Duet effective; duet makes interesting curtain-fold contrast. Six washes at 10% already too bright; T-bars at 10% too bright; backdrop-only at 10% acceptable in one test. | Six-wash gradients, wash-pair exchange (WL/WR→L1/R2→L2/R1), waves, ripples, color swaps, beat accents; independent fixture intensity and coordinated/opposing relationships. | **High:** individual fixture participation and intensity/role authoring; spatial wash ordering; shared sequencing primitives where useful; calibrated combined brightness budget. **Verify:** fixture placement/order and perceptual intensity under daylight/dark conditions. |
| **ADJ Saber Spot + disco ball — 1 RGB+Lime spot** | Focused colored illumination and reflected points from disco ball; dramatic contrast with wash atmosphere; pulse/accent opportunities. | **Observed:** spot present, physically tested in rig; proposed use later than Sunset. **Code-reviewed:** Stage Spot group and palette-role weighting. | Low-level reflections, steady or beat-reactive accents, coordinated color with washes, entry as Moonlight develops into dancing. | **Medium:** independent color role/intensity, controlled music modulation, correct fixture targeting. **Verify:** safe aim, reflection brightness, color fidelity and how much illumination it adds. |
| **Lasers — multiple Ehaho units, including Front/Back and additional units** | Strong beam/geometry/clip effects with distinct show character; haze enhances visibility. | **Code-reviewed:** Effects supports independent Front/Back playheads, Clip/Geometry/ClipShuffle/GeometryShuffle and randomized content. **Observed:** Laser Flow underused available lasers. | Operator-selected coordinated dual-laser presets (synchronized, complementary, alternating) with a dark Stage environment; richer safe profiles. | **Separate Effects workstream:** catalog coverage, multi-laser coordination and safe geometry verification. **Safety:** no audience scanning; validate projection/exposure geometry before any autonomous variation. |
| **Antari Z-350 haze** | Makes beams visible and changes perceived room atmosphere; has delayed environmental response. | **Observed:** integrated into rig. **Code-reviewed:** Effects atmosphere controls; operator-managed. | Precondition beam-heavy experiences without coupling haze to every beat; optionally show operator guidance for laser/Spider Vibes. | **Separate Effects workstream:** environmental limits, ramp behavior, operator control and status; no automatic activation just from selecting a Vibe. |
| **UV and strobe effects** | UV accent and short high-impact flashes. | **Observed:** strobe works. **Reported fix:** UV additive restoration patch with 830 passing tests; physical confirmation pending. | Operator-triggered accent effects that preserve underlying Color/Stage state and restore cleanly. | **Correctness:** verify UV on/off on physical rig, including low master dimmer; preserve safety/comfort controls for strobe. No core-engine redesign required now. |

## 3. Cross-fixture capabilities and engine ownership

| Capability | Primary owner | Required contract / caveat |
|---|---|---|
| Three-role color palettes | Color | Procedural full-wheel hue selection (Drift/Random/Oscillate, Hue Step), plus curated/approved fixture-friendly palette generation. Saturation and HSV brightness default near 100%; master dimmer handles room output. Keep roles Primary/Secondary/Accent. |
| Fixture-friendly rendering | Rig / fixture adapter | Spiders may quantize to single RGBW emitters or validated two-emitter combinations; washes render richer colors. Avoid color mismatch by sharing palette roles; verify actual projected appearance. |
| Stable participation and per-fixture control | Stage | All fixtures independently configurable. Rig-style chips grouped by Washes/Spiders/Spot; purple primary selection, teal secondary selection, gray unselected. Selection is distinct from participation. |
| Intensity behaviors | Stage | Fixed, Random, Rise & Hold, Oscillate, Music Reactive; synchronized/independent/opposing relationships; per-fixture limits and combined room brightness budget. Avoid duplicating Motion pulsation. |
| Lens / wash spatial sequencing | Motion | Common musical timing and reusable pattern/topology concepts where sensible; fixture-family-specific renderers. Support wash pair chases, waves, gradients; Spider 4/8/16/24-lens patterns. |
| Spider arm choreography | Motion | Hold/Move probability and duration, Sweep/Step & Hold/Bounce/Random Targets/beat-stepped motion, coordination modes, generated angles within commissioned bounds. Spider C mechanically fixed. |
| Parametric choreographies | Motion | Named multi-stage patterns (e.g. sequential beam build → hold/move → release), generated color/lens count/order/angles; complete pattern cycle before regeneration. Equal probability among enabled pattern families. |
| Music synchronization | Shared Show-side timing context | Consume `BeatCount` deltas with session/lock safeguards rather than relying solely on phase wraps or one-frame `IsBeat`. Counted bars/phrases are not actual song-section recognition. Beat/bar clock shared by arms/lenses; reactive percussion accents can overlay synchronized patterns. |
| Independent evolution and handovers | Transition + ShowDirector | Transition schedules Color/Stage/Motion independently and supplies common transition lifecycle; ShowDirector coordinates compatible changes. Incoming Vibe chooses handover; maintain current interpolated output and safe mechanical positions. |
| Operator-controlled effects | Effects | Lasers, haze, UV, strobe remain operator-triggered. Stage may prepare dark/low-level environments but must not automatically fire lasers/haze. |

## 4. Creative stress tests (not finalized Vibes)

| Test | Experience | What it proves | Physical acceptance focus |
|---|---|---|---|
| **A. Color Flow / Duet** | WL/WR unified versus complementary roles, with smooth changes and occasional side swaps. | Color generation, Stage role coordination, independent transition cadences. | Gentle social ambience, no excessive white light, convincing hue differences. |
| **B. Six-Wash Pair Exchange** | WL/WR → L1/R2 → L2/R1; one pair illuminated at a time, optional soft overlap. | Stage fixed participation + Motion-driven temporary activation; spatial sequencing; brightness budget. | Room never becomes overly bright during overlap. |
| **C. Curtain Story** | Spider C sequentially builds sparse curtain points, holds, then releases on beat; no arm movement. | Parametric choreography, cycle completion, discrete emitter rendering, arm-position lock. | Crisp curtain shapes; wash dominance reduced; no unintended arm reset. |
| **D. Spider L/R Beam Orchestra** | Four arms and 16 lenses perform build→hold→beat-stepped move→release; variation in lens counts/colors/order. | Shared clock, topology, synchronized arm/lens behavior, generative parameters, safe movement. | Clearly musical and non-repetitive over 10–15 minutes, without constant motion. |
| **E. Spider + Wash Counterpoint** | Spider lens chase continues on beats while washes run a slower color wave; occasional coordinated bar-level accents. | Cross-family coexistence, independent cadence and coordinated events. | Distinct layers, not visual noise; Stage brightness preserved. |
| **F. Laser Environment** | Operator activates coordinated lasers over low washes/spot and haze. | Effects autonomy boundary, Stage environment, safe dual-laser profiles. | Projection geometry and exposure safety; no automatic laser activation. |

## 5. Prioritized gaps and sequence

| Priority | Workstream | Why now | Dependency / acceptance |
|---|---|---|---|
| **P0** | Correctness & safety | UV physical validation; Spider C tuning/handover reset; safe movement and laser constraints. | Regression tests + actual rig verification. |
| **P1** | Shared musical event consumption | Every future choreography relies on stable beat/bar events and consistent fallback. | Session/lock-aware BeatCount handling, tests for missed frames and reacquisition. |
| **P1** | Stage individual fixture composition and brightness budget | Required to avoid overpowering the room while using more fixtures. | Per-fixture controls; group overlap semantics; calibration under real lighting conditions. |
| **P1** | Spider lens topology + generative/parametric patterns | Highest creative leverage for Starbound; present system repeats limited patterns. | 16-lens stress test, cycle-aligned regeneration, shared beat clock. |
| **P1** | Spider arm movement choreography | Current Sweep is repetitive; movement must combine with lens patterns. | Safe bounds, holds, beat steps, mechanical responsiveness. |
| **P2** | Wash spatial animation | Unlocks Sunset/Moonlight variety and cross-fixture tests. | Six-wash pair exchange and gradient tests with brightness control. |
| **P2** | Transition independent cadences + unified handover | Enables differentiated evolution without sub-Vibes. | No snap/reset during active blend; incoming-Vibe handover policy. |
| **P2** | Color procedural + curated/approved palette modes | Needed for rich washes and consistent Spider-friendly colors. | Inspect existing shelved palette catalog before new implementation; validate two-emitter Spider colors. |
| **P3** | Incremental Studio UX | Better profile authoring and live tuning, not a new UI architecture. | Preserve five tabs/profile workflow; expose ranges, current values and preview. |
| **Separate** | Laser/Effects profile enrichment | Valuable, but not a blocker for core Aurora. | Operator activation and verified safe projection. |

**Suggested delivery discipline:** First verify gaps in the current repository; implement one vertical slice at a time, with a representative creative test, automated regression coverage and a physical-rig checkpoint. Do not rewrite all 32 Vibes until engine capabilities are validated.

## 6. Questions for Claude's read-only repository review

1. Which matrix capabilities are already implemented, partially implemented, or absent? Cite actual files/classes and distinguish profile authoring gaps from engine gaps.
2. How do existing Stage group priorities and color-distribution indices behave with overlapping groups? Confirm or disprove suspected defects.
3. Can the current Rig/DMX pipeline independently address all Spider lenses and arm targets, and how does the Spider color quantizer work?
4. Can Motion share beat/bar event consumption and spatial sequencing primitives without merging fixture-specific output logic?
5. What existing state in ShowDirector/Transition can support independent Color, Stage and Motion cadence with one handover lifecycle?
6. Where does fixture brightness budgeting belong in the current intent pipeline, and how can it be calibrated without changing generic HSV conversion?
7. What does the shelved curated-palette implementation already support, and what would reuse cost?
8. Which three small implementation slices provide the earliest convincing physical-rig improvement?

**Review only:** No code changes, commits, pushes, or application of shelved changes until approved.

## 7. Open operator validations

- Confirm the exact Spider L/R model and DMX mode/addresses; prior project notes also referred to BT80/LM80 labeling. Verify hardware capabilities from actual fixture manual and patch rather than assuming names are interchangeable.
- Calibrate maximum acceptable combined wash output by fixture, color and room conditions. Earlier 10% observations are directional, not a universal linear brightness formula.
- Test single-emitter vs two-emitter Spider colors on the curtain and in haze; choose policy per fixture/application.
- Verify Spider C Arm B remains at −6° through Studio tuning, UV, blackout and Vibe handover.
- Confirm that beat/bar alignment is stable enough across real playlists to support beat-stepped movement.

---

**Outcome sought:** An engine capability specification grounded in the physical rig, with a short list of high-value implementations and reference tests—not a fixed 32-Vibe redesign or a wholesale architectural rewrite.
