# Aurora — Creative Architecture & Capability Roadmap

**Status:** Architecture and capability assessment, with a prototype design and a milestone plan. **Nothing here is implemented.** No production code, Vibe, profile, catalog slot, test or golden was changed to produce it, and nothing is committed.
**Baseline:** commit `3134d67`, tag `aurora-pre-composition-director`. The P0 harness and documents are uncommitted working-tree files and are preserved untouched.
**Reads:** `Aurora-Creative-Composition-Architecture.md` (the earlier design), `Aurora-Creative-Composition-P0-Results.md` (measurements), `Aurora-Choreography-Evolution-Plan.md` (M0–M2), `Aurora-Pre-Composition-Director-Baseline.md`, and the code cited below.

**Evidence labels.** **[V]** verified in the repository (file/line, or a test) · **[M]** measured by the P0 harness (synthetic audio, proxy metrics, thresholds provisional) · **[P]** proposal · **[A]** assumption · **[R]** needs the rig. A claim with no label is argument, not evidence.

> **Supersession note (2026-11-02):** the Supplemental Review in `Aurora-Show-Architecture-Review.md` (S.8) governs where this roadmap differs — chiefly a **separate `Conductor`** (with `ProfileResolver`, `EffectsComposer`, `LookBlender` extractions) rather than a Motion-engine-internal sequence; a four-engine composition model with Motion executed first; whole-Conductor suspension on creative-engine overrides; `MotionCue` with per-consumer presence mapping; a luminance study rather than a predetermined fix. See `Aurora-Creative-Architecture-Implementation-Baseline.md`. Text below is preserved as written.

**The goal, restated as a test.** Aurora should make lighting decisions the operator would be pleased with if a skilled lighting director were running the rig, while the operator DJs. The roadmap is judged by that, not by how often the picture changes. The earlier 20-second change threshold is *not* a requirement here (it survives only as a diagnostic in §11.1).

---

## 1. Executive recommendation

1. **Do not build a general Lighting Director. Build a small, deterministic *Motion Sequence* that lets one Motion profile hold several related gestures and move between them, and prove it with one vertical slice (Sunset #2).** P0 showed the "how often does it change" problem is mostly authoring **[M]**; what a fixed profile genuinely cannot do is hold *more than one gesture over time*, because `MotionProfile` carries exactly one `PathChoreography`, one `PixelBar.Animation` and one `WashChoreography` **[V: `Profiles.cs` 304–366]**. That is the real gap for an experience that "develops". It is a Motion-engine feature, not a new subsystem. **[P]**
2. **The Lighting Director is a role, not a component.** In v1 it is realised as (a) the existing Color/Stage/Transition engines, authored better, plus (b) the Motion Sequence. Only if the rig shows that *Color or Stage* must vary together with the gesture does the role grow a look-boundary planner inside `ShowDirector`. That upgrade path is designed (§4.2) but not scheduled. **[P]**
3. **One new reusable primitive is genuinely required: a gesture *presence envelope*** — a single 0→1→0 gain on the heat that the path and bar runners already produce. It gives smooth entry, smooth exit, and *stillness as a deliberate state*, which together solve the abrupt-handover problem P0 measured **[M: 1,800–16,143 snap ticks]**, with no cross-fade machinery. The multiplication point exists in two places (`MotionEngine.cs:676` bar heat, `:747` path heat). **[V location / P design]**
4. **Fix luminance before adding variety, and decide the fix with the rig.** The one measured cross-engine incompatibility is a ≈7× wander in total light as the palette walks the hue wheel **[M]**. It would make a developing show look uneven and would fight the Room Budget. Run the already-proposed study (P0 §9.2); do not pre-commit to a fix. **[P]**
5. **Sequence the work so the rig answers the open questions first.** Milestone C0 is a rig session using *existing* engines (Studio overrides) and extended harness scenarios: it calibrates the proxies, sets the Pixel Bar level, and gives the A/B baseline the prototype must beat. No engine code before C0 reports. **[P]**

**What this does not recommend:** a rules engine, a scripting language, an animation graph, an LLM, autonomous Phase/Vibe switching, autonomous Effects, M3 generative choreography as a separate project, or any change to the 32 Vibes.

Decisions that need your approval are in §13.3.

---

## 2. Current capability inventory

### 2.1 Architecture as it stands **[V]**

- A Vibe is five bound profiles (Color, Stage, Motion, Transition, Effects) (`VibeDefinition.cs`). `ShowDirector` is the only thing that picks a Vibe; nothing autonomous does.
- A *look* (palette + per-fixture levels and roles) is generated once at blend completion, one hold ahead (`ShowDirector.cs:429, 454, 487, 493`). **Motion is read every tick, is not part of a look, is not cross-faded** (`:546`).
- Five seeded streams, in order Color, Stage, Motion, two Transition clocks (`:102–107`); a sixth appended after them cannot move the 32 goldens.
- Stage owns participation, bands, ceilings and the Room Budget; Motion can only darken or re-distribute inside Stage's limits and never lights a fixture Stage left off (Baseline §1, `MotionEngine.WashLevel` `:269`).
- Overrides win per engine and force blends on Color/Stage changes (`SetProfileOverrides` `:236`).
- There is a **precedent for staged, planned behaviour already in the repo**: `SpiderChoreographyMachine` plans an execution from pools and ranges and plays Reposition → Build → (Hold|Move)* → Release before planning the next (`SpiderChoreography.cs:83`, `Profiles.cs:1098`). The Motion Sequence proposed here is the same idea one level up, over whole gestures. **[V]**

### 2.2 Fixture-by-fixture use

**Washes (WL, WR, L1, L2, R1, R2).** Six patterns — Chase, PairExchange, Ripple, BuildRelease, AlternatingGroups, IntensityWave — over any ordered subset, four colour modes (Primary, Dual, Spread, Traveling), beat/bar/timer stepping **[V: `WashPatterns.cs`, `Profiles.cs:495–545`]**. Colour is always one of three palette roles, whole-fixture.

**Pixel Bar (8 zones, one global dimmer).**
- *Base layer:* Off / Solid / Gradient with up to three role anchors, HSV or RGB blend, spread, optional cyclic drift (wall-clock), direction, level **[V: `Profiles.cs:416–449`]**.
- *One animation runner over it:* 1–4 heads, width 1–8, decay, occupancy (Head / Build / BuildRelease), order (Sequential / Random / RandomWalk / Shuffle / AlternatingEnds), direction incl. PingPong, mirror, opposed heads, colour role (Primary / Secondary / Accent / Dark), strength, stepped or smooth, beat/bar/timer timing **[V: `Profiles.cs:451–486`]**. Eleven named presets are parameter sets of that one runner **[V: `PixelBarPresets.cs`]**.
- About 18 Motion profiles author the bar **[V: grep of `PixelBar =` in `MotionProfiles.cs`]**. In the Sunset phase it appears as a still bridge between WL and WR (Living Gradient's `GradientSpan`) or a faint smooth comet (Musical Undercurrent). **[V]**
- *Not available:* per-zone independent colour evolution (colour is role-based and shared by the gradient); more than one animation at once; runtime change of spread/width/heads except by swapping the whole profile; per-zone intensity modulation (`IntensityModulation` addresses fixtures by name **[V]**).

**Spiders (2 × 8 lenses).** Lens-level patterns (Chase, Alternating, Mirror, CenterOut, Converging), arm grouping and relationships, and the generative choreography with seven ordering families, three reveal styles and four colour modes, with a held-start (`StartOn`) gate **[V: `Profiles.cs:840–1180`]**. This is the **richest generator in the repository and the best-developed in staging**, but it is a Starbound/Moonlight instrument; the path choreography deliberately ignores Spiders (a test proves identical Spider output with and without a path **[V: plan §0.2]**). P0 did not measure Spiders. **They are out of scope for Sunset #2** (§8).

**Spot, Laser, UV, strobe, haze.** Operator-controlled by principle (CLAUDE.md); out of scope.

### 2.3 Capability matrix (the §2 brief)

Legend: **E** exists and tested · **U** exists but underused by the 32 Vibes · **M** missing · **R** rig-unvalidated.

| Capability | Status | Evidence / note |
|---|---|---|
| **Spatial** — single/multiple emitters; blocks and gaps | **E** | Bar `Heads`/`Width`/`Occupancy`; wash `Size` |
| Alternating (1+1, 2+2) | **E**, **U** | Bar `Alternating` preset; wash `AlternatingGroups` |
| Symmetric arrangement; expanding/contracting regions | **E**, **R** | Bar `Mirror`; wash `Ripple`; path `Converge`/`Diverge` |
| Asymmetric arrangement | **E**, **U** | Path `CallResponse`; random order |
| Independent / opposing movement | **E** | Bar `Opposed`; Stage `Opposing`; incommensurate modulation (WL 17 s / WR 23 s) |
| Gesture that **changes shape over time** (width, heads, spread morph) | **M** | Parameters are fixed per profile; only a whole-profile swap changes them |
| **Colour** — several simultaneous colours; gradients | **E**, **U** | Bar gradient to three anchors; path gradient |
| Alternating colours; colour rotation | **E** | Wash `Traveling`; bar `DriftSeconds` |
| Smooth blending | **E** | HSV blend; look blends |
| Independent *emitter* colour evolution | **M** | Roles only; all derived from one palette per look |
| Colours *chosen to be luminance-compatible* | **M** | 7× wander **[M]** |
| Several **relationship kinds** between WL/WR over time | **M** | One harmony per Vibe: Analogous 0–56°, Split to 171° **[M]** |
| **Intensity** — steady; pulsation; breathing | **E** | `ModulationKind` Pulsation / Oscillate / RiseAndHold / MusicReactive / Suppression **[V]** |
| Traveling intensity; fading/overlap | **E** | Path heat, bar `Decay`, wash `IntensityWave` |
| Layered modulation | **E**, **U** | Rules per fixture set; first-match claiming |
| **Choreography** — waves, converge, diverge, call & response | **E**, **R** | M1/M2 path; 38+ tests; look unseen on the rig |
| Cross-fixture coordination | **E**, **R** | One cursor over WL→PB1–8→WR |
| Smooth entry/exit of a gesture | **M** | Path and bar start at full heat; "Dark" hard-cuts **[M]** |
| Pattern **transformations** | **M** | See above |
| Musical synchronisation | **E**, **R** | Beat/bar stepping, `BarAligned`; against synthetic audio only |
| Sunset-appropriate music use | **U** | Timer Vibes ignore audio; the music Vibe is inert in silence **[M]** |
| Long-term autonomous variation | **M** (beyond colour and Stage rolls) | Revisit/variety numbers **[M]** |
| History / memory | **M** | No engine remembers the last look |

### 2.4 Parameter space is not creative variety

Counting profile fields would suggest enormous variety; the P0 evidence is the opposite for the shipped Sunset Vibes: Immersive Glow and Living Gradient cover 28 % and 24 % of sliding 20 s windows above the provisional threshold, with longest quiet spans of 140–148 s **[M]**. And the choreography with the most parameters, the path, repeats a 5–23 s loop and visits only 23–74 distinct "looks" in 15 minutes **[M]**. Variety is a property of *what the show does over time*, not of how many dials exist. The roadmap therefore adds one **kind** of capability (time-varying gesture selection) rather than more dials.

---

## 3. Underused versus missing

### Underused — fix with authoring, no engine change **[M]**

| Finding | Evidence | Remedy |
|---|---|---|
| Ambient Vibes are static for minutes | A 28 % / C1 24 % coverage; hue steps 10–30° at a 46 s cadence | The control reached 76 % with Medium steps and an 18–28 s hold, all existing fields |
| WL/WR never breathe out of step in the catalog | modulation exists, unused in ambient Vibes | Incommensurate Oscillate rules (control B) |
| Pixel Bar used as a still gradient or a beat chase | inventory above | Slow smooth comet/ripple/converge at a Sunset pace |
| Independent Color/Stage cadences exist | `StageCadence` | Use them to avoid everything changing at once |

### Missing — needs engine work

| Gap | Class | Why not authoring |
|---|---|---|
| One gesture per Motion profile; no time-varying selection | **New reusable primitive** (Motion Sequence) | The profile model holds one of each gesture |
| No soft entry/exit; Dark background snaps | **Small engine improvement** (presence envelope) | Heat is applied at full strength the instant a gesture exists |
| Palette luminance unknown to Stage (7×) | **Small engine improvement** (study first) | Color and Stage compose independently by design |
| Relationship range capped by one harmony | **Director decision** — *deferred* | Needs a per-look Color choice coordinated with Stage |
| Memory/history, sections, a "home" | **Director decision** — *deferred except within Motion* | Only needed across engines; Motion alone can keep its own history |
| Gesture shape morph (width/spread) | **New primitive** — *useful later* | Approximated in v1 by sequencing similar passages through stillness |

---

## 4. Proposed creative architecture

### 4.1 Responsibilities **[P]**

| Layer | Owns | Does not own |
|---|---|---|
| **Fixtures / Rig** | Physical capability, geometry (WL–PB1…8–WR order is a Show route, geometry is Rig), DMX safety, per-fixture hard limits | Any artistic choice. **Unchanged.** |
| **Creative engines** | Generating colour (palette), levels and roles (Stage), movement/spatial gestures and modulation (Motion), look timing (Transition) | Choosing *which* gesture is next, or remembering the last |
| **Lighting Director (role)** | Choosing, combining and pacing behaviours over time, within what the Vibe permits | Phases, Vibes, Effects, fixture safety |
| **Vibe** | Identity, the hard constraints (Stage), the permitted behaviours, the freedom and the development strategy, and the exclusions | Anything outside its own fixtures |
| **DJ** | Phase and Vibe (communicating intent); Effects; overrides | — |

**Invariants (restated):** Aurora never switches a Phase or a Vibe on its own; Effects (laser, UV, strobe, haze, blackout) stay operator-only; the DTO chain is untouched; immutable snapshots; Stage ceilings are never exceeded by anything a sequence does; operator overrides always win. **[V as existing rules / P as applied here]**

### 4.2 The Lighting Director as a lightweight extension, not a subsystem

Is it a lightweight extension of `ShowDirector`? **Yes, in two tiers, and tier 1 needs no change to `ShowDirector` at all.** **[P]**

- **Tier 1 — Motion Sequence (inside `MotionEngine`).** Motion is read every tick, is not tied to the look boundary, already owns a seeded stream and already owns every spatial gesture and every runner. A sequence is *data on the Motion profile* — a list of **passages** and the rules for moving between them — and the engine picks the current passage from it. Overrides still replace the whole Motion profile, so operator precedence is unchanged.
- **Tier 2 — Look-boundary hooks (in `ShowDirector`), only if justified.** If a passage should also nudge the next look (a different hue step; a Stage band; a luminance-aware level), the director applies a small, typed *hint* when it generates the next look. It is a third source in the existing chain `override > director hint > Vibe base`, not an override. This is the earlier architecture document's design, reduced to what Sunset #2 might later need. **Not scheduled.**

### 4.3 What a *passage* is **[P]**

A passage is a **named, bounded bundle of Motion settings** — exactly the fields a `MotionProfile` already has (a path gesture, a bar base+animation, a wash choreography, modulation rules) — plus:

| Field | Meaning |
|---|---|
| `Dwell` | Min–max seconds (timer) or bars (when locked) it should play |
| `Weight` | Relative preference |
| `Home` | Flag: this is the passage the sequence returns to and rests in |
| `Successors` (optional) | Allowed next passages; empty = any compatible |
| `Entry` / `Exit` | Presence-envelope seconds (§5.2) |

Nothing here is new *content*; it is a container for what the engine already runs. **No new gesture is invented in v1.** This is the discipline that keeps it from becoming an animation graph.

### 4.4 The selection algorithm (small enough to read in one sitting) **[P]**

At each passage end:
1. Filter to passages allowed after the current one (`Successors`) and not just played (no immediate repeat).
2. Weight = `Weight` × a **recency penalty** (halved if played in the last 3 passages) × a **home pull** that grows with time away from home.
3. Draw with the Motion engine's seeded stream.
4. Rest between passages for the exit→entry stillness (§5.2); sometimes (probability from the profile) rest longer — *intentional stability*.

That is all: filter, weight, draw, rest. No rule language, no scoring of the "look". Determinism follows from the seed and the tick sequence; with `Sequence = null` no code runs and no random number is drawn, so the 32 goldens cannot move (the existing M1/M2 gesture tests already prove this pattern: "draws no random numbers" **[V]**).

### 4.5 What stays out
No cross-engine planner, no policy DSL, no perceptual estimator at runtime, no learning. The P0 proxies stay in the test project as measurement instruments.

---

## 5. Creative development: the smallest mechanisms

How a show *develops* rather than loops: establish → vary → contrast → return. Each mechanism below is evaluated at its minimum.

### 5.1 Table

| Need | Smallest mechanism | Reuses | New |
|---|---|---|---|
| **Pattern transformation** | Sequence two *related* passages that share geometry and colour and differ in one thing (width, direction, gesture), joined through stillness | Existing path/bar parameters | Sequencer + envelope |
| **Compatible behaviour selection** | `Successors` list + passages authored for one identity; Stage already forbids the rest | Stage limits | `Successors` field |
| **History-aware variation** | Recency penalty over the last ~3 passages; home pull | Motion's seeded stream | ~20 lines |
| **Natural pacing** | Dwell ranges per passage that are deliberately *unequal* (a 25 s tide, a 90 s field) so no clock dominates; Color and Stage keep their own independent cadences, so a gesture change is rarely the same moment as a palette change | `StageCadence` | none |
| **Musical responsiveness** | Optional: when a lock exists, passage boundaries snap to the next phrase boundary within a tolerance; step timing in whole bars; otherwise timers. **Never silent-inert** | `MusicalClock`, `Phrase4Index` | boundary snap only |
| **Smooth handovers** | Presence envelope: the outgoing passage fades its heat to 0, the incoming starts from 0 | heat arrays | envelope gain |
| **Intentional stability** | The Home passage and rests are first-class; Home can be a still field | Bar gradient base | `Home` flag, rest probability |

### 5.2 The presence envelope **[P]**

Both runners produce a per-zone/per-node **heat in [0,1]** (`MotionEngine.cs:676, 747`), which the engine turns into a wash level between Stage's Min and the composed level, or a bar zone mixing from rest toward the wave colour. A single scalar `presence ∈ [0,1]` multiplying that heat gives:
- *entry*: presence 0 → 1 over `Entry` seconds; the wave appears out of the floor rather than at full strength;
- *exit*: presence 1 → 0, then the runner is reset for the next passage (which already happens when a feature stops being authored **[V: `MotionEngine.cs:110–114`]**);
- *stillness*: presence 0 *is* the base field (a washed Floor background and the bar's Base layer) — a legitimate, calm look, not a gap.

The envelope is the smallest mechanism that turns the abrupt "gesture exists / gesture doesn't" switch into a cross-fade and that makes *contrast through stillness* a state the sequence can sit in. **Open point [A]:** the path hard-cut in P0 came from the `Dark` *background* of path profiles, which this does not remove; Sunset #2 uses the `Floor` background by design (§8), so the envelope is sufficient *there*.

### 5.3 Not used

- Crossfading two full profiles (doubles the state, makes Motion blend semantics, and is unnecessary if passages are authored to start and end at the floor).
- An explicit "section" state machine. The Home/rest/pull trio gives the behaviour that matters (arrive, wander, return) without a named state graph. Reconsider only if the rig shows the wandering feels aimless.
- The previous 20 s threshold: passage dwell is a creative parameter (20–120 s), not a performance target.

---

## 6. Vibe identity and freedom model

### 6.1 Model **[P]**

A Vibe stays five bound profiles (nothing about the 32 changes). A Vibe *may additionally* carry a **Sequence** on its Motion profile. For a Vibe that has one, the six requested properties are:

| # | Property | Where it lives | How it is enforced |
|---|---|---|---|
| 1 | **Dominant creative identity** | One sentence in the profile `Description` + the Home passage | Human review; Home passage is what plays most (target 35–45 % of time) |
| 2 | **Hard fixture/intensity constraints** | The **Stage** profile (participation, bands, ceilings, Budget) | Already enforced by the engine; sequences cannot exceed it **[V]** |
| 3 | **Limited compatible behaviours** | The passage list (typically 4–6) and `Successors` | Authoring + a catalog test per sequenced Vibe |
| 4 | **Freedom to vary parameters/expressions** | Dwell/width/direction ranges inside passages; the Color profile's Drift step; Stage `Random` bands | Ranges are the allowed freedom |
| 5 | **Development strategy** | Weights, recency penalty, home pull, rest probability | The sequencer's four rules |
| 6 | **Exclusions** | **What is absent**: fixtures not in Stage; gestures not in the passage list; plus a test that asserts the absences (e.g. no Spider/Spot/Effects activity, no `Dark` background, no step under 2 s) | A harness/catalog test per Vibe |

Deliberately **not** a data field for exclusions: a "forbidden" list is a second source of truth beside the Stage profile and the passage list. Exclusions are tests, which also catch drift.

### 6.2 Fewer Vibes is not the goal
Sequencing lets a Vibe hold a *family* of related expressions; it does not argue for merging Vibes. Two Vibes that differ in identity (calm curtain vs. contrast islands) should stay two, because the DJ chooses identity. Merging would remove the DJ's communication channel, which is the whole control surface.

### 6.3 DJ control with less intervention
The DJ chooses Phase and Vibe and, if they wish, overrides Motion in Studio. The Vibe then keeps itself interesting inside its identity for 10–15 minutes. Because the operator's override always replaces the Vibe's own Motion (the sequence), manual intervention is available at the same grain as today and is never fought by the sequence. **[P, consistent with `ShowDirector.cs:546`]**

---

## 7. Lighting Director responsibilities

Stated as an enumerated contract so the role cannot expand silently.

| The Director (Motion Sequence in v1) **does** | **Does not** |
|---|---|
| Choose the next *passage* from the Vibe's list, deterministically | Switch Phase or Vibe |
| Pace passages (dwell, rest, home pull) | Touch Effects (laser, UV, strobe, haze, blackout) |
| Remember the last few passages | Change fixture participation or exceed Stage ceilings |
| Align a boundary to a phrase when locked | Generate colours (Color engine) or fixture levels (Stage) |
| Report its decision in diagnostics (`ShowStatus`, like `PathDiagnostics`) | Persist anything to disk |
| *(Tier 2, deferred)* pass a typed hint to the next look | Run when an operator Motion override is active |

Diagnostics ("passage 3/5 *Tide*, 41 s of 60, home pull 0.4, next likely *Field*") are part of the feature, not an afterthought: they are what makes physical tuning possible, exactly as `PathDiagnostics` was for M1.5.

---

## 8. Prototype — Sunset #2

Working label **"Sunset #2"**. No final name, no catalog slot, not one of the four Sunset drafts, not a Vibe: an experimental Motion profile (plus Studio-authored Color/Stage/Transition overrides, as in P0) that appears in the Motion picker the way the Curtain Wave profiles do. **[P — values are starting points for the rig, not specifications]**

### 8.1 Identity

> **A slow horizon of light.** The two walls and the curtain bar are read as one line of colour. The line mostly *holds* — a soft gradient from WL's colour to WR's — and now and then something *passes along it*, gathers into the middle, or is answered from the other side, and the line settles again. It is the sunset in a lounge: nothing demands attention, but whoever looks over finds it has quietly become something else.

It is distinct from Sunset #1 (WL/WR only: two walls breathing and drifting in colour) because the bar adds **space** — an eight-zone line with direction, which is the one capability the washes alone lack.

### 8.2 Fixtures
**Allowed:** WL, WR, Pixel Bar zones 1–8. **Excluded:** L1, L2, R1, R2, Spot, both Spiders, laser, UV, strobe, haze, blackout. (Stage lists only WL, WR and the bar; Motion cannot activate anything else **[V]**.) The route is WL → PB1…PB8 → WR (the shipped `Curtain` path **[V: `PathPresets.cs`]**; physical order and bar orientation are rig-unvalidated **[R: P1]**).

### 8.3 Colour
- **Generation:** Procedural, **Analogous**, Drift with the **Medium** step (30–90°), saturation ≈ 0.65, brightness ≈ 0.85 — the `t-slow` control's values **[M]**, because they gave visible, calm movement. Colour cadence 18–28 s hold + 14 s blend; independent Stage cadence 45–90 s + 16 s. **[M]**
- **Relationship:** WL carries Primary, WR Secondary (`CurtainField`'s roles **[V]**); the bar's Base gradient bridges them, so the colour field is one object. The separation is bounded to 0–56° by Analogous harmony **[M]** — close, family-related colours, as a sunset is.
- **Not in v1:** harmony changes between passages; luminance compensation (decided at C0/C1). If the rig shows the luminance wander, the mitigation order is (1) authoring a hue arc via curated sets, (2) the C1 study.
- **Colour and gesture change at different moments** (independent cadences + unequal dwell) — one thing changes at a time.

### 8.4 Pixel Bar pattern families (all from existing parameters)
| Family | Existing parameters |
|---|---|
| Field (base) | `Base` Gradient A→B, spread 8, slow cyclic drift or still |
| Glide | path Wave, width 3, tail 3, smooth |
| Gather / release | path Converge then Diverge |
| Answer | path CallResponse, Sequential, long delay |
| Breath | bar `Pulse` preset at a 12 s+ step, low strength |

### 8.5 Passages **[P]**
| Passage | Does | Dwell | Home | Notes |
|---|---|---|---|---|
| **Field** | Still bridge gradient; WL/WR breathe incommensurately (17 s / 23 s, depth ≈ 0.25) | 45–120 s | **Yes** | The identity. Most of the time. |
| **Tide** | A wide soft wave crosses WL → bar → WR, then returns (PingPong), 14–20 s per traverse | 40–80 s | | Smooth, `Floor` background |
| **Gather** | Converge toward the middle, hold, Diverge | 30–50 s | | Slow; ≥ 8 s per step |
| **Answer** | WL calls; WR answers after a long delay | 40–70 s | | Asymmetry and conversation |
| **Breath** | Whole bar pulses very slowly (12–16 s), WL/WR in antiphase | 40–60 s | | Closest to a "room breathing" |

Transitions go **through Field**: every passage ends by fading to presence 0 (the Field look shows), rests 5–25 s (longer sometimes), and the next fades in. There is no passage-to-passage jump.

### 8.6 Intensity and modulation boundaries
- Stage band for WL/WR and the bar as the existing control (0.18–0.32, ceiling 0.32); **bar level provisional and rig-calibrated** — the Room Budget weights (bar 2.0 vs wash 1.0) are uncalibrated **[V/R: Baseline §4 #6]**, so the bar is set by eye in C0, not derived.
- No step shorter than 2 s; no pulse faster than ~8 s; no flash; the envelope never exceeds Stage's composed level.
- A passage that causes the Room Budget to bind would pump the whole rig **[V: plan §6.3]**; the prototype therefore runs **with no Budget** (as the P0 control) and checks the estimate in the harness.

### 8.7 Musical responsiveness
- **Without music (timer):** complete and sufficient. Silence and no-audio must not stall it (the Musical Undercurrent lesson **[M]**).
- **With a stable lock:** passage boundaries prefer the next phrase boundary within a tolerance; Tide/Answer step in whole bars rather than seconds (step *rate* stays slow). Loudness may modestly raise the bar level (the existing `MusicReactive` modulation). **No beat-synchronised flashing**, ever, in this identity.
- **Lock lost:** continues at the last tempo, as the engines already do **[V]**.

### 8.8 Autonomous development over 10–15 minutes
One plausible (not scripted) run, seed-dependent:

| t | State |
|---|---|
| 0:00 | **Field** — warm gradient across the line; the walls breathe out of step |
| 1:30 | colour has drifted ~60° (independent cadence); still Field |
| 2:10 | **Tide** fades in, a soft wave crosses WL → WR and back |
| 3:30 | fades to Field; 20 s of stillness |
| 4:15 | **Answer** — WL speaks, WR replies, 8 s apart |
| 5:30 | Field |
| 6:40 | **Gather** — the light draws toward the middle and releases |
| 8:00 | Field; the palette has turned through ~half the wheel |
| 9:20 | **Breath** — the line swells and ebbs |
| 10:30 | Field … Tide … |

Home (Field) is ~40 % of the time; no passage twice in a row; no more than one change at a time.

### 8.9 Explicit exclusions
No Spiders/Spot/L1/L2/R1/R2; no `Dark` background; no Scatter/Sparkle/Random order; no beat flashes; no harmony switching; no more than one passage active; no new gesture invented for it; no autonomous Phase/Vibe/Effects action; not a "does everything" Vibe — five passages, one identity.

### 8.10 The control to beat
The fixed-profile alternative is the best existing one: **Sunset #1's P0 control `t-slow` (B)** for the colour behaviour, and **Living Gradient** (still bridge) for the bar. Sunset #2 must be preferred to *B + a static bar* on the rig to justify the sequence at all; the P0 harness can show it is no worse on continuity, luminance and participation, but only the rig can show it is better.

---

## 9. Minimum missing capabilities

### Required for the prototype
| Capability | Class | Why required |
|---|---|---|
| **Motion Sequence**: passage list, dwell, weights, recency penalty, home pull, rest, determinism (own seeded stream, appended after the existing five or taken from Motion's) | New primitive | Otherwise a Motion profile can hold only one gesture |
| **Presence envelope** on path and bar heat | Small engine change | No soft entry/exit; makes stillness a state |
| **Sequence diagnostics** in `ShowStatus` | Small | Tuning is impossible without seeing the current passage |
| Test-project harness scenarios for Sunset #2 and its control | Test code | Validation (§11) |
| Passage definitions as an experimental Motion profile | Authoring | The prototype itself |

### Required only if the rig says so
| Capability | Trigger |
|---|---|
| Luminance coordination (C1) | C0 shows the drift is noticeable/objectionable |
| Bar level / Budget weights calibration | C0 bar-vs-wash balance |

### Useful later
Phrase-boundary snapping beyond a tolerance; gesture shape-morph (width/spread over time); a Studio sequence editor (v1 uses profile `ProfileSource` export and read-only diagnostics); per-passage Color/Stage hints (Tier 2); curated luminance-matched palette sets; harmony switching per passage; sequencing for other Vibes (Moonlight/Starbound/Afterglow, Spiders).

### Deferred
M3 generative choreography *as an independent project* (it duplicates this — a parametric planner picking gestures is exactly a sequencer); learned or runtime perceptual estimator; sections/state machine; multi-phase arcs; cross-Vibe memory; mood or audio-genre inference; anything that adds a fixture family.

---

## 10. Prioritised implementation roadmap

Milestones are named **C0–C5** (to avoid collision with the choreography M0–M4 labels). Each is small and independently testable. C0 gates the others. **[P]**

### C0 — Rig baseline and calibration (no engine change)
- **Creative benefit:** the first real look at the existing material; answers the questions every later choice depends on.
- **Reuse:** Studio overrides (path editor, bar editor, modulation), the control `t-slow`, Living Gradient, the P0 harness.
- **Required implementation:** extend the harness only (test project): Beat/Music references, a threshold file, an A/B scoring mode, and *Sunset #2 approximation* scenarios built from a single passage each (Field, Tide, Gather, Answer, Breath as five separate fixed-profile runs). Author the five passages as separate Studio overrides for the rig.
- **Studio UX:** none new.
- **Automated validation:** harness runs deterministic; existing suites unchanged.
- **Physical rig validation:** plan P1–P6 (order/orientation, apparent speed, wash-vs-bar level, wall+curtain as one path, RGB balance); the 7× luminance drift; whether the bar at 0.32 is right; how each passage looks alone; a first A/B of B vs Immersive Glow (P0 §9.1). Protocol in §11.2.
- **Regression risk:** none (no production change).
- **Completion:** a written calibration note: bar level, whether luminance drift matters, which of the five passages are worth keeping, provisional thresholds replaced by observed values.

### C1 — Luminance coordination (study, then the smallest fix)
- **Benefit:** a developing show whose brightness doesn't wander as the hue turns.
- **Reuse:** P0 harness, `StageEngine.Plan`, the palette.
- **Implementation:** *study first*; candidates P0 listed: Stage-side level compensation by palette luminance, a hue-arc limit on Procedural progression, or luminance-matched curated sets. Pick on measurement. **Opt-in field, default off** so the 32 goldens are untouched.
- **Studio UX:** one control (or none).
- **Validation:** max/min total luminance and L\* range at equal or better coverage; goldens; compliance (no ceiling exceeded).
- **Rig:** compare on/off in the room.
- **Risk:** Room Budget interaction; changes the appearance of any Vibe that opts in.
- **Completion:** drift ≤ an agreed ratio **set from C0**, not from P0.

### C2 — Presence envelope
- **Benefit:** gestures enter and leave softly; stillness is a state.
- **Reuse:** `MotionEngine` heat arrays (`:676`, `:747`), the runner reset on feature removal (`:110–114`).
- **Implementation:** one scalar `presence` per runner, default 1 (unchanged output); a profile-level or sequence-driven ramp.
- **Studio:** none (driven by the sequence), optionally a "fade in/out seconds" on the path editor later.
- **Validation:** with presence 1 the 32 goldens and the 38 path / bar tests are bit-identical; ramp tests on synthetic ticks; a harness continuity run shows zero snap ticks across an exit→entry.
- **Rig:** watch a Tide in and out.
- **Risk:** low; a multiply. Must not leak into Spider paths or `Dark` semantics.
- **Completion:** ramp tested; defaults prove no change.

### C3 — Motion Sequence (the vertical slice's core)
- **Benefit:** one Vibe can develop.
- **Reuse:** Motion's seeded stream, `MusicalClock`/phrase signals, `SpiderChoreographyMachine` as a design precedent, the existing profile model.
- **Implementation:** `MotionProfile.Sequence` (null on all 32); passage record; selection (§4.4); rest; diagnostics. Operator Motion override replaces the profile as today.
- **Studio:** read-only status in the existing path/bar strip area; `ProfileSource` export; no editor.
- **Validation:** determinism; `Sequence = null` bit-identical to now; draws no randomness when null; no immediate repeats; home fraction within a band; every passage respects Stage limits; override wins; phrase boundary tolerance with synthetic audio; fault tolerance (empty list, single passage).
- **Rig:** none needed to land; rig at C4.
- **Risk:** the Motion stream's draw order changing existing Vibes if mis-ordered (hence null-guarded); passage-switch interplay with Vibe handover (Motion isn't cross-faded — the switch resets runners, so a handover mid-passage must start at presence 0).
- **Completion:** all tests pass, goldens unchanged, diagnostics visible.

### C4 — Sunset #2 experimental profile and A/B
- **Benefit:** the prototype exists and is compared with the best fixed alternative in the room.
- **Reuse:** C0's passages, C2, C3, the control `t-slow`.
- **Implementation:** one experimental Motion profile (picker entry, bound to **no** Vibe and **no** slot) + the recommended Color/Stage/Transition overrides; harness scenarios; a catalog test for its exclusions.
- **Studio:** appears in the picker; operator sees diagnostics.
- **Validation:** §11.1.
- **Rig:** §11.2 — blind A/B of 10–15 minutes.
- **Risk:** physical looks differ from the model; bar level.
- **Completion:** the operator's decision, recorded: promote, adjust or stop.

### C5 — Decision gate
Based on C4: promote to a draft slot (a separate creative-design request), extend sequencing to another phase, or reopen Tier 2 hints (Color/Stage coordination). No work is committed beyond this document.

**Dependency:** C0 → (C1 ∥ C2) → C3 → C4 → C5. One complete slice (C0–C4) before any breadth.

---

## 11. Validation strategy

### 11.1 Harness (what the P0 instrument can establish)
Reusing `Aurora.Show.Tests/Measurement/`:
- **Output continuity** — snap ticks across passage boundaries (target 0), max tick ΔL\*.
- **Pattern repetition** — passage sequence: distinct passages per 15 min, immediate repeats (0), revisit and entropy; dominant period of the *gesture* layer.
- **Luminance behaviour** — total-Y max/min, L\* range, room estimate.
- **Fixture participation** — only WL, WR, PB1–8 lit; zero Effects; max dimmer ≤ cap.
- **Determinism** — hash equal per seed; different across seeds; `Sequence = null` hash equals the baseline for all 32 Vibes.
- **Long-term variation** — signature variety at 5/10/15 min, home fraction, longest stillness.
- **The 20 s measure** — kept as a *diagnostic* only: a long low-coverage stretch is a prompt to look, never a pass/fail.

Limits: all from commanded colour, synthetic audio, uncalibrated thresholds **[P0 §8]**. These metrics cannot say whether it looks good, whether a gesture reads as "a wave", or whether a stillness feels intentional.

### 11.2 Physical testing **[R]**
For Sunset #2 against `B` (and Living Gradient as the bar reference), same room, same hours, ideally an observer who does not know which is which:

| Question | How |
|---|---|
| Visual appeal | Ranked preference per 10–15 min block, with a sentence why |
| Perceptual distinction | Can the observer name the passages? Do two passages look alike? |
| Natural evolution | "Did it change without feeling like it was changing?" per block |
| Repetition/predictability | Could they predict the next thing by minute 10? |
| Appropriate energy | Lounge? Too busy? Too dead? (set the calm line here) |
| Smooth transitions | Any visible jump, flicker or pop (log timestamps) |
| Need for DJ intervention | Count of times the operator reached for the Vibe/override in 15 min — **the primary outcome** |

**Success for C4:** zero interventions over 15 minutes; preferred or equal to the best fixed alternative on appeal and energy; no logged visible jumps; operator judges it "something I would have run". Anything else is a finding, not a failure of the process.

---

## 12. Deferred creative backlog

- Gesture shape-morph primitive (width/heads/spread over time).
- Per-passage Color/Stage hints (Tier 2): harmony switching, hue-arc confinement, level coordination.
- Independent per-zone colour evolution on the bar.
- Phrase *detection* (today: `BarIndex/4`, `/8` from lock **[V]**) and better phrase alignment.
- Studio sequence editor; "fade in/out" on the path editor.
- Sequencing for Moonlight/Starbound/Afterglow, including Spider choreography as a passage type.
- Section/arc structure across a whole Phase (cross-Vibe is excluded: DJ owns it).
- Curated luminance-matched palette pools and a memory over them.
- A calibrated rig-based perceptual estimator (offline only).
- M3 generative choreography *as passage ranges*, only if sequencing proves valuable.

---

## 13. Risks and unresolved decisions

### 13.1 Risks
| Risk | Mitigation |
|---|---|
| The bar looks wrong at any level, or the washes/bar don't read as one line **[R]** | C0 before any code; bar level by eye |
| Luminance wander makes the show look uneven | C1 study; opt-in fix |
| Sequence adds subjectively little over a well-tuned fixed profile | A/B at C4; explicit stop gate at C5 |
| Passage switching interacts with Vibe handover (Motion isn't cross-faded) | Start at presence 0; test the handover case |
| Room Budget pumping when a wave passes between heavy and light fixtures | Prototype runs without Budget; harness checks estimate |
| Scope creep toward a rules engine | The four-rule algorithm, "no new gesture in v1", "exclusions are tests" |
| Subjective evaluation is noisy | Blind A/B; intervention count as the primary outcome |
| Synthetic-audio-only musical behaviour | Phrase snapping is optional; tested live at C4 only |
| Golden regressions | Every new field defaults to off/null; bit-identical tests |

### 13.2 Assumptions (all unverified)
That Sunset-style Analogous colour reads calmly at a Medium step **[M proxy / R]**; that a 17 s / 23 s breath looks organic **[R]**; that wave-through-stillness reads as development rather than interruption **[R]**; that ~5 passages is the right count **[A]**; that the Motion engine's stream can host the sequencer without disturbing the goldens (guarded by null-check, to be proven by a test) **[A]**; that the bar's physical colour mixing matches the model **[R]**.

### 13.3 Decisions requiring your approval

1. **Host:** Motion-engine-internal sequence (recommended, no change to `ShowDirector`) **vs** a `ShowDirector`-level director now.
2. **Presence envelope** as a new engine primitive (opt-in, default off).
3. **Run C0 (rig + harness extension) first**, and defer all engine code until it reports.
4. **Luminance:** study-then-fix at C1, not a pre-chosen design.
5. **Prototype form:** one experimental Motion profile plus Studio overrides, bound to no Vibe and no slot.
6. **Studio:** diagnostics only in v1; no sequence editor yet.
7. **Scope guard:** M3 generative choreography is *not* started separately.

---

## 14. What this document does not claim

It does not claim the sequence will look good (that is C4), that the proxies predict perception (P0 §8), that the Director question is closed (it is deferred, with a stated trigger), or that any parameter in §8 is final. Everything labelled **[P]** is a proposal; everything **[R]** needs the room.
