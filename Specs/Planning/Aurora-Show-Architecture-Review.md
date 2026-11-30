# Aurora — Show Subsystem Architecture Review

**Status:** Read-only architecture assessment. **Nothing here is implemented.** No production code, Vibe, profile, catalog slot, test or golden was changed, and nothing is committed. The uncommitted P0 harness and the earlier planning documents are untouched.
**Baseline:** commit `3134d67`, tag `aurora-pre-composition-director`.
> **Consolidation note (2026-11-02):** these documents are now committed; `Aurora-Creative-Architecture-Implementation-Baseline.md` is the validated summary. The Supplemental Review (S.0–S.10) governs over §1–§15 where they differ. One Supplement claim — that a Vibe authors lasers — is corrected in S.1.3 and S.3 row 4.

**Question:** what is the simplest architecture that lets Aurora act as a genuinely creative Lighting Director — developing a coherent experience from the DJ's Phase and Vibe choice — without losing what the existing engines do well?

**Evidence labels.** **[V]** verified by reading the code at the baseline (file:line) · **[T]** verified by an existing test or the P0 harness (P0 numbers are proxy metrics on synthetic audio; thresholds provisional) · **[P]** proposal · **[A]** assumption · **[R]** needs the rig.
**What I read for this review:** all of `ShowDirector.cs` (830 lines), `ShowService.cs`, `ColorEngine.cs`, `StageEngine.cs`, `TransitionEngine.cs`, `RoomBrightness.cs`, the profile model (`Profiles.cs`, targeted), `MotionEngine.Evolve` and its structure, `MusicalStepping.cs` (signatures), the pattern libraries (grep for shared logic), the Studio→session→`ShowService.SetProfileOverrides` path, the golden test, and the five earlier documents. **What I did not read line by line:** the ~1,100 remaining lines of `MotionEngine` (Spider movement, lens animation, modulation internals), `PixelBarRunner`, `SpiderChoreographyMachine` internals, `EffectsEngine` (653 lines), and the Studio XAML. Findings about those rest on structure, signatures and tests, and are marked accordingly.

---

## 1. Executive assessment

**The existing architecture is sound. The creative gap is real but narrow, and it is not where the previous documents put it.**

1. **Aurora already has the right seam for a Lighting Director — and it is not inside any engine.** Every engine receives its profile as an *argument*, and `ShowDirector` chooses that profile in exactly seven places with the same expression, `override ?? vibe` (`:77, 139, 145, 489, 494, 546, 549`). **[V]** A director is therefore *one more source in a chain that already exists*, not a new layer. That makes the hybrid in §7 cheap and contradicts the instinct to either rewrite `ShowDirector` or bury sequencing inside `MotionEngine`.
2. **The previous roadmap's recommendation to host the Motion Sequence *inside* `MotionEngine` should be revised.** `MotionEngine` is already 1,287 lines carrying seven features (Spider movement, Spider lens animation, Spider choreography, wash choreography, Pixel Bar, path, modulation) behind one `Evolve` method **[V]**, and its random stream is consumed lazily by whichever feature first needs it (`PixelBarRandom()`, `MotionEngine.cs:31`), so a sequencer sharing that stream would perturb existing Vibes depending on call order. **[V]** Selecting *which* Motion profile is in force is a different concern from *executing* one; it belongs outside, at the seam. **[P]**
3. **`ShowDirector` is an execution coordinator that has accreted two jobs that are not coordination.** About 170 lines of `ApplyEffects` (UV, strobe, laser, atmosphere, blackout merging, `ShowDirector.cs:~597–790`) and ~120 lines of look blending (`BuildBlendedIntent`, `BlendStage`, `BlendPalette`, `BlendSegmentColors`) are pure functions of their inputs living in the coordinator. **[V]** Extracting them is behaviour-preserving, golden-protected hygiene that keeps the director from becoming a monolith *before* anything creative is added. **[P]**
4. **The one measured cross-engine conflict (≈7× luminance wander [T]) has a natural home that no earlier document identified: the merge point in `BuildBlendedIntent`.** Stage stores *roles*, not colours; colours resolve only where palette meets level (`ColorOf`, `:~600`), and `RoomBrightnessModel.Luma` already encodes how much light a colour carries. **[V]** A proactive, per-fixture level correction there is smoother than the Room Budget's reactive global scale and needs no change to Stage or Color.
5. **What is genuinely missing is time-varying behaviour, not more parameters.** A Motion profile holds exactly one path, one bar animation and one wash choreography **[V]**; a Vibe holds exactly one Color, one Stage and one Transition **[V]**. P0 showed that tuning the existing parameters moves "how often it changes" from 28 % to 76 % **[T]**; it cannot make a Vibe *do different kinds of things* over 15 minutes. That requires choosing among several related profiles over time, plus a way to enter and leave a gesture softly.

**Recommendation (detail in §7–§8): a hybrid of A and C — a small, separate `Conductor` that feeds the existing seams, plus three behaviour-preserving refactors of `ShowDirector`.** Not B (a lifecycle-centred rewrite of `ShowDirector`), and not a Motion-internal sequence. Staged so the first physical evidence arrives before any engine code.

---

## 2. Current architecture and responsibility map

### 2.1 Data flow and state ownership **[V]**

```
AudioSnapshot ─┐
               ▼
ShowContext ──► ShowDirector.Tick ──► RigIntent ──► (Rig, Dmx)
                 │
                 ├─ TransitionEngine ×2   _colorClock, _stageClock   (blend timers + progress)
                 ├─ ColorEngine           seed hue, last curated id  → ColorLook (palette)
                 ├─ StageEngine           (no state, rng)            → StageLook (roles + levels)
                 ├─ BuildBlendedIntent    merges the two looks per fixture
                 ├─ MotionEngine.Evolve   every tick; mutates the intents in place
                 ├─ EffectsEngine.Apply   operator effects; ApplyEffects merges them onto the intent
                 └─ RoomBudgetEnforcer    last; scales Dimmers down
```

| State | Owner | Lifetime |
|---|---|---|
| Active Phase, Vibe, five overrides, time scale, forced-blend flags, current/next Color and Stage looks, live palette | `ShowDirector` | Session |
| Seed hue; last curated palette | `ColorEngine` | Session |
| Blend timers and progress, music arm state | `TransitionEngine` ×2 | Reset on `SetProfile` (Vibe/Phase/linkage change) |
| Wash step, bar cursor, path cursor/trail, Spider choreography machine, modulation phases, Spider hold/release | `MotionEngine` | Reset when a feature stops being authored |
| Effect timers, UV/strobe/laser/atmosphere targets | `EffectsEngine` | Session (operator-driven) |
| Budget scale | `RoomBudgetEnforcer` | Per tick |

The class summary says "engines are stateless except for accumulated motion phase and effects timers" (`ShowDirector.cs:5`). **That is no longer accurate:** Color keeps a seed, Transition keeps clocks and arm state, Motion keeps many runners. **[V]** (Documentation fix only.)

### 2.2 How a Vibe becomes output **[V]**

1. `SetVibe/SetPhase/SetVibeFromAnyPhase` → `SettleBlends` (settle in-flight blends, freeze Spider arms) → `_vibe = …` → `RestartClocks` → `BeginForcedBlend` on both layers.
2. Each `Tick`: clocks evaluated once → `AdvanceColorLayer`/`AdvanceStageLayer` (a blend completing makes *next* the *current* look and generates a new *next*, **a full hold ahead of use**) → `BuildBlendedIntent` → `Evolve` → `Effects` → budget.
3. **Timing:** Color and Stage may be *linked* (one clock — all 32 catalog Vibes originally) or independent (`StageCadence`; the Catalog V1 Sunset Vibes). Motion has **no clock of its own and no blend**: it is evaluated per tick from the current profile and a `MusicalClock` it advances itself.
4. **Randomness:** five seeded streams in a fixed order (Color, Stage, Motion, two Transition) (`:102–107`). Color draws once per look; Stage once per fixture per look plus a role roll; Transition per timer reset; Motion lazily, per feature. A sixth appended stream cannot move the others. **[V]**
5. **Overrides:** five nullable fields; Color/Stage differences (compared by value, `ProfileValues`) force a blend, Motion/Transition/Effects take effect next tick, a Transition change that adds or removes `StageCadence` re-links the clocks and forces a blend.
6. **Handovers:** forced blends on both layers; Spider arms frozen until the blend settles then eased over 0.4 s (`SpiderReleaseDurationSeconds`); **Motion profile is switched, not cross-faded** — runners reset when their feature disappears. **[V]**

### 2.3 Where the profile choice is made — the seam **[V]**

| Line | Use |
|---|---|
| `:77` `ActiveTransition` | clocks, blend duration |
| `:139` | `_effectsOverride ?? _vibe.Effects` |
| `:145` | Budget from `(_stageOverride ?? _vibe.Stage)` |
| `:489` | `GenerateColor` |
| `:494` | `GenerateStage` |
| `:546` | Motion profile |
| `:549` | Stage profile passed to Motion as limits |

Plus three places that *compare* an override with the Vibe's own (`:263–264`, and `GetVibeProfiles` `:282`). Seven read sites, one expression. This is the architectural fact the rest of the review turns on.

### 2.4 Test and golden infrastructure **[V][T]**

`GoldenRegressionTests` replays a seeded 2,400-tick script (forced look, tuned Color override, clear, second handover) per Vibe and hashes **every fixture including the Pixel Bar and Spiders** (lasers and atmosphere excluded), pinning all 32 Vibes plus a legacy catalog. Engine, path, bar, Spider and slot tests number in the hundreds (Show suite: 985 pre-P0). The P0 harness adds a headless observation layer (`Aurora.Show.Tests/Measurement/`, uncommitted). This is a strong regression net; **anything that leaves a field null / a flag off is protected by it for free.**

---

## 3. Engine-by-engine findings

Format: responsibility · state · dependencies · capability · limitations · misplaced · verdict.

### 3.1 `ShowDirector` — **refactor (extract), do not grow**
- **Responsibility.** Lifecycle of Vibe/Phase/overrides; layer clocks and look generation; per-fixture blend; sequencing of the per-tick pipeline.
- **State.** The largest in the system (§2.1).
- **Dependencies.** All engines; `VibeCatalog`.
- **Limitations.** None creative — by design it makes no creative choice. It selects profiles by a fixed rule.
- **Misplaced.** (a) `ApplyEffects` and `WithUv` (UV/strobe/laser/atmosphere/blackout merge) — a pure function of `(intent, effects output, rig)` plus the `_budgetExempt` side effect; (b) look blending — pure functions of `(from, to, t, palettes)`. Both are already `static` or nearly. **[V]**
- **Verdict.** Remains an **execution coordinator**. Extract (a) and (b) into two internal static classes; add one `ProfileResolver` for the seven read sites; target well under ~400 lines. No creative logic goes into it (§7).

### 3.2 `ShowService` — **unchanged**
Thin facade with fault isolation (`Tick` catches, emits an all-dark intent, patches `Status`). **[V]** A conductor fault must degrade the same way: a throwing conductor returns "no hint", not an exception (§7.6).

### 3.3 `ColorEngine` — **unchanged now; one defensible extension later**
- **State.** Seed hue, last curated id, one rng. Generates **once per look**; holds no clock. **[V]**
- **Capability.** Procedural: Drift (Slow 10–30°, Medium 30–90°, Fast 90–180°) or Random jump; five harmonies; HSV saturation/brightness. Curated: uniform pick among enabled palettes, never the same twice running. A Curated↔Procedural switch carries the seed forward. **[V]**
- **Limitations.** (1) Hue travels the **whole wheel**; no arc confinement. (2) `Brightness` is HSV value, so a saturated blue is ≈10× dimmer than a green by luminance; Color knows nothing of luminance. (3) Harmony, step and saturation are fixed per profile — but are **re-read every call and safe to change between looks** (harmony is a pure function of the seed). **[V]** (4) Curated has a one-deep memory only.
- **Verdict.** Leave alone. Because it already tolerates a different profile on every call, a conductor that hands it a different `ColorProfile` per look needs **no engine change**. Luminance is *not* Color's job (§4.1).

### 3.4 `StageEngine` — **unchanged**
- **State.** None but the rng. `Plan` is a pure function of `(profile, rig)` + draws: per enabled fixture a level (Fixed or Random in a band), coordination by the partner's *fraction*, a ceiling clamp, then a palette-**role** roll. Participation = presence in the profile. **[V]**
- **Capability.** Participation, bands, ceilings, Synchronized/Opposing coordination, role weights, per-lens roles. The Room Budget is *owned* by the profile but evaluated elsewhere. **[V]**
- **Limitations.** Roles not colours (hence no luminance awareness — by design, and correctly: colours are Color's output). Coordination is only about the *level* fraction. Asymmetry beyond role weights and bands needs a different profile.
- **Verdict.** Unchanged. A stage "variant set" would be a *list of Stage profiles that share the same fixture keys and ceilings*, chosen by the conductor — again no engine change. Caveat: Motion is handed the Stage profile as its limits; the profile the *look* was generated from must be the one Motion sees (§7.5).

### 3.5 `TransitionEngine` — **unchanged**
- **State.** Timer accumulator, blend progress, music cooldown/arm/quiet state. A profile instance passed to `Evaluate` between cycles does not reset anything; `SetProfile` does. **[V]**
- **Capability.** Timer / Music (beat, energy rise, bass, transient, with bar/phrase quantisation and a fallback window) / Manual; independent Color and Stage cadences.
- **Limitations.** It schedules *looks*; it knows nothing about Motion. Quiet suppression applies to Music mode only (deliberately). Timer mode reads no audio.
- **Verdict.** Unchanged. Its `IsTransitioning` / `BlendProgress` are exactly the observations a conductor needs to **stagger** a composition boundary away from a colour blend. **[V]**

### 3.6 `MotionEngine` — **extend minimally; do not host sequencing; consider splitting later**
- **State.** Large and heterogeneous (§2.1). **Per-tick, un-blended.**
- **Capability (structure, signatures, tests).** Six wash patterns; Pixel Bar base (Solid/Gradient with up to 3 anchors, drift) + one parametric runner (heads, width, decay, occupancy, order, mirror, opposed, smooth/stepped); a cross-fixture path (Wave, Converge, Diverge, Call & Response) over WL→PB1–8→WR; Spider movement, lens animation and a generative choreography machine with a plan→build→hold/move→release lifecycle; five modulation kinds; additive `MusicalClock` with bar/phrase signals and timer fallback. **[V]**
- **Limitations.** One of each gesture per profile; no gesture entry/exit (heat is applied at full strength the instant a gesture exists — hence the measured hard-cuts [T]); no cross-fade on profile change; modulation addresses fixtures, not zones; path `Dark` background suppresses washes in one tick.
- **Misplaced.** Not misplaced, but **overloaded**: seven features in one 1,287-line class and a lazily-shared random stream make it the wrong place for a further, orthogonal concern.
- **Verdict.** Extend by exactly **one scalar** — a *presence* cue multiplying the heat arrays at `:676` (bar) and `:747` (path) — passed as a parameter, not stored on the profile. Leave the rest. Splitting its seven features into collaborators is worthwhile but **independent** of the creative work and should not be a prerequisite.

### 3.7 `EffectsEngine` + `ApplyEffects` — **unchanged (operator ownership confirmed)**
- **Ownership.** Effects are selected by `_effectsOverride ?? _vibe.Effects` and are otherwise operator-driven: UV and haze are held targets, strobe/laser are triggered. The catalog test asserts no Vibe activates UV, strobe, haze or blackout. Atmosphere is replaced outright on the intent and is outside the budget model. **[V][T]**
- **Isolation.** `ApplyEffects` writes UV, Strobe, Laser, Atmosphere and, for forced white strobe or UV-lit dark washes, the intent itself and adds the fixture to `_budgetExempt`. **[V]** Motion writes only `Dimmer`, `IsActive` (darken), `Color`, `SegmentColors`.
- **Verdict.** A conductor must have **no write path to Effects**: its output type should be a Motion/Color/Stage profile choice, never an `EffectsProfile`. Extract `ApplyEffects` from `ShowDirector` (3.1).

### 3.8 `RoomBudgetEnforcer` / `RoomBrightnessModel` — **unchanged; reuse `Luma`**
- A reactive, global, instantaneous (down) / eased (up) scale over the final output, estimated with weights that are **uncalibrated** (bar 2.0 vs wash 1.0). **[V]** It is a safety net, not a compositional tool: a travelling wave between heavy and light fixtures can make it pump the whole rig (documented, unmeasured).
- **Reuse.** `RoomBrightnessModel.Luma` is the repository's existing statement of "how much light a colour carries". The luminance fix should use it rather than a second formula. **[V]**
- **Verdict.** Unchanged; recalibrate on the rig (already a known gap).

### 3.9 Audio integration and musical timing — **unchanged; one gap**
`MusicalClock` (beat, bar, phrase4/8, locked flag, timer fallback at last tempo), `StepCounter`/`StepClock`/`AlignedStepCounter` give Motion bar-aligned stepping; `TransitionEngine` has its own quantisation. **[V]** Two parallel implementations of "wait for the next boundary" (Motion's clock, Transition's arm state). Phrase is `BarIndex/4`, `/8` from lock, not detection (documented). P0 found timer-mode Vibes ignore audio and the one music-aware Sunset Vibe is inert in silence. **[T]** A conductor would use `MusicalClock`-style boundaries only as an *optional alignment of when a composition changes*, never as a requirement.

### 3.10 Pixel Bar, wash and Spider choreography — see §6
Rich and under-composed: the bar's runner, the path and the Spider machine each already implement *a* lifecycle for their own gesture; nothing composes gestures over time.

### 3.11 Vibe and Profile models — see §4
`VibeDefinition` is five non-null profile references plus identity. Profiles are immutable records compared by value (`ProfileValues`) and carried through Studio as `ProfileOverrides`. **[V]**

### 3.12 Studio integration **[V by structure]**
Studio edits a **copy** of the five profiles and applies it as `ProfileOverrides` through `AuroraSessionService.SetProfileOverrides → ShowService → ShowDirector` (`StudioPage.xaml.cs:130, 155`); `GetVibeProfiles()` returns the *bound* five. Live preview is the real pipeline's `RigFrame`; the path strip reads `ShowStatus.Path`. Consequence for any composition feature: **Studio's mental model is "the Vibe is five records"**; a Vibe that varies them over time needs (a) a visible "what is the conductor doing" status and (b) a clear rule that an override replaces that engine's profile and silences the conductor for it.

---

## 4. Creative capability assessment

Classification: **I** implemented and tested · **U** implemented but underused · **M** genuinely missing · **R** rig-unvalidated. Evidence as §2/§3; P0 numbers **[T]**.

### 4.1 Color
| Capability | Status |
|---|---|
| Procedural (Drift/Random, 5 harmonies); Curated pools | **I** |
| Harmony / saturation / step changes **between looks** | engine tolerates it **[V]**; **M** at the profile level (one fixed point per Vibe) |
| Palette relationship range (WL/WR separation) | **M** — bounded by the one harmony (Analogous 0–56°, Split to 171°) |
| Luminance coordination | **M** — 7× wander; Color and Stage blind to it; lives properly at the merge point |
| Smooth transitions between generation modes | **I** — seed carries across |
| Hue-arc confinement | **M** |

### 4.2 Stage
| Capability | Status |
|---|---|
| Participation, bands, ceilings, coordination, role weights, per-lens roles | **I** |
| Asymmetry beyond bands/role weights; changes in composition over time | **U** — `Random` bands and per-look role rolls exist; no *kind* of composition change within a Vibe |
| Room Budget | **I** but uncalibrated **R**; reactive |

### 4.3 Motion
| Capability | Status |
|---|---|
| Pixel Bar: 8 zones, gradient base, parametric runner (11 presets), path integration | **I**, **U** (Sunset uses a still bridge or a faint comet) |
| Spider lens-level patterns (5 kinds, relationships) and generative choreography with staging | **I**; richest staging in the repo; out of Sunset |
| Wash choreography (6 patterns, 4 colour modes) | **I** |
| Cross-fixture path and gestures (Wave/Converge/Diverge/Call & Response) | **I**, **R**; 5–23 s loops, hard-cut `Dark` background **[T]** |
| Pattern combinations and layering | **I** limited: one of each, later writer wins per zone (path over bar animation) |
| Pattern transformation / morphing over time | **M** |
| Modulation and pulsation (5 kinds, per fixture set) | **I**, **U** (WL/WR breathing out of step is absent from ambient Vibes) |
| Smooth gesture entry/exit | **M** |
| Generative choreography | **I** for Spiders only; **M** for the rest (and see §6 on M3) |

### 4.4 Transition
| Capability | Status |
|---|---|
| Colour/Stage look cadence, independent clocks | **I** |
| Musical timing (quantised, fallback) | **I**; Motion has a separate parallel implementation |
| Motion handovers | **M** — profile switch, no cross-fade |
| Coordinated composition changes | **M** — independent clocks are a strength, but nothing coordinates a *gesture* change with them |
| Continuity/interruption | **I** for looks (forced blends, settle); Spider freeze/release |

### 4.5 Effects
Operator-owned and isolated (3.7). **Confirmed.**

### 4.6 The pattern across all four
The system is strong at **instantaneous richness** (many fixtures, many patterns, each well-parameterised) and weak at **temporal composition**: nothing chooses, remembers, introduces or retires a gesture. The earlier documents reached the same conclusion; the new point is *where it can be added cheaply* (§7).

---

## 5. Proposed Vibe model

### 5.1 Principle
Keep the five-profile Vibe as the **Home composition** and add an optional **Character** that describes how the Vibe may *depart from and return to* it. This is the previous documents' model, with two simplifications backed by this review: (1) a composition is a set of **profile choices at the existing seams**, not a new data structure of its own; (2) exclusions are **absences and tests**, not a field.

### 5.2 Shape **[P]**
```
VibeDefinition (unchanged: Id, Name, DisplayName, Color, Stage, Motion, Transition, Effects)
 + Character? (null for all 32)
     Identity     : text (documentation)                       — "a slow horizon of light"
     Home         : Composition                                — usually = the Vibe's own five profiles
     Compositions : list of Composition (the permitted, preferred behaviours)
Composition
     Name
     Motion       : MotionProfile?        (null = Home's)
     Color        : ColorProfile?         (null = Home's)  — v2, restricted
     Stage        : StageProfile?         (null = Home's)  — v2, restricted
     Dwell        : min–max seconds (and optional bars when locked)
     Weight       : preference
     Entry/Exit   : presence seconds
     Follows?     : names allowed to precede/follow (compatibility)
```

| Requested property | Where it lives |
|---|---|
| Recognisable identity | `Identity` + `Home`; Home is most of the time |
| Hard fixture/intensity boundaries | **Stage's fixture rules, unchanged**; compositions may *narrow* but never widen them (checked in a test, §9) |
| Permitted behaviours | the `Compositions` list — nothing else is reachable |
| Preferred behaviours | `Weight` |
| Compatible combinations | `Follows` + each composition being authored as a coherent set |
| Development strategy | the conductor's four rules (§6.3), parameterised by dwell/weight/home-pull |
| Exclusions | what is absent (fixtures not in Stage, gestures not listed) + a per-Vibe test |

### 5.3 What it does not do
It does not merge Vibes, choose Vibes, or reach Effects. It does not make "fewer Vibes" a goal; a Vibe's identity is the DJ's communication channel. A Vibe without `Character` behaves exactly as today.

### 5.4 Studio
A Vibe with `Character` shows its compositions and the current one read-only (status like the path strip). Editing a profile in Studio overrides that engine as today and **silences the conductor's contribution to that engine** (so an operator's tuning is never fought).

---

## 6. Creative orchestration

### 6.1 Where the responsibility belongs

| Candidate home | Verdict |
|---|---|
| Inside `ShowDirector` | **No** — it is the execution coordinator and already carries the Effects merge and look blending; creative logic would make it the monolith the brief warns about |
| Inside `MotionEngine` (previous roadmap) | **No** — already overloaded, lazily-shared rng, wrong concern (selection vs execution), and cannot coordinate Color/Stage later |
| A **separate small component the director consults** | **Yes** |

The Lighting Director is therefore a **role realised by a small `Conductor`** that (a) decides, (b) is consulted at the existing seams, (c) never renders anything and (d) has no write access to Effects, fixtures, Phase or Vibe.

### 6.2 Contract **[P]**
```
Conductor
  Update(dt, ConductorInputs)         // inputs: audio-derived MusicalClock signals, layer states
  Effective(ProfileSet vibe)          // returns the profile set the engines should use now
  Cue                                 // presence etc., for MotionEngine
  Reset()                             // Vibe/Phase/override change
  Diagnostics                         // for ShowStatus / Studio
```
`ConductorInputs` is a small immutable snapshot: elapsed (time-scale aware), `colorBlending`, `stageBlending`, `colorBlendProgress`, locked/bar/phrase signals. It does **not** read the rig, the intents or the palette (no coupling to output).

### 6.3 The decision procedure (the whole "intelligence") **[P]**
At each composition end: **filter** to compositions allowed after the current one and not just played; **weight** by `Weight`, a recency penalty over the last ~3, and a home pull that grows with time away; **draw** from the conductor's own seeded stream; **rest** between compositions (a rest of 0 to a few tens of seconds, sometimes long), during which the Home composition shows. That is all. No rule language, no scoring of looks, no learning.

Capabilities mapped to the brief:

| Need | Mechanism |
|---|---|
| Select compatible behaviours | `Follows` + the authored list |
| Develop over time | sequence of compositions, each at a creative pace |
| Introduce and retire choreography | presence envelope (§8.3) |
| Coordinate Color/Stage/Motion | v1: **stagger** (avoid entering/leaving during a Color or Stage blend); v2: restricted Color/Stage profile choices |
| Remember recent decisions | last-3 history |
| Avoid short loops | unequal dwell ranges; composition variety; recency penalty |
| Intentional stability & contrast | Home + rests as first-class states |
| Respond selectively to music | optional boundary alignment (phrase) and bar-unit stepping *within* compositions; never required |
| Return to recognisable compositions | home pull |

### 6.4 Why not more
A generic rules engine, scripting language or LLM is not warranted: the P0 evidence shows the headline measure is reachable with authored profiles, and the missing capability is *selection among authored alternatives*, which is a weighted draw with a history and a rest. Anything richer should be justified by a rig finding first.

---

## 7. Composition lifecycle

A **Composition** = one entry of `Character.Compositions` + the parameters resolved when it is *planned*.

```
 Planned ─► Entering ─► Established ─► Leaving ─► Rest ─► (next Planned)
              presence↑    dwell        presence↓   Home
```

| Stage | What happens | Owner | Notes |
|---|---|---|---|
| **Selection** | Filter/weight/draw (§6.3) | Conductor, own stream | Only at a boundary; never mid-gesture |
| **Parameter resolution** | Any ranges in the composition (dwell, entry seconds) are drawn once and frozen into an immutable `ResolvedComposition` | Conductor | Deterministic; decision record kept for diagnostics |
| **Activation** | Conductor starts returning this composition's Motion profile from `Effective`; presence ramps 0→1 over `Entry` | Conductor → `MotionEngine` via cue | The runner starts from presence 0, so there is no pop. Preferred start: **not** during a Color/Stage blend (stagger, with a bounded wait) |
| **Evolution** | Motion executes per tick as today; Color and Stage continue on their independent clocks | Engines | Independence preserved: the conductor never touches the clocks |
| **Look boundary** (v2 only) | When Color/Stage generate their next look the conductor may supply a restricted profile choice | Conductor at `GenerateColor/Stage` seams | The look is stamped with the profile it was generated from; Motion's limits come from the *current look's* profile (see 7.5) |
| **End** | Dwell elapses (or a phrase boundary within a tolerance when locked) → presence ramps to 0 over `Exit` | Conductor | |
| **Rest** | Home composition shows; rest length drawn; sometimes long | Conductor | A still Home is a legitimate look |
| **Next** | Back to Selection | Conductor | |

### 7.1 Interruptions and overrides **[P, consistent with the verified director behaviour]**
| Event | Rule |
|---|---|
| **Vibe or Phase change** | `Conductor.Reset()` in `RestartClocks`' place: composition abandoned, Home restored, presence 0 → ramp. The director already forces a blend and resets Motion runners. |
| **Operator Motion override set** | Conductor's Motion contribution **suspended** (override wins); state retained |
| **Override cleared** | Resume at Rest (so the operator's tuning is not followed by an abrupt gesture) |
| **Operator Color/Stage override** | Forced blend; conductor staggers until it settles; a v2 Color/Stage hint is ignored for that engine while overridden |
| **Pause (`SetTimeScale(0)`)** | Conductor uses the time-scaled delta — it must pause with the transitions it staggers around. *Note:* Motion today receives the **unscaled** delta **[V:`:549`, Evaluate gets `_timeScale`, Evolve does not]**; the conductor should follow the transitions, not Motion. Decision §10.3. |
| **Fault** | Conductor failure ⇒ "no hint" (Vibe's own profiles); logged; never an exception to `ShowService` |

### 7.2 Independent Color/Stage clocks vs per-tick Motion — the reconciliation
The conductor has its **own** clock (dwell/rest), unrelated to the layer clocks. Coordination is *by observation* (stagger) not by control, so the useful independence of Color/Stage is kept and the "everything changes at once" failure is avoided without coupling the engines. **[P]**

### 7.3 Determinism **[P]**
All conductor randomness comes from one new seeded stream appended after the existing five. Draws happen only at composition boundaries, from `ResolvedComposition` plans, never per tick. With `Character == null` no conductor code runs and no draw is made, so the 32 goldens cannot move. The existing gesture tests already use "draws no random numbers" as a proof pattern. **[V]**

### 7.4 Presence is an envelope, not a cross-fade
Cross-fading two Motion profiles would double the runner state and invent blend semantics for seven features. A presence scalar on the two heat producers gives soft entry/exit and stillness, and compositions are authored to start and end at the floor. Cross-fade stays out. **[P]**

### 7.5 One hazard worth recording
Motion receives the Stage profile as its *limits* (`:549`) while the *look* was generated from `Stage` at generation time. If a future conductor supplies different Stage profiles per look, Motion must be handed the profile belonging to the **current look** (and, mid-blend, the stricter of the two). The cheap protection: `StageLook` retains its profile reference, and v2 variants must share fixture keys and ceilings (checked by a test). Because this is the only real coupling hazard, **v1 does not supply Stage variants.**

---

## 8. Pattern and choreography architecture

### 8.1 What is shared today **[V by grep/structure]**
Four independent pure-function libraries map "positions 0..n-1 and a phase" to per-position factors: `WashPatterns` (washes), `PixelBarPatterns`/`PixelBarRunner` (8 zones), `PathPatterns`/`PathRunner` (WL→bar→WR route), `SpiderPatternGenerator` (16 lenses over a serpentine/arm topology). Each re-implements progression (Forward/Reverse/PingPong appears in at least five places: `WashPatterns`, `PixelBarPatterns` ×2, `PathPatterns`, `PathRunner`, `MotionEngine:1067`), trail/decay, and a notion of mirror/centre-out. The *fixture-specific* parts — which unit has which index, how a factor becomes colour/level, geometry — are in the glue (`MotionEngine.Apply*`) and the topology files.

### 8.2 Should they share more?
**A little, opportunistically — not as a prerequisite and not as a graph.**
- **Reusable mathematical primitives (candidates):** a progression index (`Forward/Reverse/PingPong` over a cycle), a trail/decay kernel, a symmetric fold (mirror/ring distance from centre), an eased envelope, a position-to-colour gradient lookup. These are tiny pure functions.
- **Stay fixture-specific:** physical order, zone/lens indexing, how heat becomes a wash level between Stage's Min and composed level (`WashLevel`), Spider arm mechanics, the bar's single global dimmer.
- **Why not now:** the duplication is shallow and golden-covered; consolidating it does not unlock the creative gap. Extract a primitive **when a milestone touches that code anyway**, behind the same golden/tests (the bar's `PixelBarPatterns` and the path both being modified for presence is the natural moment).
- **No animation graph:** nothing in the repository requires composition of arbitrary node networks; the need is one sequencer over a few authored profiles.

### 8.3 What the creative gap requires from patterns
1. **Presence** (soft entry/exit) — at the two heat sites.
2. **Pattern morph** (width/spread/heads over time) — *deferred*; approximated by sequencing similar compositions through stillness.
3. **Layering** — currently "one of each, later writer wins". Sufficient for Sunset #2 (path owns bar zones, base shows under).

---

## 9. Architectural options

### Option A — Incremental extension (Motion sequencing, targeted fixes)
Add a Motion Sequence inside `MotionEngine`; presence envelope; luminance fix where convenient.

### Option B — Evolutionary refactoring around a composition lifecycle
Re-centre `ShowDirector` on a lifecycle (Planned/Active/Ending) that owns look generation, profile resolution and sequencing.

### Option C — Dedicated creative orchestration
A separate Lighting Director component that plans compositions and feeds the engines.

### Comparison

| Criterion | A | B | C | **Recommended hybrid (A+C-lite+refactors)** |
|---|---|---|---|---|
| Creative flexibility | Motion only; cannot coordinate Color/Stage | High | High | Motion now; Color/Stage hints reachable later at the same seams |
| Architectural clarity | Worse: selection buried in a 1,287-line engine with a shared rng | Mixed: lifecycle concept clear, `ShowDirector` grows | Best conceptually, risk of speculative surface | Clear: one new class with a contract; engines unchanged |
| Complexity | Low initially, grows | **High** — touches the most-tested class | Medium–high if planner is rich | Low–medium; planner is four rules |
| Testability | Entangled with Motion state | Hard (golden covers the class being rewritten) | Good (pure function of inputs) | Good: conductor is a pure state machine over inputs |
| Runtime performance | Negligible | Negligible | Negligible | Negligible (draws only at boundaries) |
| Determinism | Risk: shared lazily-drawn Motion stream | Risk: reordering draws | Own stream | Own appended stream; null-guarded |
| Studio implications | Motion tab owns sequencing | Larger rework | New "Character" surface | Read-only conductor status; override rules defined |
| Backward compatibility | Good (null) | **Highest risk** | Good (null) | Good (null); refactors are golden-protected |
| Migration effort | Small | Large | Medium | Small → medium, staged |
| Long-term maintainability | Poor: Motion keeps growing | Medium | Good if scope held | Good; scope guard is the 4-rule contract |

### Recommendation: **hybrid — C in its smallest form, fed through A's seam, with B's useful parts taken as three small refactors**
- **From C:** a separate `Conductor` with a narrow contract (§6.2).
- **From A:** targeted, opt-in capabilities (presence cue, luminance level correction) and a Motion-first scope.
- **From B:** only the part with clear value — make `ShowDirector` a coordinator by extracting the Effects merge, the look blending, and a `ProfileResolver` for the seven read sites. **No lifecycle rewrite.**

This is neither "smallest code change" (it adds a component and three refactors) nor a rewrite; it is the smallest structure that keeps the creative decision outside the executors, which is the property the brief asks for.

### What this revises in earlier documents
| Earlier proposal | Position now |
|---|---|
| Composition Architecture (Director as a third source; own stream; null on all 32) | **Retained** — the seam analysis confirms it; scope reduced to Motion-first |
| P0 no-go on the *full* Director | **Retained** — the recommended conductor is not that |
| Roadmap: Motion Sequence *inside* `MotionEngine` | **Revised:** separate `Conductor`; `MotionEngine` gets only a presence cue |
| Roadmap: luminance "Stage-side compensation" candidate | **Revised:** at the merge point (`BuildBlendedIntent`/`ColorOf`), reusing `Luma`; Stage and Color untouched |
| Roadmap: presence envelope | **Retained**, as a parameter not a profile field |
| Roadmap C0 (rig session first) | **Retained, and strengthened** (it gates everything) |
| M3 generative choreography | **Retired as an independent project** — subsumed: a conductor over authored compositions with ranges *is* the generative planner; Spider's existing machine stays |
| M4 Studio authoring/preview | **Revised** to a read-only conductor status first; sequence editor deferred |
| Choreography M1/M1.5/M2 | **Retained** (the path/gesture/Studio work is the material the conductor sequences) |

---

## 10. Recommended target architecture

```
VibeCatalog ──► ShowDirector (execution coordinator, ~350 lines target)
                  │
                  ├─ ProfileResolver ── override ▸ conductor ▸ vibe   (one place, seven read sites)
                  │        ▲
                  │        └── Conductor (own stream; Character-bearing Vibes only)
                  │                inputs: dt×timeScale, MusicalClock signals, layer blend states
                  │                outputs: effective profile set, presence cue, diagnostics
                  ├─ TransitionEngine ×2 / ColorEngine / StageEngine     (unchanged)
                  ├─ LookBlender (extracted)  + luminance level correction (opt-in)
                  ├─ MotionEngine.Evolve(…, cue)                          (+ presence)
                  ├─ EffectsComposer (extracted ApplyEffects)             (operator only)
                  └─ RoomBudgetEnforcer                                    (unchanged)
```

### 10.1 ShowDirector's role
It **stays an execution coordinator.** It resolves profiles through `ProfileResolver`, runs the per-tick pipeline, owns lifecycle (Vibe/Phase/override/forced blends), and *consults* the conductor. It makes no creative choice.

### 10.2 What stays unchanged
`ColorEngine`, `StageEngine`, `TransitionEngine`, `EffectsEngine`, `RoomBudgetEnforcer`, `ShowService`, `MusicalClock`, all 32 Vibes, the 48-slot catalog, DMX mappings, the DTO chain, Effects ownership, the golden/test infrastructure.

### 10.3 What is refactored (behaviour-preserving, golden-gated)
1. **`ProfileResolver`** replaces the seven `x ?? _vibe.x` expressions.
2. **`ApplyEffects`/`WithUv`** → `EffectsComposer` (static; the `_budgetExempt` set passed in).
3. **Look blending** (`BlendStage`, `BlendPalette`, `BlendSegmentColors`, `ColorOf`) → `LookBlender`.
Each is a mechanical move; the golden hashes and Effects tests are the proof. (A fourth, splitting `MotionEngine`'s seven features, is valuable but independent and optional.)

### 10.4 What is added
`Conductor` (+ `Character`/`Composition` records, null on all 32); a presence cue into `MotionEngine`; an opt-in luminance level correction at the merge point; conductor diagnostics in `ShowStatus`; read-only Studio status; test-project scenarios.

### 10.5 Luminance — the proposed location
At `ColorOf`/`BlendStage` the director knows `(role → colour, level)`. A correction of the form *level × min(1, Lref / Luma(colour))* (down-only, so Stage's ceilings still hold) would bound the drift proactively and smoothly (it follows the palette blend). It reuses `RoomBrightnessModel.Luma`, needs **no Stage or Color change**, is opt-in per Stage profile (`LuminanceReference` null = off), and is separate from the reactive Room Budget. **[P]** The rig decides whether the 7× drift matters at all (**[R]**) and the reference value; the harness measures the effect.

---

## 11. Migration and compatibility

| Constraint | How preserved |
|---|---|
| 32 Vibes, goldens | New fields null/off by default; conductor code unreachable when `Character == null`; refactors are mechanical and gated by the same hashes |
| 48-slot catalog and reserved IDs | No change; `Character` attaches to `VibeDefinition`, drafts untouched |
| Studio | Overrides behave as today; added read-only status; override-silences-conductor rule |
| Operator overrides | Always win per engine (`override ▸ conductor ▸ vibe`) |
| DMX/fixture definitions | Untouched; no Rig/Dmx/Audio change |
| Effects ownership | Conductor has no Effects output type; catalog test extended to sequenced Vibes |
| Determinism | Appended sixth stream; boundary-only draws; ordered inside the conductor |

**Unavoidable behaviour changes:** none for existing Vibes. For a *sequenced* Vibe: a Studio Motion override silences the sequence for Motion; and (documented) Motion in a sequenced Vibe is no longer constant for the session.

---

## 12. Prototype design

### 12.1 What it must prove
Not parameter variation: that **one recognisable Vibe, given a few related compositions and a conductor, develops over 10–15 minutes without becoming a loop or becoming unpredictable.**

### 12.2 Sunset #1 — WL/WR only (reference, no new capability)
The P0 control `t-slow`, **plus the conductor with Motion-only compositions that differ in breath relationship**: *Incommensurate* (home), *Antiphase*, *Unison swell*, *One-leads-the-other*, with presence-free (modulation only) entry. It tests the conductor and the history rules on the simplest rig, where cost and risk are lowest, and it shows whether *relationship kind* changes read as development. Colour stays as in the control (fixed harmony).

### 12.3 Sunset #2 — WL/WR + Pixel Bar (primary)
As specified in the roadmap §8: Field (home), Tide, Gather, Answer, Breath; `Floor` background; entry/exit through stillness; no Spiders/Spot/Effects; Medium-step analogous colour on its own cadence. The new content relative to the roadmap is the **host** (Conductor, not Motion) and the **stagger rule** (compositions avoid colour blends).

### 12.4 Automated vs physical
| Automated (P0 harness extended) | Physical |
|---|---|
| Determinism; `Character = null` ⇒ goldens identical; conductor draws only at boundaries | Does the bar read as one line with the walls? |
| Zero snap ticks across composition boundaries; participation limited to WL/WR/PB; no Effects; ≤ ceiling | Does Tide / Answer / Gather *read* as what they are? |
| Composition sequence: no immediate repeats, home fraction in band, longest stillness, variety at 5/10/15 min | Does stillness feel intentional or like a stall? |
| Luminance max/min and L* range, with and without the level correction | Is the 7× drift noticeable? Bar level and Budget weights |
| Staggering: fraction of boundaries inside a colour blend | Whether the DJ needs to intervene (primary outcome) |

The 20-second threshold is a **diagnostic** only, not a pass/fail.

---

## 13. Prioritised roadmap

Foundational (F) versus optional creative (O). Milestone names **S0–S7** (to avoid collision with M/C labels).

### S0 — Rig baseline and calibration (F, no engine change)
**Purpose:** first physical look; bar level, order/orientation, luminance drift, A/B of the control against Immersive Glow; replace placeholder thresholds. **Required:** harness extension only (Beat/Music references, threshold file, A/B scoring, one-composition-per-run scenarios for Sunset #2). **Reuses:** Studio overrides, P0 harness. **Tests:** existing suites unchanged. **Studio:** none. **Physical:** plan P1–P6, §12.4. **Risks:** none to code. **Completion:** a calibration note. *(Retains roadmap C0.)*

### S1 — Behaviour-preserving extraction (F)
**Purpose:** keep `ShowDirector` a coordinator before adding anything. **Required:** `ProfileResolver`, `EffectsComposer`, `LookBlender`. **Tests:** 32 goldens + legacy hashes, Effects and layer-cadence tests, P0 determinism. **Studio:** none. **Physical:** none. **Risks:** subtle ordering of the `_budgetExempt` side effect; low (mechanical). **Dependency:** none; may run beside S0.

### S2 — Luminance correction (F if S0 says the drift matters; O otherwise)
**Purpose:** a developing show that does not wander in brightness. **Required:** opt-in `LuminanceReference` on `StageProfile` (null = off), applied at the merge point using `Luma`. **Tests:** goldens unchanged (null); harness max/min and L*; ceilings never exceeded; blend continuity. **Studio:** one control on the Stage tab. **Physical:** on/off in the room. **Risks:** interaction with Room Budget; changes the look of any opting-in profile. **Dependency:** S1, S0.

### S3 — Presence cue (F)
**Purpose:** soft gesture entry/exit; stillness as a state. **Required:** a scalar parameter on `MotionEngine.Evolve` multiplying bar and path heat. **Tests:** presence 1 ⇒ bit-identical (goldens, 38+ path/bar tests); ramp tests; harness continuity. **Studio:** none. **Physical:** watch a gesture in/out. **Risks:** low; must not leak into Spider paths or `Dark` semantics. **Dependency:** S1.

### S4 — Conductor v1 (F)
**Purpose:** a Vibe can develop. **Required:** `Character`/`Composition` records (null on all 32); `Conductor` (§6); wiring through `ProfileResolver`; stagger; diagnostics; reset on Vibe/Phase/override events. **Reuses:** `MusicalClock` signals, `TransitionEngine.IsTransitioning`, the Spider machine as a lifecycle precedent. **Tests:** determinism; null ⇒ goldens; no immediate repeats; home fraction; stagger; override suspends/resumes; Vibe/Phase reset; fault ⇒ no hint; Effects never touched; pause follows time scale. **Studio:** read-only status. **Physical:** none to land. **Risks:** scope creep (guard: four rules, no new gestures); override interplay. **Dependency:** S1, S3.

### S5 — Sunset #1 and #2 experimental compositions + A/B (O, the vertical slice)
**Purpose:** the prototype in the room. **Required:** two experimental Character-bearing profile sets bound to no Vibe and no slot (picker entries), harness scenarios, catalog test for exclusions. **Physical:** blind A/B of 10–15 minutes against the best fixed alternative; primary outcome = DJ interventions. **Completion:** the operator's decision.

### S6 — Decision gate (F)
Promote to a draft slot (a separate creative-design request), extend to another phase, or add **Conductor v2** (restricted Color hints; Stage variants under §7.5). No work is assumed.

### S7 — Optional structural clean-ups (O)
Split `MotionEngine` into collaborators; extract shared progression/trail primitives when touching those files; unify the two "wait for the next musical boundary" implementations. Independent of the creative work.

**Dependencies:** S0 ∥ S1 → (S2 ∥ S3) → S4 → S5 → S6; S7 anytime.

### Retained / revised / retired
| Earlier item | Disposition |
|---|---|
| Choreography M1, M1.5, M2 | **Retained** |
| M3 generative choreography | **Retired as separate; subsumed by S4 + authored ranges** |
| M4 Studio authoring | **Revised:** read-only status first, editor deferred |
| Roadmap C0 | **Retained → S0** |
| Roadmap C1 luminance | **Revised → S2** (merge point, opt-in) |
| Roadmap C2 presence | **Retained → S3** |
| Roadmap C3 Motion Sequence | **Revised → S4** (Conductor, not Motion) |
| Roadmap C4 / C5 | **Retained → S5 / S6** |

---

## 14. Risks and unresolved decisions

### 14.1 Risks
| Risk | Mitigation |
|---|---|
| Conductor grows into a rules engine | Contract fixed at four rules; no new gestures in v1; exclusions are tests |
| Sequenced Vibes feel aimless | Home pull, rests, S5 A/B; reopen with a section notion only on evidence |
| Override interplay confuses the operator | Explicit precedence; status visible in Studio; override silences the conductor for that engine |
| Motion limits mismatch if Stage variants are introduced | v1 supplies none; v2 variants share fixture keys/ceilings; look retains its profile (§7.5) |
| Refactors disturb goldens | Mechanical moves; hashes gate each |
| Luminance fix changes appearance | Opt-in; rig A/B |
| Pixel Bar physical behaviour unknown **[R]** | S0 before code |
| Proxies mislead | Used for regression/ordering only; physical decides |
| This review under-read `MotionEngine` internals, `EffectsEngine`, `PixelBarRunner`, Spider machine, Studio XAML | Findings there rest on structure/tests; verify during S1/S3 |

### 14.2 Assumptions (unverified)
That a four-rule selector suffices for a watchable 15-minute arc **[R]**; that presence-through-stillness reads as development rather than interruption **[R]**; that the luminance drift is noticeable in the room **[R]**; that `Luma` (Rec.709) approximates the real emitters closely enough to set a reference **[A]**; that the conductor can follow time-scaled delta without observable differences in Studio preview **[A]**.

### 14.3 Decisions requiring your approval
1. **Architecture:** hybrid — a separate `Conductor` consulted at the existing seams, plus three behaviour-preserving extractions from `ShowDirector` — *instead of* a Motion-internal sequence or a `ShowDirector` lifecycle rewrite.
2. **Scope of v1:** Motion-only compositions; Color/Stage hints deferred (S6).
3. **Time semantics:** the conductor follows the **time-scaled** delta (pauses with transitions), unlike Motion today.
4. **Luminance:** opt-in correction at the merge point reusing `Luma`, decided after S0 — or no correction if the rig says the drift does not matter.
5. **Refactor gate:** extract `ProfileResolver`, `EffectsComposer`, `LookBlender` (S1) before any creative code.
6. **Prototype form:** two experimental Character-bearing profile sets, bound to no Vibe and no slot.
7. **Studio:** read-only conductor status in v1; no sequence editor.
8. **Retire M3** as an independent project.

---

## 15. What this review does not claim
It does not claim the conductor will look good (that is S5), that every engine was audited line by line (see the header — **now superseded by the Supplemental Review below, which closes most of those gaps**), that the proxies predict perception (P0 §8), or that any parameter is final. Everything marked **[P]** is a proposal; everything **[R]** needs the room.

> **Reading order.** §1–§15 are the first review. The **Supplemental Review** that follows was written after reading the previously uninspected code. **Where they disagree, the Supplement governs.** Corrections are itemised in S.3.

---
---

# Supplemental Review — Complete Engine and Studio Inspection

**Status:** read-only; documentation only. Nothing implemented, committed or modified outside this file.
**Evidence labels** as above.

## S.0 What was read in this pass

| Component | Coverage |
|---|---|
| `MotionEngine.cs` | **All 1,287 lines**: `Evolve`, Spider movement and release-ease, stepped movement, choreography stepping and events, Spider lens animation, Pixel Bar, path, wash choreography, modulation, helpers |
| `PixelBarRunner.cs` | All; `PixelBarPatterns.cs` — base, composition and runner-facing functions (the order/set helpers by signature and use) |
| `PathRunner.cs` | All |
| `SpiderChoreographyMachine` (`SpiderChoreography.cs`) | All of the machine; `SpiderPatternGenerator` and `SpiderTopology.SpiderLensField.ToColors`/relationships read where they are called (pure functions, no state) |
| `MusicalStepping.cs` | All |
| `EffectsEngine.cs` | The first ~330 comment-stripped lines (all state, `Apply`, requests, UV/atmosphere fades, laser tracking and bank rendering entry). **Not read:** the remaining laser content/geometry rendering helpers (pure byte-level rendering, irrelevant to composition) |
| `ShowStatus`, `ProfileSource`, `ProfileValues` use | `ShowStatus` all; `ProfileSource` emit logic and its type switch; `ProfileValues` by use |
| Studio | `StudioPage.xaml.cs` all; `AuroraSessionService` override/applied-profile section; `MotionEngineControl` load/build/picker/notify paths; `ColorEngineControl` and `TransitionEngineControl` `BuildProfile`; `VibesPage`/`LivePage` override call sites. **Not read line by line:** XAML layouts and the Path/PixelBar/Washes/Choreography partial controls' internals |
| Tests | `ShowDirector` static references from tests (grep), golden harness, `ProfileSourceTests` structure |

## S.1 Newly verified findings

### S.1.1 Motion: lifecycle, state and profile switching **[V]**

**What persists across a Motion profile change, and what resets.**

| Motion state | On profile swap |
|---|---|
| `PixelBarRunner` | If the swap keeps `PixelBar.Animation`, a **shape change keeps the step count and the heat trail** and restarts only the cursors (`PixelBarRunner.Advance`: "restart the cursors but keep the step count and the heat") — a deliberate soft retune. If `Animation` becomes null, `Reset()` (clean restart later). While a path names bar zones, `Animation` is nulled and the runner **reset every tick** |
| `PathRunner` | Reset only when `PathChoreography` is null; a *different* path keeps `_step`, `_started`, the clock and (if node count is unchanged) the heat — the head position is therefore **not** restarted on a geometry change; if the count changes the heat array is reallocated (zeros) |
| `_washStep`, `_washClock` | **Never reset** by a profile swap, including when wash choreography disappears; residual timer accumulation carries into the next profile (`StepClock._seconds`) |
| Modulation | State **by rule index**, so rule *i* of the new profile inherits rule *i*'s phase; `Clear()` when the new profile has no rules. `Depth`, `Kind` and `CycleSeconds` changes take effect **that tick** (a level step of up to `Depth × half-band` when depth or kind changes) |
| Spider choreography | `Reset()` when the choreography is absent; present, `Prepare(s)` keeps the plan and re-clamps positions — a retuned machine keeps its execution |
| Spider lens animation | Per-scope `LensAnimState` (phase) persists; no reset when the animation disappears |
| Spider arms | **Held** during forced blends then eased over 0.4 s; **a profile swap with no forced blend does not freeze or ease them**, and an absent `SpiderMovement` **keeps the arm's last target** ("preserve it rather than resetting to zero") — so arms persist across profile swaps, and a swap *to* a different movement mode moves the arm at once |
| Everything | Applied **instantly** even while a Vibe handover is blending: new Motion runs against the old looks mid-blend |

**Consequence for gesture sequencing.** Existing runners are *already* retune-tolerant for the Pixel Bar (shared feature), partly tolerant for the path, and tolerant for modulation phase but **not** for modulation depth/kind or for appearing/disappearing features. A Conductor switching complete Motion profiles gets a free soft morph between two bar animations, and needs an explicit envelope only where a feature appears or disappears.

**Random streams.** Motion's stream is consumed by **(1)** `SpiderChoreographyMachine` directly (every `Regenerate`, `NextSegment`, family/density/roles draws), and **(2)** lazily, `new Random(_rng.Next())` the first time a stochastic bar order is needed. So which Motion draws happen depends on profile content, not just on seed — correcting the earlier description, which mentioned only (2). A Conductor must therefore have **its own appended stream** (confirmed), and Motion's stream must be left untouched.

**Ceiling and participation guarantees.** Every Motion writer first checks `intent.IsActive`; none sets `IsActive = true` except wash/path writes on fixtures already active; `Suppress` only darkens. Wash/path levels are `floor + factor × (composed − floor)` ≤ composed. Modulation clamps to `[min(Min,level), max(min(Max,Ceiling),level)]`. Pixel Bar and Spider lens paths write colours only. **Guarantee:** Motion cannot light a fixture Stage left off or exceed the Stage-composed level — **provided the Stage profile passed to `Evolve` is the one the look was planned from**. The modulation upper bound uses the *passed* profile's `Max`/`Ceiling`, so a mismatch (a wider passed profile) could raise a fixture above its look's ceiling. **[V]**

### S.1.2 Presence cannot be one formula **[V]**
The first review described presence as "a scalar multiplying heat". The code shows the three heat consumers mean different things at "no gesture":

| Site | "No gesture" state | Correct presence mapping |
|---|---|---|
| Pixel Bar `Compose(base, heat, colour, strength)` and path **bar** zones `Lerp(rest, wave, heat)` | the bar's Base | `heat' = presence × heat` |
| Path / wash-choreography **washes**: `WashLevel` = `floor + factor × (composed − floor)` | the **Stage-composed level** (factor 1) | `factor' = 1 − presence × (1 − factor)`; multiplying heat instead would sink the washes to Stage's **Min** at presence 0 — a visible level drop when a gesture is *absent* |
| Wash/path `Suppress` (factor 0 or `Dark`) | not suppressed | suppress only if `factor' ≤ 0` |
| Spider lens animation and choreography (`SpiderLensField.ToColors`: `Lerp(bg, src, heat)`) | Stage's own uniform lens colour (not the field background) | cross-fade the written lens colours with the colours that would have been written; heat multiplication shows the *background*, not the Home look |
| Intensity modulation | unmodulated level | scale `Depth` by presence (a Depth/kind step otherwise pops) |

So presence is **a cue plus four small, different applications**, three of which are one-liners (bar, washes/path, modulation) and one (Spiders) a colour cross-fade. This corrects the "one multiplication point" claim. Sunset #1/#2 need only the first three.

### S.1.3 Effects: ownership and the extraction **[V]**
- **Correction (2026-11-02, verified against source):** the laser claim in the next bullet is **wrong**. All 32 Vibes bind `EffectsProfiles.Standard`, including Laser Dimension (`StarboundVibes.cs`; asserted by `CatalogV1Tests.NoVibe_authorsBaselineLaser_andTheLaserDimensionProfileUsesVerifiedShapes`). `EffectsProfiles.LaserDimension` is picked by the operator from Live. **No Vibe authors a laser**, so "no Vibe authors an effect" stands. The rule that the Conductor has no Effects write path is unchanged. Original text kept below.
- **Ownership nuance (correction):** UV, haze, strobe and blackout are operator-driven (held targets/triggers). **Lasers are authored by the Effects profile**; the catalog binds `EffectsProfiles.LaserDimension` to one Vibe (Starbound) and `Standard` to the other 31, and LivePage also sets laser profiles through `ProfileOverrides.Effects`. So "no Vibe authors an effect" is true for UV/strobe/haze/blackout (the existing test) but **not for lasers**. The Conductor still has no write path to Effects (§6.2), which remains the right rule.
- **State:** `EffectsEngine` holds pending requests, expiries, held UV/atmosphere targets and fades, two laser playheads and an **unseeded** `Random` (`new Random()`); its output depends on `Now`, which is why lasers are excluded from the golden. `TrackBehavior` restarts a laser's playback whenever the authored behaviour **changes by value** — a Conductor that never changes `Effects` cannot restart it.
- **`ApplyEffects` extraction.** It reads only `_rig` and the `EffectsOutput`, writes only the returned intent and **adds to `_budgetExempt`** (strobe-white and UV-lit-dark washes); `_budgetExempt.Clear()` precedes it in `Tick`; blackout returns before any exempt addition. It touches no `EffectsEngine` state (that is in `Apply`, called earlier). A verbatim move to a static `EffectsComposer.Apply(intent, effects, rig, exempt, now)` preserves behaviour. **Gotchas:** (a) `PixelBarEffectsTests` calls **`ShowDirector.WithUv` directly (four sites)** — the extraction must keep a forwarding member or those calls change (a one-line test edit, permitted only when S1 is approved); (b) several tests cite `ShowDirector.ApplyEffects` in comments and are covered through `ShowServiceTests`, which will exercise the moved code unchanged; (c) the exempt-set contract must be preserved exactly.

### S.1.4 LookBlender extraction **[V]**
`BuildBlendedIntent` contains the pure blend loop plus three side effects: `_livePalette = palette`, `_motionEngine.Evolve(...)`, and `_sequence`/`ProducedAt`. `BlendStage`, `BlendPalette`, `BlendSegmentColors`, `ColorOf`, `SegmentsOf` are static or nearly. Extract the loop to `LookBlender.Blend(...)` returning `(fixtures, palette)`, leaving `Evolve` and the sequence in the director. **Safe and golden-gated.** Note `StageLook` carries a `StageComposition` and timestamp but **no profile reference** (`GenerateStage`), which matters for S.1.6.

### S.1.5 Resolution sites **[V]**
Seven in `ShowDirector` confirmed (`:77, 139, 145, 489, 494, 546, 549`), plus three override-versus-Vibe comparisons (`:263–264`, `GetVibeProfiles` `:282–288`). **An eighth lives in the UI:** `AuroraSessionService.Resolve` repeats `override ?? default` to compute "applied" profiles for Studio, Live and Vibes (`AppliedProfiles()`; "overrides survive vibe selection"). That UI resolution deliberately expresses **operator intent** (override ?? Vibe's bound), not what the Conductor is doing — a design point (S.2.4), and also a place a naïve `ProfileResolver` would not reach. `ProfileResolver` remains the right refactor, scoped to the director.

### S.1.6 Look generation is a full hold ahead — the real timing constraint **[V]**
`AdvanceColorLayer`/`AdvanceStageLayer` generate the *next* look **immediately on blend completion**, from the profile in force at that moment. A Color or Stage profile the Conductor supplies is therefore baked into a look that **appears one hold + blend later** (Color Sunset hold 18–28 s; Stage 45–90 s or 90–120 s). Motion applies **now**; Transition applies at the next timer reset. Composition changes cannot be simultaneous across engines without a forced blend (which is a *handover*, not an evolution). `TransitionEngine` exposes `IsTransitioning`/`BlendProgress` but **not time to the next blend** (its interval and accumulator are private).

### S.1.7 Motion limits tie to the look, and Stage profile swaps are only half-safe **[V]**
Beyond S.1.1: `Evolve` receives `_stageOverride ?? _vibe.Stage` — the profile for the *next* look, which differs from the **current** look's profile only transiently today (overrides force blends). With Conductor-chosen Stage profiles the gap would last a hold. `BlendStage` itself is safe for differing participation (appearing/disappearing fixtures fade). The mismatch matters for modulation limits, `WashLevel` floors and Opposing coordination. **Opposing is Stage-owned:** `IsOpposed` reads `StageFixtureRules.Coordination`, and `IntensityModulation` has **no phase-offset field**. So an antiphase breath **cannot be expressed by Motion alone**.

### S.1.8 Transition **[V]**
Profile instances can differ between cycles without reset (`BlendDuration` is captured at `BeginBlend`, the interval at `ResetTimer`). A Conductor-supplied profile that changes `StageCadence` presence flips `_linked` via `SyncLinkage`, which **settles both layers and forces a blend** — an invisible hazard. Compositions must share linkage.

### S.1.9 Studio **[V]**
- **Single-profile mental model.** Each tab loads `AppliedProfiles()` (override ?? Vibe's bound), edits a local record and pushes it as an override (`PushOverride`). Reset clears per tab (`OnEngineReset`) or all. TUNED copies `ProfileSource.Emit(applied.X)`.
- **Field-drop hazard.** `ColorEngineControl.BuildProfile()` and `TransitionEngineControl.BuildProfile()` construct `new ColorProfile`/`new TransitionProfile`; **any field they do not know is silently dropped on the first edit.** `MotionEngineControl.BuildProfile()` uses `_profile with {…}` (unknown fields survive but are invisible); `Name/DisplayName/Description` are blanked, which is how "Custom" is shown. Stage uses a stored record. **Implication:** do **not** add composition fields to `ColorProfile`, `TransitionProfile` or `MotionProfile`. A sequence stored on `MotionProfile` would survive a slider edit *hidden inside the override*, keep running, and be exported by TUNED as a nested blob — the opposite of "an override means I am driving".
- **Vibe-level emit.** `ProfileSource.Emit(VibeDefinition)` hard-codes the five bindings; a new `Character` would be **silently omitted** from export. Record emission is reflective with a **fatal** `NotSupportedException` for unhandled types, so a new record list needs one `AppendValue` case (`ProfileSourceTests` turns the omission into a build failure) — good safety, small cost.
- **Overrides outlive Vibe changes** (`AppliedProfiles` doc: "Overrides survive vibe selection"). A stale Motion override would silence any new Vibe's Conductor; the existing "Custom/TUNED/Reset" cues are the only signal.
- `ProfileOverrides` is a five-field record compared by `ProfileValues`; `HasAny` gates Reset. The P0 harness installs scenarios through it.

### S.1.10 ShowStatus **[V]**
Immutable, built per call; carries `Path` (`PathDiagnostics`) as the pattern for "what the engine actually did". Conductor diagnostics follow the same shape. `ShowService.RefreshStatus` rebuilds after every mutator — a new mutator (`hold`, `next`) fits.

## S.2 Validation of the earlier recommendations

### S.2.1 Is a separate Conductor still the right choice? — **Yes, confirmed**, with changes
Evidence that supports it: profiles are *arguments* at seven director sites; Motion, Color and Transition all tolerate a different profile instance between cycles; the Studio's override model needs "conductor yields to the operator" (cleanly done at one resolution point, awkwardly inside an engine); Motion's stream is not safely shareable (S.1.1); Motion is already overloaded; and the Spider machine proves the repo's own pattern for "plan from pools, execute, re-plan" is a separate state machine, not inline code. Nothing found argues for a lifecycle rewrite of `ShowDirector`.

### S.2.2 Can it select complete compositions across Color, Stage, Motion and Transition? — **Yes in the model; not simultaneously in effect**
The data model should hold all four from the outset (S.4). Activation timing differs by engine (S.1.6): Motion immediate; Transition at the next timer reset; Color/Stage one hold + blend later, and Stage profile changes carry the limits hazard (S.1.7). The Conductor must treat a composition as having a **plan time** (profiles chosen) and per-engine **activation times**, and observe the layer events rather than assume simultaneity. Antiphase (Stage Opposing) and any hue-range or harmony change are exactly the cases that need Color/Stage slots, so *supporting only Motion in the model would bake in a limitation the Sunset #1 prototype already hits.*

### S.2.3 State and lifecycle the Conductor owns
Its own: current/previous compositions and history, dwell/rest clocks (time-scale aware), a seeded stream, a `MusicalClock` instance for phrase boundaries (an exact duplicate of Motion's logic fed the same audio; cheap and deterministic), the presence cue, pending Color/Stage/Transition choices awaiting activation, hold/suspend flags, and a diagnostics snapshot. It owns **no** engine state, intents, palette or fixture data.

### S.2.4 Hidden dependencies that complicate profile switching (all new)
1. Look-generation lead (S.1.6). 2. Motion limits must match the look (S.1.7). 3. Linkage must be shared (S.1.8). 4. Modulation depth/kind steps (S.1.1). 5. Spider arms persist and don't ease on a plain swap (S.1.1) — irrelevant to Sunset, relevant to any Spider composition. 6. `_washClock` residual accumulation on swap. 7. Overrides outlive Vibe changes (S.1.9). 8. Motion applied instantly mid-handover. 9. UI's own resolution site (S.1.5). 10. Color/Transition editors drop unknown fields (S.1.9).

### S.2.5 Random streams
Conductor: **one appended sixth stream**, draws only at boundaries. Motion/Color/Stage/Transition streams untouched. Confirmed. Note that because Motion's own draw pattern depends on profile content, a Character-bearing Vibe will differ from the same Vibe without one in Motion draw history — irrelevant (null ⇒ no conductor) and still deterministic per seed.

### S.2.6 Do the existing runners support gesture sequencing? — **Mostly, with explicit exceptions**
Safe: Pixel Bar-to-Pixel Bar retune (trail kept); modulation phase continuity; path restart-on-removal; choreography reset on removal. Needs envelope: feature appears/disappears (bar animation, path, wash choreography, lens animation); modulation depth/kind; path geometry change (head not restarted). Needs care: Spider arms. Not an issue: determinism.

### S.2.7 Is presence sufficient? — **Sufficient for Sunset #1/#2; not a universal transition**
For bar, path, wash choreography and modulation presence works with the site-specific mappings (S.1.2). For Spiders it is a colour cross-fade, and arm movement needs the existing freeze/release or a ramp. For Color/Stage/Transition changes it is irrelevant — their existing look blends are the transition. **No additional transition mechanism is required for Sunset;** a Spider composition would need the arm handling and is deferred.

### S.2.8 Reusable pattern primitives
Confirmed modest: progression index (Forward/Reverse/PingPong appears in ≥5 files plus Spider `AdvanceLensPhase` and `TriangleWalk`), trail/decay (bar, path), and `SpiderLensField` (heat + source → colours) as a *template* for a shared "heat field" — the bar's `Compose` and the lens `ToColors` are the same `Lerp(background, source, heat)` expression. Nothing requires extraction for the roadmap; presence implemented at those two lerps reuses the shape. No graph.

### S.2.9 Studio fit of Character/Composition
A `Character` on the **Vibe** (catalog data) fits; a sequence **on a profile** does not (S.1.9). Compositions reference catalog profiles **by name** (as `Emit(VibeDefinition)` already does with `CatalogReference`), so authoring stays "tune a profile in Studio, TUNED → paste into the catalog, reference it". Overrides, Custom and Reset keep their meaning if the rule is: **any override of Color, Stage, Motion or Transition suspends the whole Conductor** (revised from per-engine silencing, which can leave an incoherent mix — e.g. a Conductor Motion path against an operator Stage that drops WL); an **Effects** override never suspends it. Reset resumes it at Rest.

## S.3 Corrections to earlier conclusions

| # | Earlier statement | Correction | Impact |
|---|---|---|---|
| 1 | Presence is a scalar multiplying heat at two sites | Different semantics at each consumer; washes would sink to Stage Min (S.1.2) | S3 scope: a cue + per-site mapping + Spiders deferred |
| 2 | Luminance correction belongs at the Color/Stage merge point (`BuildBlendedIntent`) | **Wrong.** Motion overwrites wash `Color` (wash choreography, path) and builds bar/lens colours from the palette *after* the merge; a merge-point correction sees only Stage-rolled colours | Re-evaluate in S.4.6 |
| 3 | Motion's stream is touched lazily by the bar only | The Spider machine draws from it directly too | Conclusion (own stream) unchanged, rationale stronger |
| 4 | "Effects are operator-owned; no Vibe authors an effect" | ~~True for UV/strobe/haze/blackout; one Vibe authors lasers~~ **Retracted 2026-11-02:** no Vibe binds a laser profile (all bind `Standard`); see S.1.3 | Conductor rule unchanged |
| 5 | Sunset #1 compositions may differ in "antiphase" using Motion only | Antiphase is Stage-owned (`Opposing`); Motion has no phase offset (S.1.7) | Sunset #1 redesigned (S.6) |
| 6 | Seven resolution sites | Seven in the director confirmed; an eighth in the UI service | Resolver scope clarified |
| 7 | `EffectsComposer` extraction is "mechanical" | True, but four tests call `ShowDirector.WithUv`; a forwarding member or test edit is needed | S1 note |
| 8 | Color/Stage hints could be added later "at the seams" cheaply | Seams are right but look generation is a hold ahead, Stage limits tie to the look, linkage must match (S.1.6–8) | Model includes all four; v1 executes Motion (+ optionally Transition) |
| 9 | Per-engine silencing by overrides | Whole-Conductor suspension on any of the four (S.2.9) | Studio rule |
| 10 | Conductor activation for experiments "bound to no Vibe/slot" left unspecified | Needs a path: `ProfileOverrides.Character` (reuses Studio/override/Reset) or a hidden Vibe | Decision D3 below |
| 11 | "Studio read-only status in v1" is enough | Observation needs **Hold** and **Next composition** to be usable in rig sessions, mirroring `Next` look | Minimal UI (S.5) |

Verified unchanged: the golden net hashes every fixture including the bar; the null-guard argument; extraction safety of `LookBlender`/`EffectsComposer`; Stage/Color/Transition engines unchanged; Effects isolation; Room Budget as late safety net.

## S.4 Architectural implications

### S.4.1 The composition model (all four engines from the outset) **[P]**
```
VibeDefinition   (unchanged five bindings)  + Character? (null for all 32)
Character        Identity (text), Home : Composition, Compositions : IReadOnlyList<Composition>
Composition      Name
                 Color?      : ColorProfile     (catalog reference; null = Home's)
                 Stage?      : StageProfile     (null = Home's; must share Home's fixture keys & ceilings)
                 Motion?     : MotionProfile
                 Transition? : TransitionProfile (must share Home's linkage)
                 Dwell, Weight, Follows, Entry/Exit
          (no Effects member — absent by type)
```
Validation (a load-time/test-time check, not a runtime rule engine): Stage variants share fixture keys and per-fixture `Ceiling`/`Max` ≤ Home's; Transition variants share linkage; every referenced profile is a catalog profile.
**v1 executes Motion** (and Transition if cheap); Color/Stage activation is implemented in the model and the resolver but unused until a Sunset #1 composition needs antiphase or a hue/harmony change — the first genuinely multi-engine case.

### S.4.2 Activation semantics **[P]**
| Engine | Resolved by | Takes effect | Conductor behaviour |
|---|---|---|---|
| Motion | per tick | now | enter via presence |
| Transition | per tick (profile arg) | next timer reset | avoid linkage change |
| Color | `GenerateColor` | next look (~hold + blend) | choose at generation; record "pending" |
| Stage | `GenerateStage` | next look | same; limits profile = the **current look's** |

### S.4.3 Stage-limits fix for Motion (if/when Stage compositions run) **[P]**
Make `StageLook` retain its profile and pass Motion the profile of the **current look**; mid-blend use the pointwise stricter of the two (min of `Max`, `Ceiling`; max of `Min`). Guarantee tests: for every tick of a random composition sequence, no fixture dimmer exceeds the ceiling of either look. Not needed for Motion-only v1 because Home's Stage is fixed.

### S.4.4 Observation hooks the director gives the Conductor **[P]**
`ConductorInputs`: time-scaled dt; `colorBlending`, `stageBlending`, progress; "look generated"/"look became current" notifications per layer (the director already has the branch points in `AdvanceColorLayer`/`AdvanceStageLayer`); a Conductor-owned `MusicalClock`. Optional small addition: `TransitionEngine.SecondsToNextBlend` for planning entry. No access to intents, palette or the rig.

### S.4.5 Presence placement **[P]**
A `MotionCue` argument to `Evolve` (presence, plus later a composition-change flag), applied per S.1.2. Nothing is stored in profiles.

### S.4.6 Luminance: two candidate locations, decided by S0 **[P]**
> **S2 result (2026-11-02):** investigated in `Aurora-Luminance-Coordination-Study.md`. No production correction is justified yet; the post-Motion option below is not recommended, and a palette-level balance remains an opt-in fallback after room measurement.
| | Palette-level (Color) | Post-Motion level pass |
|---|---|---|
| Where | `ColorEngine.BuildPalette`: choose V per hue to hold a luminance target | After `Evolve`, before Effects: scale `Dimmer` by `min(1, Lref/Luma(colour))` |
| Reaches all consumers (Stage rolls, bar gradient, path, wash choreography, Spiders) | **Yes** | Washes yes; bar/Spiders via **mean zone luma on the one master dimmer** (approximate) |
| Respects Stage ceilings | n/a (palette only) | Down-only ⇒ yes |
| Hazard | Shrinking RGB changes which Lime/Amber emitters fire on the real wash (Stage's own comment) **[R]**; blue cannot be raised, so the target is the dimmest hue's luminance (global dimming) | Imperfect on multi-colour bar; interacts with Room Budget |
| Profile impact | New `ColorProfile` field ⇒ **dropped by `ColorEngineControl.BuildProfile()`** unless that is fixed | New `StageProfile` field (Stage control keeps its record) |
| Opt-in/golden-safe | Yes | Yes |
Neither is obviously right; the **merge point is wrong**. S2 becomes a study with these two candidates and a "do nothing" arm.

### S.4.7 Stage ceilings and participation — guarantees to add as tests **[P]**
(1) For any Conductor sequence, no fixture outside Home's Stage is ever active. (2) No fixture's final dimmer exceeds its Stage ceiling (current and previous look). (3) Presence ramps never raise a level. (4) No Effects field differs from a Character-less run.

## S.5 Studio: minimum changes **[P]**
1. **Conductor strip** (Studio, all tabs; optionally Live): composition name, time left, next likely, Auto/Held/Suspended-by-override — from `ShowStatus.Conductor`.
2. **Hold** toggle and **Next composition** — two `IShowService` mutators mirroring `ForceNextLook`; required to observe or A/B compositions in the room.
3. **Activation of experimental Characters**: add `ProfileOverrides.Character` (extends `HasAny`, `ProfileValues` equality, session, Reset) with a small picker in the strip — the one path that needs no catalog slot and no hidden Vibe. The override of Character does **not** suspend the Conductor.
4. **Export**: `Emit(VibeDefinition)` includes `Character`; one `AppendValue` case for the composition list.
No profile editor changes (that is the point of keeping fields off profiles). No sequence editor.

## S.6 Revised prototype

**Sunset #1 (WL/WR)** — cannot use antiphase from Motion alone. Use: **Home** (`t-slow` incommensurate 17/23 s), **Unison swell** (two rules, same cycle, same phase — Motion-only), **Lead–follow** (one wall breathes while the other holds). *Antiphase* and *harmony/hue-range* variants are explicit Stage/Color compositions: they are the **first multi-engine test**, run after the Motion-only slice, which makes Sunset #1 the right vehicle for exercising S.4.1–S.4.3.
**Sunset #2** — unchanged in design (Field/Tide/Gather/Answer/Breath), Motion-only; `Floor` background; presence per S.1.2.

## S.7 Remaining risks

| Risk | Note |
|---|---|
| Not read: laser content rendering (EffectsEngine tail), XAML and the Path/PixelBar/Washes/Choreography Studio partials | Not on the critical path; confirm during S1/S4 |
| Presence on washes interacts with `Suppress` thresholds and modulation floors | Per-site tests |
| `ProfileOverrides.Character` widens the override record used by Studio, Live, Vibes and the P0 harness | Default null; touch points listed |
| Look-lag makes Color/Stage compositions feel disconnected from Motion | Accept; stagger; or force blend only on explicit "Next composition" |
| Hold/Next add `IShowService` surface | Two mutators, same pattern as existing ones |
| A Character-less Vibe must run no Conductor code | Covered by goldens and a negative test |
| Real-world luminance behaviour of both candidates | S0/S2 |

## S.8 Final recommended architecture — **confirmed, with revisions**

**Separate `Conductor` + `ProfileResolver` and two extractions (`EffectsComposer`, `LookBlender`) + existing engines unchanged**, with these revisions to the first review:

1. **Composition model spans Color, Stage, Motion and Transition from the outset** (never Effects); v1 *executes* Motion. 
2. **`Character` lives on the Vibe**, not on any profile (Studio field-drop and TUNED-export hazards), delivered for experiments through `ProfileOverrides.Character`.
3. **Whole-Conductor suspension** when any of the four overrides is active; Effects overrides don't suspend.
4. **Presence = a `MotionCue` plus per-site mappings** (bar, washes/path, modulation; Spiders deferred).
5. **Luminance**: a two-candidate study (palette-level vs post-Motion pass); **not** the merge point.
6. **Conductor-owned `MusicalClock`, stream and time-scaled clock**; observes layer events; no access to intents or the rig.
7. **Minimum Studio**: status strip, Hold, Next composition, Character picker; export support.
8. **Guarantee tests** (S.4.7) as a first-class deliverable.

This is neither the smallest change nor a rewrite: the evidence says the coordinator stays a coordinator, the decision-maker is a small separate class, and the engines are untouched except for one cue.

## S.9 Changes to the S0–S7 roadmap

| Milestone | Change |
|---|---|
| **S0** Rig baseline | Unchanged; add: look at **luminance** with both candidate corrections simulated in the harness, and record Spider/arm behaviour only if a Spider composition is proposed |
| **S1** Extraction | Add `ProfileResolver` scope note (director only); `EffectsComposer` must keep a `ShowDirector.WithUv` forwarder (or update four test call sites in the same change); `LookBlender` extracts the loop only; add the **Motion-switch audit tests** (a matrix of feature-pair swaps asserting no snap beyond a stated bound) as the S1 safety net for what follows |
| **S2** Luminance | Re-scoped to the S.4.6 two-candidate study; merge-point option removed; palette-level option additionally requires fixing `ColorEngineControl.BuildProfile` field-dropping |
| **S3** Presence | Re-scoped to `MotionCue` + per-site mappings; Spiders explicitly out; tests for the washes-sink-to-Min failure mode |
| **S4** Conductor v1 | Adds: four-engine composition record + load-time validation, `StageLook` retaining its profile (can be deferred until a Stage composition runs), observation hooks, whole-suspension rule, `ProfileOverrides.Character`, Hold/Next mutators, status strip, export; guarantee tests S.4.7; negative test (no Conductor code for Character-less Vibes). Split into **S4a** (core + status + hold/next) and **S4b** (`ProfileOverrides.Character` + picker + export) if size warrants |
| **S5** Prototype | Sunset #2 Motion-only; Sunset #1 as S.6 (Motion-only variants first, then the first Stage/Color composition) |
| **S6** Gate | Unchanged; the Sunset #1 antiphase/hue-range result is the specific evidence for or against enabling Color/Stage compositions in the Conductor |
| **S7** Clean-ups | Unchanged; add "Color/Transition editors preserve unknown fields" as a hygiene item (not required while fields stay off profiles) |

Dependencies: S0 ∥ S1 → (S2 ∥ S3) → S4 → S5 → S6.

## S.10 Decisions requiring your approval (revised list)

1. **Confirm** the separate Conductor + ProfileResolver + two extractions, with the revisions in S.8.
2. **Composition model spans four engines from the outset** (never Effects); v1 executes Motion only.
3. **Experimental activation** via `ProfileOverrides.Character` (recommended) **or** a hidden experimental Vibe.
4. **Whole-Conductor suspension** on any Color/Stage/Motion/Transition override.
5. **Minimum Studio**: status strip, Hold, Next composition, Character picker.
6. **Luminance**: run the two-candidate study; do not build at the merge point.
7. **Sunset #1** as redesigned (Motion-only variants first; antiphase/hue-range as the first multi-engine composition).
8. **Time semantics**: Conductor follows the time-scaled delta.
9. **S1 test-edit allowance**: if a `WithUv` forwarder is undesirable, permit the four call-site edits in `PixelBarEffectsTests` as part of the extraction.

---

# S1 Completion — ShowDirector Structural Refactoring (2026-11-02)

**Status:** Done. Behaviour-preserving: no golden was re-pinned, no Vibe, profile, Rig or DMX mapping changed. Baseline `4d763b2`. The sections above are untouched historical findings; this section records what S1 actually did.

## S1.1 New class responsibilities

| Class | Responsibility | Owns state? |
|---|---|---|
| `ProfileResolver` | The active `VibeDefinition` and the current `ProfileOverrides`; answers "which profile is in force" for Color, Stage, Motion, Transition and Effects as `override ?? Vibe`, plus `VibeBound` (the Vibe's own, ignoring overrides) | Yes — the Vibe and the overrides, moved from `ShowDirector` |
| `EffectsComposer` (static) | `Apply(intent, effects, rig, budgetExempt, now)`: lasers, Atmosphere, UV, Strobe, Blackout over the composed frame; `WithUv`; the laser-slot rule | No. Mutates only the caller's `budgetExempt` set |
| `LookBlender` (static) | `Blend(rig, colorFrom/To, tc, stageFrom/To, ts, lockstep)` → base fixture intents + blended palette; `BlendStage`, `BlendSegmentColors`, `BlendPalette`, `ColorOf`, `SegmentsOf` | No |

## S1.2 Changes to ShowDirector (830 → 522 lines)
- `_vibe` and the five `*Override` fields are replaced by one `ProfileResolver`. The seven resolution sites (`ActiveTransition`, effects, budget, `GenerateColor`, `GenerateStage`, Motion profile, Motion's Stage limits) and the two comparison sites in `ClearProfileOverrides` / `GetVibeProfiles` now read from it. `SetProfileOverrides` still computes `colorChanged` / `stageChanged` against the *old* overrides before storing the new ones.
- `BuildBlendedIntent` reads the two layers' clocks, calls `LookBlender.Blend`, then sets `_livePalette`, runs `_motionEngine.Evolve`, and stamps `Sequence` / `ProducedAt` — all unchanged and still in the director. `_livePalette` is now assigned after the loop rather than before; the loop never reads it.
- `Tick` still clears `_budgetExempt` immediately before `EffectsComposer.Apply`, and the room budget is still applied last.
- Still in the director: forced-blend and linkage logic (`SettleBlends`, `BeginForcedBlend`, `ForceLayers`, `SyncLinkage`, `RestartClocks`), layer advance, Spider-hold release, status, and the setters. Moved bodies are line-for-line the originals (`_rig` → `rig`, `_budgetExempt` → `budgetExempt`).

## S1.3 Tests
- `ProfileResolverTests` (4): reference identity with no overrides; per-engine override wins and keeps identity; clear restores and overrides survive a Vibe change; `VibeBound` ignores overrides.
- `MotionSwitchTests` (19): characterise the instant a Motion profile is replaced, driving `MotionEngine` directly with a constant Stage frame and no audio. Results below.
- `PixelBarEffectsTests`: the four `ShowDirector.WithUv` call sites now call `EffectsComposer.WithUv` (no forwarder left behind); four test-file comments citing `ShowDirector.ApplyEffects` now cite `EffectsComposer.Apply`.
- Effects behaviour, goldens, catalog and draft integrity are covered by the existing suite, which ran unchanged after each of the three steps.

## S1.4 Motion-switch findings (current behaviour, not endorsed)
"Step" = largest one-frame (25 ms) change; baseline = largest in the preceding second.
- **Pixel Bar:** animation → animation is no worse than its own stepping. Animation → none and none → animation change the output shape in one frame (the zones' colours vanish or appear; no cross-fade). Animation → base-only steps a full channel.
- **Path:** gesture → gesture leaves the washes alone but steps the bar by 1.0 against a baseline of ~0.03; forward → ping-pong also steps wash colour 0.5 and wash level 0.125. Enabling a path snaps wash colour 0.5 and brings the bar in at once; **disabling it returns the Dark-suppressed washes to their full composed level (0.6) in one frame** — the known hard cut.
- **Wash choreography:** switching, removing and adding all step the wash level by the full composed level (0.6), as abrupt as the choreography's own steps.
- **Modulation:** depth change pops the level by the depth difference (0.075 here); adding or removing a modulation pops 0.25 with no ramp.
- **Spiders:** choreography ↔ none changes the lens shape at once, arms hold; choreography → movement steps lens colour 1.0 and tilt 0.28; movement → other movement steps tilt 0.30 (baseline 0.01) and lens 1.0; none → movement starts with a tilt step of 0.10. (A Vibe or phase change does not use this path: those force a blend and `FreezeSpiderMotion` holds the arms. An operator *override* of Motion does.)

These are the baseline S3 `MotionCue` must either improve on deliberately or leave unchanged; each assertion is meant to be edited with the reason when it changes.

## S1.5 Deviations from the proposed architecture
- `ProfileResolver` takes the *inputs* (Vibe, overrides) rather than being a stateless function over them, so the director no longer holds either. Scope stays director-only; `AuroraSessionService.Resolve` is unchanged and intentionally separate.
- `EffectsComposer` and `LookBlender` are **static** classes taking their inputs explicitly. No `WithUv` forwarder was kept.
- `LookBlender` returns the palette so the director can keep `_livePalette`; the Review proposed `(fixtures, palette)`, which this is.
- No `StageLook` profile reference, observation hooks or `MusicalClock` — those are S4.

## S1.6 Remaining risks for S2 / S3 / S4
- **S3:** the table above shows five different switch behaviours; presence must be applied per consumer (S.1.2), and the Spider lens/tilt paths have no continuity at all today.
- **S3:** the characterisation uses a constant Stage frame and no audio; beat-timed switches and a Motion override *during* a forced blend are not covered.
- **S2/S4:** luminance still has no home — Motion overwrites wash `Color` after the merge point, so `LookBlender` is not where it can go (S.3 row 2 stands).
- **S4:** the director still resolves profiles every tick and compares overrides by value in two places; a Conductor-supplied profile will need a deliberate extra input to `ProfileResolver`, not a rewrite of the seven sites.
- Doc references to `ShowDirector.ApplyEffects` in `ShowServiceTests` / `LivePage` comments and in historical sections of this document are left as written.

---

# S3 Completion — MotionCue (2026-11-02)

**Status:** Implemented. Baseline `dd18266`. With the default cue (the only value anything supplies today) output is byte-identical: all 32 Vibe goldens, the M1 synthetic path golden and the 19 S1 `MotionSwitchTests` pass unchanged; no golden was re-pinned. No Conductor, Character, profile field, Studio, Spider, Rig or DMX change. Contract and per-consumer semantics: `Specs/Show/03-Engines.md`, "Motion presence".

## S3.1 What exists
- `MotionCue` (`Aurora.Show/Engines/MotionCue.cs`): `readonly record struct`, one clamped `Presence` (NaN → full), `default` = full, no timing or randomness. A flag keeps the all-zero default meaning "full".
- `MotionEngine.Evolve(..., stage = null, MotionCue cue = default)`; `ShowDirector` passes `MotionCue.Full`. The cue is a value type: no per-tick allocation.
- Applied per consumer (S.1.2 realised): Pixel Bar animation strength × presence; path washes via `1 − p(1 − heat)` and colour lerp, path bar zones lerped from their neutral (the Base, or Stage's solid colour); wash choreography via `1 − p(1 − factor)`; modulation depth × presence (suppression fades its dark phase). Spiders ignore the cue.
- Gestures keep running at any presence: no clock reset, no extra random draw (tested with a shared `Random`).

## S3.2 Tests (+46)
`MotionCueTests` (36): contract (default, clamping, NaN, monotone neutral factor); full-cue byte-identity over nine profiles spanning every gesture kind; varying cue leaves Spiders and random consumption untouched; seeded determinism; Pixel Bar zero/intermediate/state; path zero (Stage level, not Min, no Dark cut, bar at its base), monotone fade, no activation of Stage-dark fixtures, phase survives a hidden period; wash choreography zero/monotone/ceiling (with a non-vacuity check); modulation depth, phase continuity and suppression. `MotionCueTransitionTests` (10): seven externally ramped transitions plus documented limitations.

## S3.3 Continuity result
For every case tested — animation ↔ base, path ↔ base, wash choreography → steady Stage, modulation → unmodulated, and path → a different path — the step at the swap falls from 0.19–1.00 (no cue) to 0.000 (exit to neutral, swap, entry from neutral). The tails of the fades are gradual (≤ 0.007 per frame).

## S3.4 Deviations and limitations
- **Presence does not smooth a visible gesture's own motion.** A path's role-colour steps (up to 0.49 on a wash) and a beat-driven path's hops (0.98) occur at any presence short of low; only the entry and exit are smoothed. Pinned by a limitation test; the S.1.2 prediction that presence is "a cue plus four small applications" held, but "smooth" applies to appearing and disappearing, not to the gesture.
- **Dark-background cuts** are removed when presence < 1 (no suppression below full presence) and at the swap, but a Dark path at *full* presence still cuts as before; the S1 characterisation of that is unchanged.
- **Path-owned bar.** While a path names bar zones the bar's own animation stays suppressed (one writer per zone), so fading the path out reveals the Base, not the animation.
- `PathDiagnostics` still reports the wave itself rather than the faded output.
- Suppression-kind modulation is not a depth: below full presence its dark phase becomes `Dimmer × (1 − p)`; only full presence switches off.
- Spiders (lens cross-fade, arm ease) remain uncovered and are as abrupt as S1 recorded.

## S3.5 Remaining risks for S4
- Nothing ramps presence: the Conductor must own timing and the swap-while-invisible sequence, and must hold the outgoing profile until presence reaches 0 (a profile change resets absent runners).
- Non-gesture differences between two profiles (Pixel Bar Base, Spider scenes) still change at the swap.
- Presence is applied after Stage and Color, so a Conductor ramp that coincides with a forced blend composes with the blend, not through it; untested.

---

# S4a Completion — Conductor Core (2026-11-02)

**Status:** Implemented, Motion-first. Baseline `407b0aa`. Every catalogue Vibe has `Character = null` and runs byte-identically: all 32 goldens, the M1 synthetic path golden, the S1 `MotionSwitchTests`, the S3 `MotionCueTests`/`MotionCueTransitionTests` and the P0 determinism hash pass unchanged. No Studio, catalogue, Rig, DMX, Spider or luminance change. Full description: `Specs/Show/01-Architecture.md`, "Conductor".

## S4a.1 What exists
- **Model** (`Aurora.Show/Models/Character.cs`): `Character`, `Composition`, `DwellRange`, `ConductorPreferences`, `MusicAlignment`; `VibeDefinition.Character?`. No Effects member, by type (a test reflects over the types).
- **`CharacterValidator`**: activation-time checks listed in the spec (ids, dwell, weights, entry/exit, successors, reachability and no deadlock, Stage participation and ceilings against Home, Transition linkage, preference ranges).
- **`Conductor`** (`Aurora.Show/Conductor/`): Develop/Exit/Rest/Enter lifecycle, selection (permitted successors, no immediate repeat, forced Home return, Home boost, recency penalty), own seeded stream (three draws per selection, one at start, none per tick), own `MusicalClock`, optional bar/four-bar alignment with a grace timer, Hold/Next/Suspend/Resume, read-only `ConductorDiagnostics`.
- **Integration**: `ProfileResolver` precedence override → Conductor → Vibe for all four creative engines (Effects have no Conductor term); `ShowDirector` activates/validates on Vibe and Phase changes, advances the Conductor on `delta × timeScale`, publishes its selection and `MotionCue`, suspends it on any Color/Stage/Motion/Transition override, isolates its faults; `ShowStatus.Conductor`; `IShowService.HoldComposition/NextComposition`.

## S4a.2 Design decisions taken
- **Planned vs active.** Compositions are resolved on all four engines (`ConductorPlanSummary`) but `Conductor.Executed = Motion`; the Conductor's `ConductorSelection` carries only executed engines, so the resolver falls through to the Vibe for the rest. A test shows a Character with Color, Stage and Transition variants leaves the show identical to the plain Vibe while its plan visits them.
- **Swap sequence.** Exit completes → one frame of the outgoing profile at presence 0 → swap → Rest → Enter. Pinned by a test over 20,000 ticks: every profile change is flanked by presence 0 on both sides.
- **Selection happens at the start of Exit**, so the pending composition is visible in diagnostics throughout the fade and the rest.
- **Next bypasses Hold; Hold persists; Next is ignored mid-transition and while suspended.** Hold during a transition lets it finish.
- **Resume after an override** restarts at Home, resting at presence 0, so the swap from the operator's profile to Home's happens while no gesture is visible. A Vibe change builds a fresh Conductor at Home, fully present (the forced blend already covers it).
- **Streams.** The Conductor's stream is `seed·31 + 1,000,003 + n`, disjoint from the engines' (0–4); none is created for a Vibe without a Character, so no existing stream or draw changes.
- **Fault policy.** A deliberate, narrow catch around Conductor calls in the director; the fault is recorded in `ShowStatus.Conductor` and the debug output, drops the Vibe to its own profiles at full presence, and persists until the next Vibe/Phase change. It does not wrap engine code.
- `ShowDirector.SetVibeDefinition` (internal) activates any `VibeDefinition`; it is how tests — and later a Studio Character picker — run a Character. `ShowDirector.ConductorFactory` is an internal seam used by the fault tests only.

## S4a.3 Tests (+ 56 Conductor tests; the rest of the suite unchanged)
Validation (every rule, plus fail-safe activation); determinism (sequence, draw counting, end-to-end, no stream interference); selection (permitted successors, no repeat, Home return, recency, dwell variety); lifecycle and presence (order, monotone ramps, swap at zero presence, zero-length phases); Hold/Next; time scale (pause, scaling) and music alignment (grace fallback without audio, bar boundary with a 120 BPM lock); Vibe and Phase resets; precedence and suspension for each of the four overrides; Effects override does not suspend; clearing resumes from Home; Motion-only execution (ten simulated minutes: nothing activated beyond the plain Vibe's Stage, Stage ceilings kept, Effects, UV and strobe untouched); fault isolation (throw mid-run, throw at construction, recovery on a new Vibe).

## S4a.4 Known limitations
- **Motion only.** Color, Stage and Transition compositions are modelled, validated and planned but never applied; each needs its own activation timing (S.4.2) and the `StageLook`-keeps-its-profile change (S.4.3) before Stage compositions can run.
- **Spiders are not covered by presence**, so a composition that changes only a Spider gesture still swaps abruptly at presence 0.
- **Non-gesture differences** between compositions (a Pixel Bar Base, Spider scenes) change at the swap (S3.4).
- **No catalogue Vibe has a Character.** Nothing but tests exercises the Conductor in a running app; there is no Studio control (S4b) and no way for an operator to enable it.
- **Alignment is bar-count based**, not section detection; without a beat lock it degrades to a grace timer.
- **Paused time and Motion.** Paused, Motion's runners keep unscaled time while the gesture's visibility is frozen. At time scales above 1 the lifecycle accelerates but gestures do not.
- A fault disables the Conductor until the next Vibe/Phase change; there is no automatic retry.
- Untested: Conductor ramps coinciding with a forced Color/Stage blend (S3.5), and mid-composition behaviour under live beat-lock loss.

## S4a.5 For S4b and S5
- **S4b (Studio):** status strip from `ShowStatus.Conductor`; Hold/Next via `IShowService`; a Character picker through `SetVibeDefinition`; an override indicator when suspended; `ColorEngineControl.BuildProfile()` must stop dropping unknown fields before any profile gains a field.
- **S5:** author Characters and prototype Vibes (Sunset #2 Motion-only first); decide which compositions need Color/Stage execution and enable engines one at a time.

---

# S4b Completion — Conductor in Studio (2026-11-02)

**Status:** Implemented. Baseline `b294cf6`. No new creative behaviour: the Conductor, its lifecycle and its override rules are S4a's, unchanged. All 32 Vibe goldens, the M1 synthetic path golden, the S1 `MotionSwitchTests`, S3 `MotionCue*Tests`, S4a `ConductorTests`/`ConductorIntegrationTests` and the P0 determinism hash pass untouched; nothing was re-pinned. No catalogue Vibe, Rig, DMX, Spider or luminance change. Operator-facing description: `Specs/UI/05-Pages.md`, "Conductor strip".

## S4b.1 The activation mechanism: `ProfileOverrides.Character`
The preferred design was checked against the listed interactions before it was built. It held, with three small, local consequences, none of which needed an alternative:
- **`HasAny`** keeps meaning "an engine profile is overridden"; a Character alone is not a tuning. `ProfileOverrides.Character` is deliberately outside it.
- **TUNED indicators** (`SessionControl`, `AuroraCrown`) tested `CurrentProfileOverrides is not null`, which a Character-only selection would have lit; both now test `AuroraSessionService.HasTuning`.
- **Reset** (`ClearProfileOverrides`) would have ended the experiment and, with it, "Reset restores autonomous behaviour". It now clears the five engine overrides and **keeps the Character** — at the Show (`ProfileResolver.ClearOverrides`), in the session, and in `IShowService`'s documented contract. The Character is removed only by selecting "none" (`SetProfileOverrides` with it null).
- Unaffected, as checked: `ProfileValues` comparisons (Color/Stage only), `AuroraSessionService.Resolve`/`AppliedProfiles` (the five engines; they ignore the Character), per-engine reset (`with { X = null }` preserves it), Vibe and Phase changes (overrides survive them; the Conductor is rebuilt at Home and revalidated against the new Vibe), and `LivePage`'s Effects override (`with`).

`ShowDirector.SetProfileOverrides` rebuilds the Conductor only when the Character reference changes (re-sending the same selection does not restart it); every other override change only decides suspension. `ProfileResolver.Character` is `Overrides.Character ?? Vibe.Character`. A Character override never suspends. `SetVibeDefinition` stays internal — the UI uses the override, validated by `CharacterValidator` like any other.

## S4b.2 What was added
- **Show:** `ProfileOverrides.Character`; `ExperimentalCharacters` (internal registry, not the Vibe catalogue) with one **diagnostic** entry, *Conductor Demo* (a path wave, a pulsation and a Pixel Bar sparkle over Home, Motion only — a fixture to exercise the Conductor, not a creative prototype); `IShowService.GetExperimentalCharacters()`; `ConductorDiagnostics.Character` (the name, also on Invalid and Faulted); `ProfileSource.Emit(Character)` and a Character binding in `Emit(VibeDefinition)`.
- **Export:** reflection-driven like the profile emitters, so a field added later cannot be dropped silently (an unhandled type throws). Compositions' Color/Stage/Motion/Transition are catalogue references (a tuned, uncatalogued profile becomes a deliberate `TODO` placeholder, as for Vibes); `Name` and composition `Id`s are carried (successors refer to them); dwell, weight, successors, entry/exit and preferences are literals. There is no Effects member to emit. A Vibe that has a Character no longer loses it on export: it emits a registered reference or an uncompilable placeholder.
- **UI:** `ConductorStrip` (Studio, between the engine panel and the footer), `ConductorPanelModel` (the pure status → display mapping), session methods `SetExperimentalCharacter`, `ClearCreativeOverrides`, `HasTuning`, `ExperimentalCharacter`. Wired to the preview timer Studio already runs and `OverridesChanged`; it repaints only when the derived state changes; no timer, clock or state machine of its own.

## S4b.3 Tests (+ 19 Show, + 19 UI)
Show (`CharacterOverrideTests`): selection starts a Conductor without touching Phase/Vibe; clearing and replacing (no stale composition names); re-sending the same selection does not restart; invalid Character fails safe and the show equals the plain Vibe; survives Vibe/Phase change; every registered Character valid on all 32 Vibes and none gains one; Character does not suspend / creative overrides do / Effects do not; Reset keeps the Character and resumes from Home; `HasAny` false; ten simulated minutes on three Vibes activate nothing beyond the Vibe's Stage, keep ceilings and touch no Effects; determinism; export (references, every property named, no Effects, tuned-profile placeholder, balanced braces, Vibe Character binding). UI (`ConductorStudioTests`, through the real `ShowService`): the panel for none/auto/held/suspended/invalid; Hold and Auto; Next while held, during a transition and while suspended; Resume clears only the creative overrides; Reset keeps the Character; no stale state after a Vibe change; viewing Studio creates no override; clock formatting.

## S4b.4 Running-app validation (preview mode, no hardware; screenshots in `Specs/Screenshots/S4b/`, git-ignored)
Launched `Aurora.UI` (x64 Debug) and drove it through UI Automation. Observed: the strip renders at normal size and at a 95% window with no clipping or extra scrolling; picking *Conductor Demo* shows AUTO, `home · Home`, "Developing · 0:32 left" and leaves Phase/Vibe alone; switching all five tabs leaves it AUTO with no TUNED (no override created); Hold shows HELD and freezes after the in-flight transition; Next while held fades to the next composition, is disabled mid-transition, and HELD persists on arrival; Auto releases; nudging the Color saturation slider installs a real override and the strip shows SUSPENDED, "Paused by Color", Hold/Next disabled, Resume enabled, TUNED lit; Resume clears TUNED and restarts at Home (Fading in); a second tuning followed by *Reset Vibe* returned to AUTO with the Character still selected; choosing "Vibe default" returned to NO CHARACTER; the Live page's catalogue was unchanged (same tiles, four drafts, no Conductor entries). Harness note: capturing the screen (rather than the window) picked up an unrelated window on first use; that capture was discarded and the screenshots here use `PrintWindow` on Aurora's own window.

## S4b.5 Known limitations
- **Studio's editors show operator intent, not the Conductor's live composition**: the Motion tab reads the Vibe's "All Off" while a gesture plays. Editing any creative engine suspends the Conductor (by design), and the strip says so.
- No Character editor: Characters are assembled in code (`ExperimentalCharacters`), as the workflow intends. The registry holds one diagnostic entry; a new Character is selectable only after a rebuild.
- The strip does not list a Character's compositions or offer "go to composition X"; Next follows the Conductor's own selection.
- FAULT and INVALID are exercised in tests but not in the running app; a fault is cleared by re-selecting the Character or changing Vibe.
- Only Motion executes (S4a). The strip's tooltip says the plan names Color/Stage/Transition profiles that are not applied.

## S4b.6 Readiness for S5
Ready. An S5 prototype is: tune → TUNED → name in the catalogue → add a `Character` to `ExperimentalCharacters` → pick it in Studio → Hold/Next/observe. Open decisions S5 will meet: when a composition needs Color/Stage execution (the first multi-engine case), a Studio view of the Conductor's live composition, and whether a proven Character graduates to `VibeDefinition.Character` on a catalogue Vibe (export already preserves the binding).

---

# S5a Completion — Sunset #1 · Wall Atmosphere (2026-11-02)

**Status:** Implemented and simulated; not yet seen in a room. Baseline `954dda8`. All 32 Vibe goldens, the M1 synthetic path golden, the S1/S3/S4a/S4b tests and the P0 determinism hash pass untouched; nothing was re-pinned. No catalogue Vibe, draft slot, Rig or DMX change. Full description, results and the physical checklist: `Aurora-S5a-Wall-Atmosphere-Prototype.md`.

## S5a.1 What changed in the architecture
- **Per-Character execution** (`Character.Executes`): Motion always; Stage and/or Color optionally; Transition rejected by the validator. Default Motion only, so every earlier Character is byte-for-byte what it was.
- **Looks know their profile** (`ColorLook.Profile`, `StageLook.Profile`), and the director gives the Conductor a `LookObservation` each tick.
- **Establishment is staged and reported** (`CompositionEstablishment`, `AwaitingLooks`, `LookInterventions`). A gesture enters only when the looks it depends on are on stage.
- **Conductor-driven profile changes replace an idle pre-generated look and force nothing**; operator events (choose/drop a Character, suspend/resume, fault) hand the layer over with a forced blend like an override.
- **Motion's Stage limits follow the look on stage** (stricter of two mid-blend) — only when the Conductor executes Stage.
- This corrects an assumption in S.4.3/S.4.4: those sections proposed the director "observe look generated / became current" notifications; the implemented form is a per-tick observation of which profile each layer's current and next looks came from, which needed no event plumbing in the layer-advance code.

## S5a.2 The Character
Five Motion/Stage compositions on WL and WR only, built from existing capabilities (timer-driven oscillating modulation, Stage Opposing); registered in `ExperimentalCharacters`; selectable from Studio's picker; Colour left to the Vibe. Physical isolation is a consequence of *executing* Home's Stage, and is verified on the RigIntent of broad Vibes.

## S5a.3 Tests (+ 10 conductor look tests, + 14 director tests, + 13 simulation tests, + 10 UI tests)
`ConductorLookTests` (look gating against a scripted layer: start-unseen, every establishment step in order, return to Home, last-resort request once, Color gating, resume, Next refused while settling, Executes validation, `StageLimits`); `WallAtmosphereTests` (isolation on four Vibes for ten minutes, handover never brighter than the Vibe alone, no effects, **no forced blend in fifteen minutes of development**, override/Reset/drop behaviour, Hold/Next/Auto, mid-blend limits, unchanged limits for non-Conductor Vibes); `WallAtmosphereSimulationTests` (15 runs of 16 simulated minutes: participation, ceilings, effects, coordination, faults, determinism, silence not freezing, sequence shape, breathing measured at each composition's period, boundary steps); `WallAtmosphereStudioTests` (strip wording for each step, the editors caveat, through the real `ShowService`).

## S5a.4 Findings worth carrying forward
- **The cost of not forcing blends is a pause**, up to ~2 minutes of calm, unchanged room while Stage's next ordinary blend arrives (mean 74–99 s where a Stage composition occurs). Scheduling the swap against the layer's next blend would remove most of it and needs `TransitionEngine` to expose seconds-to-next-blend (the optional addition in S.4.4).
- A **std-of-dimmer** metric is the wrong way to measure modulation when Stage also moves levels slowly (it ranked the unmodulated wall above the modulated one); measuring amplitude and phase at the composition's own period is not fooled. The first draft of the simulation test found this.
- Synthetic audio makes the audio conditions nearly indistinguishable for a timer-driven Character at 120 BPM (the engine's no-lock tempo); do not read the simulation as evidence about real music.
- Starting with Home at presence 0 until Home's Stage is on stage means a Stage-executing Character has a short unseen settle after it is chosen.

## S5a.5 Remaining risks for S5b
- The room's verdict on the pause, on Home's dwell, on the 0.18–0.32 band and on the depth of the breaths decides whether the current numbers stand.
- Color execution is implemented and tested but has not been used by any composition.
- Studio's Stage/Color editors still show the Vibe's profiles while a Stage-executing Character runs (stated in the strip, not solved).
- A Stage-executing Character replaces the Vibe's Budget with its Home Stage's (none today).

---

# S5b Completion — Sunset #2 · Curtain Atmosphere, and look scheduling (2026-11-03)

**Status:** Implemented and simulated; not yet seen in a room. Baseline `d53757b`. All 32 Vibe goldens, the M1 synthetic path golden, the S1–S5a tests (including S5a's safety and timing tests, unchanged) and the P0 determinism hash pass untouched; nothing was re-pinned. No catalogue Vibe, draft slot, Rig, DMX, Spider or luminance change; no new Pixel Bar or Spider primitive. Full description, results and the physical checklist: `Aurora-S5b-Curtain-Atmosphere-Prototype.md`.

## S5b.1 What changed in the architecture
- **`TransitionEngine.SecondsToNextBlend`** — read-only estimate of when a clock will next start a blend (S.4.4's optional addition). The director supplies it per layer in `LookObservation`.
- **A bounded policy in the Conductor** (`NaturalWaitSeconds`, default 30 s): wait for a close natural blend, otherwise one controlled look transition per composition, never while the layer is blending; `LookWaitSeconds` remains the last resort. S5a's behaviour is `NaturalWaitSeconds` = 3600, which Wall Atmosphere keeps so its tests and its measured baseline are unchanged.
- **Diagnostics**: the estimate, whether a controlled transition was requested, and the profiles on stage against the plan; Studio's strip and tooltip show them.
- **`PublishConductor` compares effective profiles**, so a Home composition that merely uses the Vibe's own Color or Stage no longer forces a handover blend when a Character that executes Color is chosen (a bug that only Color execution could expose).

## S5b.2 The Character
Six compositions on WL, the Pixel Bar (all eight zones) and WR, from existing capabilities: a shared Primary → Secondary bar ramp that bridges the walls' actual colours, `Wave`, `Converge`, `CallResponse` paths on a Floor background, timer-driven breathing, a Stage Opposing look and two Color profiles. Registered in `ExperimentalCharacters`; selectable in Studio; the first Character with Color compositions.

## S5b.3 Tests (+ 11 scheduling, + 16 simulation, + 11 director, + 7 UI)
`LookSchedulingTests` (the estimate is exact, follows the time scale, changes nothing; the policy waits when near, requests once when far, never interrupts a blend, waits on an unknown estimate until the last resort, reproduces natural pacing at 3600, validated range); `CurtainAtmosphereSimulationTests` (15 runs: participation, ceilings, budget never engages, bar leads the walls, exact bridge, Color composition really in force, continuity, sequence shape, spatial behaviour, antiphase breath, and S5a-versus-policy timing on both Characters); `CurtainAtmosphereTests` (four Vibes for ten minutes, Floor background and all eight zones, bar exactly the ramp at presence 0, operator events during a look wait, the bar in the stricter-limits rule, a looser bar rejected); `CurtainAtmosphereStudioTests` (strip wording with the estimate and a requested transition, tooltip, caveat, through the real `ShowService`).

## S5b.4 Findings worth carrying forward
- **An HSV ramp between exactly opposite hues flips path from frame to frame** (a 0.27 step in the middle zones); RGB blending and a 150° contrast fixed it. Since Home inherits the Vibe's palette, RGB is the robust choice.
- **`ColorWeights.Primary` defaults to 1**, so `{ Secondary = 1 }` is a 50/50 roll. A bridge probe, not a code review, found it.
- **A Floor-background path shifts the bar's colour, not its brightness**; metrics that look at luminance miss it.
- Measuring a composition by its *deviation from the ramp the Base alone would give* separates gesture from palette drift cleanly (Home: 0.000).
- The simulation's audio conditions remain nearly indistinguishable for a timer-driven Character at 120 BPM.

## S5b.5 Remaining risks for S6
- The room's verdict on the bar band (0.50–0.70), the wait window (30 s) and the paler RGB midpoint.
- A controlled transition is a real look change at a Conductor-chosen time; up to 3 per 15 minutes.
- Wall Atmosphere does not yet use the policy by default.
- No Base-change transition: all compositions share one Base by design.
