# Aurora — Choreography Evolution Plan

**Status:** Planning document. **M0, M1, M1.5 (Studio editor) and M2 (flexible paths, gestures, shared timing, events) are implemented (see §0, §0.6, §0.7).** Everything from §1 on is the original plan and is unimplemented unless §0 says otherwise.
**Purpose:** Decide how Aurora moves from independently animated fixtures to coordinated, generative choreography that stays interesting for 10–15 minutes unattended.

**Evidence labels.** Every claim carries one of these.

| Label | Meaning |
|---|---|
| **[Verified]** | Read in the source on 2026-10-31. |
| **[Tests exist]** | A test file covers the area (counts below). I read test *names and counts*, not every assertion. |
| **[Proposed]** | Design direction. Not implemented. |
| **[Assumption]** | Physical or perceptual belief that must be tested on the rig before it is relied on. |

---

## 0. M0 + M1 status — implemented 2026-10-31

**M1 is implemented, uncommitted, awaiting review.** Everything from §1 on is the original plan. This section records what M0 found, what was built, and where the build departs from the plan.

### M0 findings

| Question | Finding | Evidence |
|---|---|---|
| Is WL → PB1–8 → WR the intended sequence? | **Plausible, not confirmed.** `WashPresets` already orders washes "physically left to right" with WL first, and the Rig spec places WL at the left side wall, the bar centre-stage between the stands, WR at the right. | [Verified] `WashPresets.cs`, `Specs/05-Rig.md` |
| Is bar zone 1 (index 0) nearest WL? | **Cannot be established from the repository.** The spec says pixels run "left to right, index 0 = left-most" but never from which side of the room, and the bar's placement is "not yet finalized". | [Verified] `Specs/05-Rig.md` lines 71 and 196 |
| So what was built? | An explicit assumption plus configurability: `PathPresets.Curtain` (zone 0 nearest WL), `PathPresets.CurtainBarFlipped` (zone 7 nearest WL), `PathGeometry.Reversed()` and Direction Reverse. Flipping is a one-line data change in a profile. | built |
| Can existing Stage ceilings support a balanced wave? | **Only partly.** A wash swings between Stage's Min and the level Stage composed (the band's midpoint for a Fixed band). Most catalog Stage bands are flat (*Curtain Field*: WL/WR 0.34/0.34, bar 0.32), so a wash has no range between "lit" and "floor": with a Floor background the washes would not visibly move at all. The three experimental profiles therefore use a **Dark** background (an unlit wash is suppressed outright), which works under any band. A tapering tail on the washes needs a Stage with Min below the composed level: set WL/WR Min near 0 in the Stage tab for the best look. The bar's crest is limited by its own Stage level, as predicted (F5). | [Verified] `StageProfiles.cs`, `MotionEngine.WashLevel` |
| Does the path conflict with Pixel Bar Base + Animation? | **Not if one writer owns each zone.** Resolved by the precedence rules in §0.2. | design |
| Bar-line alignment (F2) | **Confirmed by a focused test**, no clock behaviour changed. A 4-beat `StepCounter` started mid-bar never steps on the bar line, while a 1-bar counter always does, so "every 4 beats" and "every bar" layers are offset. | [Tests exist] `PathChoreographyTests.M0_aFourBeatCounter_…` |

**Unresolved physical assumptions (provisional values were used):** P1 zone order; P2 even spacing / constant apparent speed (the washes are metres apart, the bar's zones are not); P3 wash-vs-bar brightness balance; P4 wall washes and curtain reading as one path; P6 RGB balance. Procedure in §0.5.

### 0.1 What was built

| Piece | File |
|---|---|
| Settings, geometry, node, enums; `MotionProfile.PathChoreography` | `Aurora.Show/Models/Profiles.cs` |
| Geometry presets (`Curtain`, `CurtainBarFlipped`) | `Aurora.Show/Catalog/PathPresets.cs` |
| Pure pattern functions (head, heat, gradient position, normalise) | `Aurora.Show/Engines/PathPatterns.cs` |
| Runner: one `StepClock`, the cursor, the per-node trail | `Aurora.Show/Engines/PathRunner.cs` |
| Glue: claim washes, suppress bar animation, apply heat | `Aurora.Show/Engines/MotionEngine.cs` (`ApplyPath`, `WashLevel`) |
| Three experimental profiles in the picker | `Aurora.Show/Catalog/Profiles/MotionProfiles.cs` |
| `ProfileSource` support for `PathNode` lists | `Aurora.Show/ProfileSource.cs` (one `case`) |
| Tests | `Aurora.Show.Tests/PathChoreographyTests.cs` (38) |
| Specs | `Specs/Show/03-Engines.md`, `Specs/07-Profiles.md`, this document |

**One deliberate touch of existing code:** the floor→composed wash formula that was inline in `ApplyWashChoreography` is now `MotionEngine.WashLevel`, shared by both. It is a mechanical extraction; the 32-Vibe goldens and all 39 wash tests pass unchanged.

### 0.2 Composition and precedence

1. The path **owns the washes it names**; `WashChoreography` runs over the rest (it is handed the list with the claimed names removed; its stepper is not modified).
2. The path **owns the bar zones it names**: `PixelBar.Animation` does not run (the bar's runner is reset), but `PixelBar.Base` still draws first and is the **floor** under the wave. `Background = Dark` replaces the floor with black under the path's zones only.
3. **Stage decides participation and level.** A node is present only if Stage left its fixture active; absent nodes are skipped and the path closes up. Nothing is ever activated. A wash never exceeds the level Stage composed nor drops below Stage's Min (unless Dark suppresses it). The bar's master dimmer is untouched.
4. **Colour** is palette roles only. A wash takes the nearest whole role; a bar zone blends between the two roles its gradient position falls between, as the bar's own Base gradient does.
5. Spiders are not on the path and are untouched (a test proves identical Spider output with and without a path).
6. Intensity modulation still runs last and composes over the wave inside Stage's band.
7. Removing the path (or a null profile) resets the runner; a returning wave starts at node 0.

### 0.3 Departures from the plan

| Plan | Built | Why |
|---|---|---|
| `PathGeometry.Name` | `Label` | `ProfileSource` blanks every record property called `Name` for retyping; a nested one would have emitted a placeholder. |
| `PathNode(Fixture, Zone?)` positional | Plain record with `init` properties | The profile-source emitter writes records with object initialisers. |
| Heat from a closed form per position | Closed-form kernel **plus** a per-node trail in the runner | A closed-form tail cannot survive a ping-pong turn (it would jump to the other side of the head); a remembered trail can, and matches how the bar's own runner fades. |
| Wrap off = "stop at end" | "Restart at the first node" | The trail drains naturally at the end, so the only visible cut is the head reappearing at node 0. |
| Floor background for the experiments | Dark | Flat Stage bands (see M0). Floor remains the record default and is tested. |

### 0.4 Known limitations

- **No Studio editor** for the path's settings. The three profiles are picked, not tuned; editing any other Motion control preserves the path (the editor rebuilds the profile with `with`). Tuning means editing a profile in code, or round-tripping through `ProfileSource` once a Studio card exists (M4).
- The Pixel Bar panel in Studio still shows an Animation that is **ignored** while a path names the bar.
- The wave **starts and stops abruptly** on a Vibe handover (Motion is not cross-faded).
- If Stage enables or disables an endpoint mid-wave, the head is recomputed over the new node set (a one-time relocation; the trail is kept).
- **Not a generative planner**: no randomness, no phrases, no variation.
- The **room budget was not touched** and is expected to be off for the experiment. If enabled, a wave moving between a wash and bar zones will change the whole-rig estimate (§6.3). The one-cycle budget probe the plan suggested was not added.
- The bar-line alignment issue (F2) is **characterised, not fixed**.
- The preview shows the wave through the normal `RigFrame` (washes and the bar's eight lenses); nothing preview-specific was added. Not yet seen on screen.

### 0.5 Physical test instructions

1. In **Studio → Stage**, choose *Curtain Field* (WL, WR and the bar only). For a visible wash tail also set WL and WR **Min** to about 0 and **Max** to about 0.6. Keep the room budget **off**.
2. In **Studio → Motion**, choose *Curtain Wave · Forward*. Watch one full pass (about 8 s).
3. Judge the assumptions:
   - **P1 order:** does the wave go WL → across the curtain → WR as one direction? If the bar section runs backwards, switch the profile's `Path` to `PathPresets.CurtainBarFlipped`. If the whole thing is backwards, set `Direction = Reverse`.
   - **P2 speed:** does it hurry through the bar and linger on the washes (or the reverse)? A per-node span is the planned remedy.
   - **P3 balance:** does the wave dim when it enters the bar? Raise the bar's Stage Max relative to the washes'.
   - **P4 continuity:** do the side-wall washes and the curtain read as one path? A longer `Tail` helps.
   - **P6 colour:** does the same role look the same on a wash and on the bar?
4. Try *Ping-Pong* (turnarounds), then *Rhythmic* with music playing (one hop per beat).
5. The findings decide M2.

---

## 0.6 M1.5 status — Studio editor, implemented 2026-11-01

**M1.5 is implemented, uncommitted, awaiting review.** The vertical slice is now engine → profiles → Studio controls → live strip → rig preview. Spec: `Specs/UI/05-Pages.md` (Spatial Path), `Specs/Show/03-Engines.md` (Diagnostics), `Specs/07-Profiles.md`.

### What was added

| Piece | File |
|---|---|
| Spiders \| Spatial Path selector, `SpiderChoreoPanel` / `PathPanel` | `Aurora.UI/Controls/Show/MotionEngineControl.xaml` |
| The editor (preset, route, wave, timing, colour, ownership notices) | `Aurora.UI/Controls/Show/MotionEngineControl.Path.cs` |
| Live strip (draws diagnostics only; no clock) | `Aurora.UI/Controls/Show/PathStrip.cs` |
| Load / build hooks (`LoadPath`, `PathChoreography = …` in `BuildProfile`) | `MotionEngineControl.xaml.cs` |
| Washes card refresh also refreshes the ownership notice | `MotionEngineControl.Washes.cs` |
| Strip fed from the preview tick | `Aurora.UI/Pages/StudioPage.xaml.cs` |
| `PathDiagnostics` snapshot, `ShowStatus.Path`, `MotionEngine.PathDiagnostics` | `Aurora.Show/PathDiagnostics.cs`, `ShowStatus.cs`, `ShowDirector.cs`, `Engines/MotionEngine.cs`, `Engines/PathRunner.cs` (`Sign`) |
| `PathWavePreset`, `PathPresets.Waves`, `MatchingWave`, `MatchingGeometry`; the three catalog profiles now read the presets | `Aurora.Show/Catalog/PathPresets.cs`, `Catalog/Profiles/MotionProfiles.cs` |
| Tests | `Aurora.Show.Tests/PathStudioTests.cs` (14) |

No engine behaviour changed: the catalog profiles' values are identical (the synthetic golden and all 32 Vibe hashes are unchanged). One preset value was tidied: *Ping-Pong* now says `Wrap = false` explicitly; the engine already ignored the flag for a ping-pong, so output is identical.

### Editor behaviour

- **Preset** applies the wave's behaviour and keeps the route already chosen; it reads **Custom** after any edit and the preset's name again if the edit is undone. Nothing else in the Motion profile is touched.
- **Profile picker** keeps its established meaning (a whole Motion profile): editing any path control makes it `— custom —`; picking a catalog profile loads it.
- **Spiders ↔ Spatial Path** is a view switch only. Both settings live side by side in the profile. Unticking Enabled keeps the editor values; loading a profile with no path starts from the default Forward wave (so nothing edited under a previous profile leaks in — found and fixed during the manual run).
- **Reset Motion** restores the Vibe's own Motion profile (All Off in the manual run): the picker returns to its name, the path is off.
- **Ranges:** Width 1–10, Tail 0–10 (nodes), Seconds per node 0.25–4, Bars 1–8, Beats 1/2/4, Travel −2…+2 in quarters. Wrap is disabled and displayed off for Ping-Pong, matching the engine's normalisation; the stored value survives a change of direction.
- **Ownership** is stated in the editor, and in the neighbours: the Pixel Bar Animation group is dimmed and inert while the path names the bar; the Washes card says which of its washes the path owns. No settings are cleared.

### Validation

| Check | Result |
|---|---|
| Aurora.Show.Tests | 915 pass (was 901) |
| Aurora.Rig / Dmx / Audio / UI tests | 232 / 148 (6 skipped) / 126 / 50 pass |
| Build | `Aurora.UI` builds with MSBuild x64 Debug, no errors |
| 32 Vibe goldens, synthetic path golden | unchanged |
| Running app (Studio → Motion → Choreography), 1920-class window | Selector, editor, strip, picker, Custom, Spiders↔Path, ownership notice, Reset Motion all exercised; screenshots below |

Screenshots (`Specs/Screenshots/`): `M1.5-spatial-path-editor-disabled.png`, `M1.5-spatial-path-editor-live.png`, `M1.5-spatial-path-custom-reverse.png`, `M1.5-pixel-bar-ownership-notice.png`, `M1.5-after-reset-motion.png`.

**Not covered, said plainly:**
- The editor's view logic (selector, notices, Wrap disabling) cannot be unit-tested without the WinUI runtime; it was verified in the running app only. Of the three catalog profiles, only *Forward* was loaded through the picker on screen; *Ping-Pong* and *Rhythmic* are covered by tests but not yet seen.
- On screen, the Stage preview's bar occasionally looked a beat behind the strip (one capture, reverse travel). The strip is proven equal to the engine's output by test; whether the preview card lags the engine by a frame or more was not investigated.
- The fixture-fit claim ("no scrolling at 95%") was observed at one window size (2432 × 1322); the Spatial Path editor fills the panel with room to spare there, but it is the tallest Motion editor and was not checked at smaller sizes.
- Rhythmic with live music, and anything on the physical rig, remain to be done (§0.5).

### Remaining limitations

- Geometry is chosen from two presets; there is no node editor (by request).
- The ownership notices are 9 pt captions at the same low contrast as the existing ones: present, but easy to miss.
- The Pixel Bar panel's notice lives inside the panel's body, so it only appears while the bar's Motion is Enabled, which is also the only time its Animation controls exist.
- Everything listed in §0.4 still applies (abrupt handover, relocation on mid-wave Stage changes, no generative planner, budget untouched).

---

## 0.7 M2 status — flexible paths and coordinated gestures, implemented 2026-11-02

**M2 is implemented, uncommitted, awaiting review.** Spec: `Specs/Show/03-Engines.md` ("Path choreography, M2"), `Specs/UI/05-Pages.md`, `Specs/07-Profiles.md`. No Vibe, Stage, Color, Effects, fixture or DMX code was changed; there is no generative planner.

### 0.7.1 Baseline and the strip-versus-preview question

- **Baseline:** working tree held exactly the M1 + M1.5 changes (nothing else, nothing committed); 915 Show tests and the other four suites passed before any M2 change.
- **Lag investigation.** Code: the Stage preview polls the latest `RigFrame` every 33 ms (`Stage.OnPollTick`); the strip reads `ShowStatus.Path` on Studio's 100 ms preview tick. Both read the same show-timer tick's output, so the worst skew is one engine tick plus one strip interval (~130 ms, about 0.16 of a node at 0.8 s a node). On screen: an eight-frame capture 100 ms apart (reverse wave) and a ten-frame capture (converge) both showed the strip and the Stage bar agreeing; the strip's own arithmetic is pinned by tests (bar zones equal `Lerp(black, colour, heat)` and washes equal `heat × composed` every tick, for every gesture). **Verdict: no synchronisation defect found; the skew is UI polling latency.** Two single frames from earlier sessions showed a larger apparent difference (reverse wave, M1.5; converge, M2) that I could not reproduce in the sequences and cannot fully explain; they are recorded, not dismissed. If it matters on the rig, the cheap fix is a 33 ms timer for the strip alone.

### 0.7.2 What was built

| Piece | File |
|---|---|
| Five routes, `BarFlipped`, `HasBar`, `Identify`; seven gesture presets | `Catalog/PathPresets.cs`, `Models/Profiles.cs` |
| `PathGesture`, `CallResponseOrder`, `PathEvents`, `ChoreographyStart`; gesture fields; `StartOn` | `Models/Profiles.cs` |
| Ring and call-and-response functions; `Normalize` rules | `Engines/PathPatterns.cs` |
| Gestures, events, shared cursor/trail | `Engines/PathRunner.cs` |
| Bar-aligned stepping, bar and phrase signals | `Engines/MusicalStepping.cs` (additive) |
| Colour by gesture, markers, diagnostics, event hand-off, Spider hold | `Engines/MotionEngine.cs` |
| `AwaitingStart` flag only | `Engines/SpiderChoreography.cs` |
| `Gesture`, `Marker` on diagnostics | `PathDiagnostics.cs` |
| Editor: path picker + flip, gesture row, per-gesture controls, bar-line box; Spider "Start an execution" | `MotionEngineControl.Path.cs`, `MotionEngineControl.Choreography.cs`, `PathStrip.cs` |
| Tests | `Aurora.Show.Tests/PathGestureTests.cs` (51 methods; the Theory runs three cases) |

### 0.7.3 Decisions worth knowing

- **Route naming moved.** The ten-node path is now `ExtendedCurtain` (it is still the default, so the three catalog profiles and the M1 synthetic golden are unchanged); `Curtain` is the bar alone, as requested. `CurtainBarFlipped` and `MatchingGeometry` were replaced by `BarFlipped()` and `Identify()`. Existing tests were updated to the new names; their assertions are unchanged.
- **One gesture model, three ways to place nodes.** Wave and Converge/Diverge both use the wave's head/width/tail on an axis (nodes, or rings); Call & Response uses the same runner shape with per-node trigger times. All share the step clock and the per-node trail, so none is a separate animation. Colour is a gradient on the gesture's own axis (or a role per region for call and response).
- **Spider coordination without restructuring.** The machine gained one read-only flag. Holding is done by the engine: no step, dark lenses, arms untouched. This respects every existing arm limit and hold because the machine is not asked to do anything new.
- **Phrases are `BarIndex / 4` and `/ 8`**, i.e. counted from where beat tracking began; they are not detected musical sections. The unlocked fallback is a timer.
- **Normalisation is explicit** (`PathPatterns.Normalize`), and the editor follows it (Wrap disabled for Ping-Pong; Reverse offered only where it means something).

### 0.7.4 Validation

| Check | Result |
|---|---|
| Aurora.Show.Tests | 968 pass (was 915) |
| Aurora.Rig / Dmx / Audio / UI tests | 232 / 148 (6 skipped) / 126 / 50 pass |
| Build | `Aurora.UI` builds with MSBuild x64 Debug, no errors |
| 32 Vibe goldens, M1 synthetic path golden, M1.5 | unchanged |
| Existing Wash, Pixel Bar, Spider choreography | their test files pass unmodified; `StartOn = Immediately` is proven byte-identical to the original Spider path over 200 seeded ticks |
| Running app | gesture row, per-gesture controls, Call & Response and Converge on the live strip, Spider "Start an execution" dropdown all seen on screen; screenshots in `Specs/Screenshots/M2-*.png` (gitignored) |

**Tested:** every geometry, unflipped and flipped; odd and even node counts; converge/diverge symmetry; call-and-response timing, levels, roles and reversal; Stage-disabled nodes; bar-aligned stepping and its fallbacks; bar and phrase signals incl. unlocked; path events; Spider hold and release on phrase and path events; ProfileSource export; record round-trip; determinism (no random draws for any gesture); handovers incl. through `ShowDirector`; diagnostics equal engine output for every gesture.

**Not tested / physically unvalidated:**
- Everything about how these gestures *look* on the rig: route order (P1), spacing (P2), wash-vs-bar balance (P3), RGB balance (P6), whether converge/diverge read as converging on a 3.5 m wall, whether call and response reads as a conversation.
- Spider hold on a real rig: that the arms stay still is by construction; that dark-and-still between executions looks intentional is not judged.
- Bar-aligned stepping and phrase events against a real beat tracker (synthetic audio only; `BeatInBar` and the phrase indices come from the tracker and were not observed live).
- Editor view logic still needs the running app; only the gesture and Spider controls were exercised, not every combination.

### 0.7.5 Remaining limitations

- A stepped Ping-Pong over two nodes (Wall dialogue) is indistinguishable from a forward wrap and reports no turn.
- No Studio profile exists for the new gestures; they are chosen through the Preset picker in the editor.
- Spider events arrive one tick late; a held Spider's step clock still runs (steps are dropped, not queued).
- A held Spider shows dark lenses on an *active* fixture; a Stage-disabled Spider stays disabled as before.
- Still no generative planner, no per-node span, no cross-fade on handover, room budget untouched (§0.4).

### 0.7.6 Physical validation checklist

1. Stage → *Curtain Field* (WL, WR, bar), WL/WR Min ≈ 0, budget off. Motion → Choreography → Spatial Path → Enabled.
2. **Routes:** try each of the five. For Cascade and Extended curtain, does the light flow from the wall onto the curtain without a seam? If the bar runs the wrong way, tick **Bar flipped**; if the whole route does, use Direction (End) or Reverse.
3. **Converge / Diverge** on Extended curtain: do the two leads meet in the middle of the curtain? Odd route (Left cascade): does the single middle zone read as the meeting point?
4. **Call & Response** on Wall dialogue (Alternating) and on Extended curtain (Sequential): is the answer clearly a reply (different colour, softer)? Try Silence 0, 1, 3.
5. **Bar-aligned:** Rhythmic wave, 4 beats per step, with music: tick *On the bar line*; steps should land on the downbeat.
6. **Spider events:** Spiders → Spider Choreography Enabled → Start an execution *On the next phrase*; with music, do executions begin on phrase boundaries and the Spiders sit dark and still between? Then *When the path wraps* with a wave playing.
7. Note anything where the strip and the Stage preview disagree for more than a fraction of a second.

---

## 1. Executive summary

1. **Aurora already has three good choreographers and no way to make them agree.** Washes (`WashPatterns`), the Pixel Bar (`PixelBarRunner`) and the Spiders (`SpiderChoreographyMachine`) each own a private step clock, a private step counter and a private idea of "position". [Verified] Nothing shares a spatial coordinate or a musical phase between them.
2. **The ten-position curtain wave cannot be built from existing parts.** A wash chase over `[WL, WR]` has a cycle of 2; the bar's has a cycle of 8; they start on different ticks and cannot express one cycle of 10. Approximations exist (§2.3) but are not spatially coherent. [Verified]
3. **The smallest correct change is one shared path, not a new engine.** A `PathChoreography` record on `MotionProfile`, a small runner + pure-pattern pair modelled exactly on `PixelBarRunner` / `WashPatterns`, ~40 lines of glue in `MotionEngine`. It reuses the clock, the Stage-floor wash formula, `Suppress`, and the bar's `Compose`. [Proposed]
4. **Generative variation should copy the Spider machine's discipline** (plan → play to completion → regenerate at a boundary, pools and ranges, seeded stream) and add one rule the Spider machine does not have: *change at most one or two dimensions per segment*, which is what preserves a Vibe's identity. [Proposed]
5. **Three existing facts will bite and must be designed around, not discovered later:** (a) the Room Brightness Budget is one global scale, so a wave moving between heavy and light fixtures makes the whole room pump (§6.3); (b) `StepCounter` does not align to the bar line, so "washes on the bar, bar on the beat" can be offset (§1.4); (c) Pixel Bar intensity is one Stage-owned dimmer, so a wave crest on the bar can never exceed Stage's bar ceiling (§6.2).
6. **Recommended roadmap keeps your M1–M4 order,** with one addition: M0, a half-day of physical checks, before any code. §9.

---

## 2. Existing capability inventory

### 2.1 What exists

| Area | What it does today | Where | Evidence |
|---|---|---|---|
| **Musical clock** | One `MusicalClock` per `MotionEngine`, updated once per tick. Exposes `Locked`, `BeatFired`, `BarIndex`, `BeatSeconds`, `DeltaSeconds`. Beat detection from `Beat.Phase` wrap. Timer fallback at last-heard tempo. | `Engines/MusicalStepping.cs` | [Verified] [Tests exist: `MusicalSteppingTests` 15] |
| **Step counting** | `StepCounter` counts beats *or* bars to a step; `StepClock` adds a seconds mode. One instance per consumer. | same | [Verified] |
| **Phrases** | `BeatState` publishes `Phrase4Index`, `Phrase8Index` (and a 16-bar index). **Only `TransitionEngine` reads them** (quantisation `Phrase4`/`Phrase8`). `MusicalClock` ignores them. `BeatInBar` is also published and unused by Motion. | `Aurora.Audio/Models/BeatState.cs`, `TransitionEngine.cs:159` | [Verified] |
| **Wash choreography** | Six patterns (Chase, PairExchange, Ripple, BuildRelease, AlternatingGroups, IntensityWave) over any ordered subset of the six washes. Pure function of `(n, step, size, levels, direction)`. Direction Forward/Reverse/PingPong. Colour modes Primary/Dual/Spread/Traveling (roles only). Lit level = Stage floor → Stage-composed level; dark = `Suppress`. Never lights a Stage-disabled wash. | `Engines/WashPatterns.cs`, `MotionEngine.ApplyWashChoreography` | [Verified] [Tests exist: `WashChoreographyTests` 39] |
| **Pixel Bar** | Base layer (Off/Solid/Gradient, 1–3 palette anchors, wall-clock drift) + at most one parametric runner (Heads 1–4, Width 1–8, Decay, Occupancy Head/Build/BuildRelease, Order incl. Random/RandomWalk/Shuffle/AlternatingEnds, Direction, Mirror, Opposed, Stepped vs **Smooth**). Heat → colour via one `Compose`. | `PixelBarPatterns.cs`, `PixelBarRunner.cs` | [Verified] [Tests exist: `PixelBarMotionTests` 67, `PixelBarShowTests` 4, `PixelBarBudgetTests` 18] |
| **Spider lens animation** | Pattern generator (Chase, Alternating, Mirror, CenterOut, Converging), relationships L→R, a global 16-cell path with per-cell roles. | `SpiderPatternGenerator.cs`, `MotionEngine.cs` | [Verified] |
| **Spider choreography (generative)** | `SpiderChoreographyMachine`: `[Reposition] → Build → (Hold\|Move)* → Release → Regenerate`. Pools and ranges (families, colours, density, reveal styles, durations, arm groupings). Seeded `Random`. Executions are never interrupted; regeneration happens only at Release end. | `SpiderChoreography.cs` | [Verified] [Tests exist: Machine 38, Engine 19, Choreography 48, Template tests] |
| **Choreography templates** | Named parametric choreographies = settings with ranges collapsed. Load one, widen a range, it becomes generative. | `Catalog/SpiderChoreographyTemplates.cs` | [Verified] |
| **Intensity modulation** | Pulsation, Oscillate, RiseAndHold, MusicReactive, Suppression, per-rule fixture sets. Moves a level around Stage's baseline inside `[Min, min(Max, Ceiling)]`. First matching rule per fixture. Stage `Opposing` inverts the waveform for a declared partner. | `MotionEngine.ApplyModulation` | [Verified] [Tests exist: `MotionModulationTests` 36] |
| **Stage** | Participation (`Enabled`), Min/Max/Ceiling, Coordination (`Independent/Synchronized/Opposing`), `CoordinatesWith`, `ColorWeights`, `LensRoles`, room `Budget`. | `StageEngine.cs`, `Models/Profiles.cs` | [Verified] [Tests exist: 21] |
| **Colour** | Produces a `ColorPalette` (Primary/Secondary/Accent). Motion only *picks among* the three roles; it generates no hue. | `ColorEngine.cs` | [Verified] |
| **Transition** | Independent Color and Stage cadences (`LayerCadence`). **Motion is not cross-faded**: `_motionOverride ?? _vibe.Motion` switches instantly; the `MotionEngine` object and its state persist across Vibes. | `TransitionEngine.cs`, `ShowDirector.cs:545` | [Verified] [Tests exist: `LayerCadenceTests` 32] |
| **Room budget** | One scale factor applied to every governed fixture's master dimmer after Motion and Effects. Weights: Wash 1.0, Spot 0.6, Spider 1.2, Pixel Bar 2.0, UV 0.15. Default max 0.5. Drops instantly, releases over 0.25 s. | `RoomBrightness.cs`, `Profiles.cs:181-204` | [Verified] [Tests exist: `RoomBudgetTests` 43] |
| **Seeded determinism** | `ShowDirector(rig, seed)` hands each engine `new Random(seed*31 + _streams++)`. Five streams are taken (Color, Stage, Motion, two Transition clocks). | `ShowDirector.cs:100-107` | [Verified] |
| **Golden regression** | Every Vibe (32) over a 2400-tick seeded script, hashing every fixture **including Pixel Bar and Spiders**. Plus per-Vibe determinism and distinctness. | `GoldenRegressionTests`, `CatalogV1Tests` | [Verified] [Tests exist: 2 + 36] |
| **Studio** | Motion tab strip: Intensity · Washes · Movement · Lenses · Choreography. The Choreography card is **Spider-only**. Pixel Bar lives under Lenses. Rows are built from `MotionRows` helpers (one line per setting). | `MotionEngineControl*.cs` | [Verified] |
| **Profile persistence** | **None.** Profiles are code (catalog) plus in-memory Studio overrides. `ProfileValues` compares profiles by reflection, so a new field is compared automatically. No JSON serialisation exists in Show or UI. | `ProfileValues.cs` | [Verified] |
| **Catalog use** | `MotionProfiles.cs` holds 44 profiles; wash choreography appears in 9 definitions, Pixel Bar in 10, Spider lens animation in 21, Spider movement in 15, modulation in 10, **Spider choreography in 1**. | `Catalog/Profiles/MotionProfiles.cs` | [Verified] (occurrence counts) |

### 2.2 The capability questions you asked

| Can choreography… | Today | Detail |
|---|---|---|
| Coordinate multiple fixture types | **Partly.** Washes, bar and Spiders can all be authored in one `MotionProfile`, but each runs independently. | They are co-located in a profile, not coordinated. |
| Share one spatial progression | **No.** | Wash order is washes-only; bar order is zones-only; Spider path is lenses-only. No common coordinate. |
| Sync to beats, bars, phrases | **Beats and bars: yes. Phrases: no.** | Phrase indices exist in `BeatState` but `MusicalClock` does not expose them to Motion. |
| Evolve its own parameters over time | **Spiders only.** | Washes and bar run one fixed parameter set until the Vibe changes. Bar "M5 generative" is explicitly deferred in the Pixel Bar plan (§6, M5). |
| Introduce controlled randomness | **Yes, per fixture family.** | Bar stochastic orders (lazy-seeded sub-stream), Spider machine (engine stream). Washes: none. |
| Generate new sequences without a short loop | **Spiders yes; washes/bar no.** | Wash patterns are periodic in `n`; bar patterns periodic in 8 (or stochastic per step, which is noise, not composition). |
| Preserve a Vibe's recognisable identity | **Spiders: by pools. Others: trivially, because they never vary.** | No mechanism yet constrains *how far* variation may stray. |

### 2.3 What the existing parts can do toward the target experiences

Before proposing anything new, the honest ceiling of what exists:

| Target | Best existing approximation | Why it falls short |
|---|---|---|
| **Curtain wave** | Wash `Chase` over `[WL, WR]` + bar `Sequential` Width 2 Decay 3, both Timer 0.5 s | Washes cycle in 2 steps, bar in 8; the two clocks start on different ticks; no handoff WL→PB1 or PB8→WR. Reads as two animations that happen to coexist. |
| **Left answers right** | Modulation `Oscillate`/`Suppression` on `{WL, L1, L2}` and `{WR, R1, R2}` with Stage `Opposing` between pairs | **Works today** for washes (alternation by inverted waveform). Cannot include the bar's zones. This is the cheapest "conversation" and should be tried before building anything. |
| **Washes as foundation, bar as phrase** | Wash `AlternatingGroups` on BarSync 1; bar `Sequential` on Beat 1 | Possible, but the two are not guaranteed to share a downbeat (§2.4). |
| **Spider accent on phrase boundaries** | Nothing. Spider steps come from its own `StepClock`. | No phrase clock; no event hook. |
| **Breathing field** | Modulation `Oscillate` on all fixtures | **Works today.** Not spatial. |

### 2.4 Verified findings that change the design

**F1 — Private step clocks.** `MotionEngine` owns `_washClock`, `_choreographyClock`, per-scope lens `Counter`s, per-rule modulation `Counter`s, and `PixelBarRunner._clock`. Each is a separate `StepCounter` that began counting when *it* first ran. Two consumers authored with the same interval are not guaranteed to step on the same tick. [Verified]

**F2 — Beat counters are not bar-aligned.** `StepCounter.Advance` for beats counts `++_beatsSinceStep >= count` from whenever it started (or from the last re-lock). A "4 beats" consumer can therefore step on beat 2 of a bar. Bar consumers use `BarIndex` deltas and do land on bar changes. A layer on 4 beats and a layer on 1 bar can be offset by 0–3 beats. `BeatInBar` is available but unused. [Verified by reading; the offset itself is **not yet demonstrated by a test** — add one in M0.]

**F3 — Motion has no cross-fade and persistent state.** On a Vibe switch the profile pointer changes instantly while `MotionEngine` keeps its runners. The bar and Spider code handle "profile stopped authoring this" with explicit `Reset()` calls; any new runner must do the same. [Verified]

**F4 — Washes and bar express intensity through different channels.** A wash is dimmed by `Dimmer` (floor → Stage-composed level). The bar has one Stage-owned `Dimmer`; per-zone intensity is **colour scaling** toward the base. A wave crossing both is therefore two different mechanisms that must be made to *look* equal. [Verified]

**F5 — Stage owns the ceiling for each, and the bar has one number.** Motion may not exceed `min(Max, Ceiling)`. The bar's whole width shares that one ceiling. [Verified]

**F6 — Lazy sub-stream precedent.** `PixelBarRandom()` seeds a private `Random` from `_rng.Next()` on first stochastic use "so a profile that never uses one draws nothing, so the Spider choreography's seeded sequence is unchanged." This is the established way to add a random consumer without shifting goldens. [Verified]

**F7 — A cleaner determinism option exists.** `ShowDirector.Stream()` indexes by `_streams++`; the five existing streams are 0–4. Appending a **sixth** `Stream()` call after them leaves all five untouched. [Verified: only these five call sites exist.]

**F8 — Spider C is retired** (2026-10-25) but `MotionEngine` still carries a `Curtain` scope (7 references). The path model must not reuse the name "Curtain" for the new feature; it collides with `FixtureGroup.Curtain`. [Verified]

**F9 — The bar belongs to no `FixtureGroup`.** It is addressed by profile id. [Verified: `RigDefinition.cs:143-146`]

---

## 3. Architectural findings

**A1. A new engine is not needed; a new *shared coordinate* is.** The five-layer ownership model already says Motion owns "movement, spatial choreography and intensity modulation." What is missing is not a layer but a spatial abstraction *inside* Motion that more than one fixture family can sample.

**A2. The right abstraction is a one-dimensional path of nodes.** Both existing runners already reduce to this: `WashPatterns` is "positions 0..n−1 along the authored order"; `PixelBarPatterns` is "positions 0..7". A path is the union, with a node being either a whole fixture (wash) or one zone of the bar. Spiders are deliberately *not* path nodes (§4.5).

**A3. Precedent for "a record that takes over a scope".** `SpiderChoreography` already takes over the Spiders scope "leaving Spider C entirely to its own settings." A path that claims its listed washes and the bar follows an established pattern.

**A4. Precedent for the generative layer.** The Spider machine is the template: pools and ranges in settings, a plan fixed for an execution's life, regeneration at a boundary, seeded stream, templates = collapsed ranges. The Pixel Bar plan already specified the same shape for bar M5. One planner design should serve both and the path.

**A5. The clock needs two small additions, not a rewrite.** Expose phrase indices from `MusicalClock`; add a bar-aligned beat step. Both are additive; existing consumers keep their behaviour (and their golden hashes).

**A6. Boundary check against the layer rules.**

| Rule | How the proposal complies |
|---|---|
| Choreography generates no colours | Path picks only Primary/Secondary/Accent (as `WashColor` does today). |
| Cannot override Stage ceilings | Lit level = existing floor→composed formula; bar crest limited by the bar's Stage level. |
| Cannot activate Stage-disabled fixtures | Same guard as `ApplyWashChoreography` (`IsActive` check) and `ApplyPixelBar`. |
| Cannot trigger Effects | Path writes only `Dimmer`, `IsActive` (darken only), `SegmentColors`, `Color`. |
| Cannot change DMX addressing | Show never sees DMX. |
| Cannot add uncontrolled fixture movement | Path writes no `SpiderMotion`. Arms are untouched. |
| Prefer extending Motion over a new engine | Yes — one record, one runner, one pure pattern file, glue in `MotionEngine`. |

---

## 4. Proposed choreography model

*[Proposed] throughout this section.*

### 4.1 The path

```
PathChoreographySettings
  Nodes        : ordered list of PathNode(Fixture, Zone?)      // e.g. WL, Pixel Bar:0 … Pixel Bar:7, WR
  Gesture      : Wave | Converge | Diverge | Answer            // see §5; Wave is the only one in M1
  Direction    : Forward | Reverse | PingPong                  // reuses ProgressionMode
  Wrap         : bool                                          // Forward/Reverse wrap around vs stop-at-end (PingPong never wraps)
  Width        : 1..N      // nodes at full level
  Tail         : 0..N      // nodes of fade behind the head, in the direction of travel
  Motion       : Stepped | Smooth                              // reuses PixelBarMotion
  Timing       : Beat | BarSync | Timer (+ StepBeats/StepBars/StepSeconds)   // reuses MotionTimingMode, ChaseStepBeats
  Level        : Lit level model — see §4.3
  Colour       : ColourTravel — see §4.4
  Background   : Floor | Dark                                  // what an unlit node does
```

`PathNode.Zone` is null for a wash and 0–7 for the Pixel Bar. Fixture names are keys, as `WashChoreographySettings.Fixtures` already treats them. **The engine hard-codes no ordering**; the curtain order is a *preset* (like `WashPresets`), so a different physical layout is a data change.

### 4.2 One cursor, sampled by every node

A single continuous cursor `u ∈ [0, N)` advances from one `StepClock`, with sub-step progress (`_elapsed / interval`) exactly as `PixelBarRunner` computes it today. Each node's heat is a pure function of its distance behind the head:

```
heat(i) = Profile(distanceBehindHead(i, u, direction), Width, Tail)
```

This unifies what is currently three vocabularies:

| Today | In the path model |
|---|---|
| Wash `Chase` Size k | Width k, Tail 0, Stepped |
| Wash `IntensityWave` Size, Levels | Width 1, Tail = Size, Stepped, quantised |
| Bar `Width`, `Decay` | Width, Tail, Smooth or Stepped |
| Wash/bar `PingPong` | Direction PingPong (reuse `WashPatterns.Index`) |

`WashPatterns.Index` already implements Forward/Reverse/PingPong for cycles; it is reused for stepped mode. Smooth mode integrates `u += velocity·dt`, which is also what makes M3 speed changes continuous (§7.3).

### 4.3 Applying heat to two kinds of node

| Node kind | How heat is applied | Reuse |
|---|---|---|
| **Wash** | Level = `floor + heat·(composed − floor)` where `floor = min(Stage.MinIntensity, composed)`. `heat = 0` with `Background = Dark` → `Suppress`. | Copy of the existing branch in `ApplyWashChoreography` (extract to a shared helper — it is currently inline). |
| **Pixel Bar zone** | Heat goes into the bar's existing `Compose(base, heat, animationColour, strength)`. The Base layer is the "floor". | `PixelBarPatterns.Compose`, `AnimationColor`. |

Heat is the contract; the two applications are the only places that know about dimmers vs. colour. That keeps "Show thinks in intensity, not channels."

### 4.4 Colour travels independently of intensity

Two phases, one cursor each:

```
ColourTravel
  Mode      : Fixed(role) | Gradient(roleA, roleB[, roleC]) along the path | Alternate
  Rate      : multiple of the intensity cursor's speed (0 = static gradient, 1 = locked to head, 0.5 = half speed, negative = counter-travel)
```

A node's colour is the palette role selected at `colourPhase + i/N`. Only the three palette roles appear; the bar's Base already blends role anchors (`Mix`, HSV by default), so a node colour between two roles on a bar zone is a blend of palette roles, not a new hue. **Wash nodes are limited to the three discrete roles** (a wash cannot show a half-way colour without inventing one), so on washes the gradient quantises to the nearest role. [Proposed; the visual mismatch between a smooth bar gradient and a stepped wash colour is a risk — see R5.]

### 4.5 What is deliberately *not* on the path

| Excluded | Why |
|---|---|
| Spiders | They live on a different spatial axis (above, at the T-bars, with 16 lenses and mechanical arms). Forcing them onto a horizontal line would flatten what makes them distinct. They join through **events**, not nodes (§5, Layers). |
| Spot, lasers, haze | Not horizontal-wall light, or operator Effects. |
| Per-node colour generation | Violates the Color boundary. |

### 4.6 Takeover rules

When `PathChoreography` is set:

1. Washes it lists are removed from `WashChoreography`'s participant set. Other washes continue to obey `WashChoreography`.
2. The bar's `PixelBar.Animation` is not run; the bar's `Base` still draws and the path's heat composes over it.
3. If the profile stops authoring a path, the runner `Reset()`s (F3).

---

## 5. Creative vocabulary

The nine candidates, judged on whether they are **perceptually distinct** or **parameter variations**.

| Candidate | Verdict | Realisation |
|---|---|---|
| **Traveling Wave** | **Distinct. The core.** | Gesture `Wave`. |
| **Cascade** | *Variation.* Perceptually "a wave that accumulates". | The bar already has `Occupancy: Build/BuildRelease`; add the same to the path. One parameter, not a family. |
| **Orbit / Loop** | *Variation.* A closed path with Wrap is just a Forward wave. | `Wrap = true`. On the 10-node curtain it is also indistinguishable from Forward unless the head leaves one end and re-enters the other — which `Wrap` does. No separate gesture. |
| **Convergence / Divergence** | **Distinct.** Two heads moving in mirror toward/away from centre is a different *shape* from one head. | Gesture with symmetric fold, like the bar's `Mirror` (zones `i` and `7−i` together) generalised to the whole path; Reverse = convergence. One gesture, Direction chooses which. |
| **Breathing Field** | **Distinct, but already exists** as non-travelling modulation. | `Modulation.Oscillate` today. It is the degenerate wave with infinite wavelength. Optional later: per-node phase offset so breathing can lean into a wave. |
| **Call & Response** | **Distinct** (two voices, timing relation, different roles). | Gesture `Answer`: second head follows the first after a lag, in a different palette role. Reuses bar `Heads`/`Opposed` ideas. |
| **Rhythmic Layers** | **Distinct as an *experience*, but it is a composition rule, not a gesture.** | Needs a shared bar-aligned clock (A5, F2) and phrase events. Not a node pattern. |
| **Generative Composition** | **Not a family.** It is the planner that chooses among the others. | M3. |

**Result: four gestures and two cross-cutting capabilities.**

- Gestures: **Wave** · **Converge/Diverge** · **Answer** · **Breathe** (existing).
- Cross-cutting: **Layers** (shared timebase + events) · **Generative variation** (planner).

Cascade and Orbit are parameters of Wave. This is a smaller vocabulary than the brief's candidate table and each entry looks different on a wall — which is the test applied.

### 5.1 Example A — ten-position curtain wave

```
Nodes: WL, Pixel Bar:0 … Pixel Bar:7, WR            (N = 10)
Wave, Forward, Wrap, Width 2, Tail 3, Smooth, BarSync 1 (one trip per bar), Colour Gradient Primary→Accent Rate 0.5
```

Requirements mapped:

| Requirement | How |
|---|---|
| Forward / reverse / ping-pong / wrap | `Direction`, `Wrap` |
| Widths and tails | `Width`, `Tail` |
| Smooth vs stepped | `Motion` |
| Colour travels with the wave | `Colour.Rate = 1` |
| Intensity travels independently of colour | `Colour.Rate ≠ 1` (or 0: static gradient, moving brightness) |
| Beat / bar / timer | `Timing` |
| Spatially coherent | one cursor, one clock — structurally, not by coincidence |

### 5.2 Example B — spatial conversation

- *Cheap and available now:* left/right wash alternation via `Opposing` modulation (§2.3). **Try this first.**
- *With the path:* `Answer` — head A runs WL→PB, head B starts at PB and finishes at WR after a lag, different role. A "wash accent initiating a movement continued by the bar" is `Answer` with the first head's Width on the wash and a longer Tail on the bar.
- *Spiders:* "a complementary gesture" is the Spider choreography triggered at the path's Wrap/Reverse event (§5.3), not a node.

### 5.3 Example C — rhythmic layers

Three roles on three timebases that are **musically related by construction**:

| Layer | Role | Timebase |
|---|---|---|
| Washes | Foundation | Bar (downbeat-aligned) |
| Bar / path | Moving phrase | Beat or half-bar |
| Spiders | Accent | Phrase boundary, via an event |

Requires: (1) bar-aligned beat steps (fix F2); (2) `MusicalClock.PhraseFired`; (3) the path runner raising named events (`Wrapped`, `Reversed`, `SegmentStarted`) that `StepChoreography` can optionally use *instead of* its own `StepClock`. All additive. **M2.**

---

## 6. Room-specific design

### 6.1 Principle

Variety through *where* light is, not *how much*. The wave's amplitude should be modest and its path rich.

### 6.2 Intensity ownership across mismatched fixtures

- **[Assumption]** At the same nominal level the bar looks fainter than a wash (you observe the bar at 50% as "relatively faint" and the T-bar washes as overpowering). A path that assigns "heat 1.0" to both will look lopsided: the wave visibly *dies* when it enters the bar.
- **Motion cannot fix this by gaining the bar up** — Stage owns the ceiling (F5). The correct split:
  - **Stage** profiles for path Vibes set the bar's `Max` high (the bar is pleasant at high output) and the T-bar washes' `Max` low; the wave then crosses a visibly even range.
  - **Motion** applies only the shared heat.
  - If a per-family perceptual balance proves necessary, the right owner is Stage (a per-fixture `Max`), **not** a Motion gain. Proposed as a documented authoring rule, not new machinery.
- This makes the path's first real test partly a *Stage authoring* test. Plan for two profiles, not one.

### 6.3 Room Brightness Budget interaction — the pumping risk

**[Verified from code]** The budget is *one* scale over the whole rig, recomputed every tick from the composed output; it drops instantly and recovers over 0.25 s.

- A fixture's contribution is `weight × dimmer × luma`. With the default weights, one lit wash at full white counts **1.0**; one fully lit bar *zone* counts **2.0 / 8 = 0.25**.
- A wave that is on WL contributes ≈ 4× more estimated light than the same wave on one bar zone. If the budget is binding (the default max is 0.5 of the whole rig), the estimate falls as the head leaves WL and rises as it re-enters WR. The scale follows: **the whole room, including non-path fixtures, will dim and recover once per wave pass.**
- **[Assumption]** The weights are uncalibrated and appear inverted relative to your perception (bar weighted heaviest at 2.0, yet faint at 50%). They are *not to be trusted* for this analysis, and this plan does not change them.

Design responses (none requires touching the budget code in M1):

1. **Measure before you design.** M0/M1 adds a test that runs a seeded wave for one full cycle and reports `min/max BudgetScale` and `min/max Estimate`. Acceptance: the max/min estimate ratio across a cycle stays below a threshold chosen on the rig. [Proposed]
2. **Keep the wave below the budget.** If the Vibe's Stage `Max` values are such that the whole-rig estimate never reaches `MaxBrightness`, the scale stays at 1.0 and nothing pumps. This is the likely norm in a small room with a 0.5 default.
3. **Constant-power option (later, only if 1–2 fail).** Normalise heat so Σ(weight·level) across path nodes is constant (a wave that "hands over" brightness rather than adding/removing it). This is an authoring-time mathematical property of the pattern, not a budget change.
4. Do **not** exempt the path from the budget; it is show light, not an operator action.

### 6.4 Physical assumptions requiring tests (M0)

| # | Assumption | How to test | Cost |
|---|---|---|---|
| P1 | The logical order `WL → PB:0…7 → WR` matches **perceived** left→right. The spec says bar pixels are "left to right" (index 0 = left-most) but not from which side of the room, and `WL`'s "Left" is the Left T-bar. | Rig page: light only WL, then only `Pixel Bar` zone 0, then zone 7, then only WR. Sweep in that order. Note whether it reads as one direction. | 10 min |
| P2 | Spatial spacing is roughly uniform enough that one node per step reads as constant speed. The two washes are metres apart; the bar's eight zones are a short span. The wave may "hurry" through the bar and "stall" at the washes. | Run a Timer 0.5 s Smooth wave; watch. | 10 min |
| P3 | At comparable Stage `Max`, wash and bar brightness are close enough to read as one object. | Set bar `Max` 100 %, washes 40–60 %, compare. Choose the ratio. | 15 min |
| P4 | A wave on wall washes (side walls, uplit) and a wave on the bar (curtain) read as one *path* rather than three surfaces. | Visual. If not, a Tail long enough to overlap WL and PB:0 fixes it. | 10 min |
| P5 | The bar at high output through the sheer is the intended ambient curtain glow, so its "off" state in a wave is Floor rather than Dark. | Compare Background Floor vs Dark. | 5 min |
| P6 | RGB balance of wash vs bar (fixtures not yet calibrated) will make the same palette role look different on each. | Show Primary on both. Accept or note per-fixture bias for Stage. | 5 min |

If P1 fails, the fix is data (reverse the bar's zone order in the preset), **not** code. If P2 fails, add per-node `Span` (a node can be 1 or 2 units wide) — see U3.

---

## 7. Generative variation

### 7.1 Principle

A Vibe is a *framework*. The planner moves inside it and returns to it.

### 7.2 Planner

*[Proposed]* modelled on `SpiderChoreographyMachine` and the deferred bar M5.

```
PathVariationSettings                 // null = no variation; the path plays exactly as authored (M1 behaviour)
  Home           : the authored PathChoreographySettings (the identity)
  Directions     : pool            // empty = Home only
  Widths         : range
  Tails          : range
  SpeedFactors   : pool (e.g. 0.5, 1, 2)         // multiples of Home speed
  Gestures       : pool            // only those compatible with the node set
  ColourRates    : pool
  Pauses         : probability + length in beats/bars
  SegmentBars    : 4 | 8           // segment length, on the phrase grid
  ChangeBudget   : 1..3            // max dimensions that differ from the previous segment
  HomeBias       : 0..1            // chance a segment returns to Home exactly
  Accents        : pool of events (e.g. "flash" a node on a phrase boundary)
```

**Segment** = one planned parameter set held for `SegmentBars` bars. Rules:

| Rule | Purpose |
|---|---|
| **Change budget.** A new segment may differ from the previous in at most `ChangeBudget` dimensions. | The identity-preserving rule. Prevents "six different Vibes in a row". |
| **No immediate repeat** of the previous segment's full signature. | Avoids stasis. |
| **Home bias.** Every few segments, return to Home. | Gives the room a recognisable "chorus". |
| **Pause limits.** At most one pause per N segments; pause lengths bounded. | Pause = intentional silence, not a stall. |
| **Boundary-only change.** Parameters change only at a phrase boundary. | Musical alignment; no change mid-gesture. |
| **Never interrupt.** Like the Spider machine's Release, a segment completes. | Same discipline. |
| **Compatibility table.** Disallowed combos listed in one place (e.g. `PingPong + Wrap`, Converge needs even N). | Same role as `PixelBarPatterns.Normalize`: the single place a rule lives. |

### 7.3 Continuity

- **Position is integrated, not computed from time.** `u += v·dt` with `v` changing only at a segment boundary. A tempo change or speed-factor change then never teleports the head. (Stepped mode: change the interval; the next step lands on the new grid.)
- **Width/Tail** change eased over one step.
- **Colour rate** change applied by shifting phase to preserve the current colour at the head.

### 7.4 The worked example from the brief

A "Traveling Wave" Vibe, `ChangeBudget = 1`, `SegmentBars = 8`:

| Seg | Planned change from previous | Result |
|---|---|---|
| 1 | Home | Slow L→R wave |
| 2 | Direction | R→L |
| 3 | Width + Tail (2 dims) | Wider, longer-tailed |
| 4 | Gesture | Ping-pong |
| 5 | Pause | 4-beat rest, then resume |
| 6 | ColourRate | Same wave, different colour relationship |

All six are one Vibe. A 15-minute set at 124 BPM is ≈ 465 bars ≈ 58 eight-bar segments. With about 4 directions × 3 widths × 3 tails × 3 speeds × 3 colour rates ≈ 324 states, a one-or-two-dimension walk with no-repeat gives hundreds of distinct segments before any state recurs — the loop length exceeds the session.

### 7.5 Determinism

- Planner draws from its own `Random`.
- **Preferred:** append a sixth `Stream()` in `ShowDirector` after the existing five (F7). Zero effect on the existing five streams, hence zero effect on goldens.
- **Fallback:** lazy-seed from `_rng.Next()` on first use (F6).
- The planner must draw *nothing* until a profile with `PathVariation` actually runs, so every existing Vibe's output stays byte-identical.
- Plans are a pure function of `(seed, segment index)` so tests can assert a whole sequence.

### 7.6 Phrase source

`MusicalClock` gains `Phrase4Index`/`Phrase8Index`-derived `PhraseFired(n)`. Unlocked: fall back to a bar `StepCounter` at 4×/8× (already supported). **Locked-vs-unlocked alignment:** when lock returns, restart the segment count from here (the same rule `StepCounter` already applies).

---

## 8. Technical assessment

Ratings: value = creative value; risk = regression/complexity. L / M / H.

### 8.1 Shared path (M1)

| Item | Detail |
|---|---|
| 1. Experience | One wave crosses wall, curtain, wall. |
| 2. Reuse | `StepClock`, `WashPatterns.Index`, floor→composed formula, `Suppress`, `Compose`, `Normalize` pattern, `PixelBarMotion`, `ProgressionMode`, `MotionTimingMode`. |
| 3. Missing | `PathChoreographySettings`, `PathNode`, `PathPatterns` (pure), `PathRunner` (state), 40-line glue, shared wash-level helper (extract). |
| 4. Smallest change | Optional record on `MotionProfile`. Null ⇒ unchanged. No other model changes. |
| 5. State/determinism | One runner, position `u`, step. No random. `Reset()` when path absent. |
| 6. Tests | See §10. |
| 7. Studio | None in M1 (profile picker only). |
| 8. Value | **H** — it is the headline capability. |
| 9. Risk | **L–M.** Additive; goldens unchanged by construction; main risk is P1–P3 (physical), not code. |

### 8.2 Clock additions (M2 prerequisite, can land in M1)

| Item | Detail |
|---|---|
| Missing | `MusicalClock.Phrase*`; bar-aligned beat step using `BeatInBar`. |
| Risk | **M.** Touches the clock every consumer reads. Must be additive: a new method, existing `StepCounter.Advance` untouched. Fixing F2 *in place* would change existing steps and therefore goldens — **do not**; add `AlignedAdvance` and opt new consumers in. |
| Tests | New tests for alignment; existing `MusicalSteppingTests` (15) and goldens must still pass unmodified. |

### 8.3 Answer / Converge gestures (M2)

Value **M–H**, risk **L** (pure functions of the cursor), Studio cost low (a gesture picker).

### 8.4 Layers (M2)

Value **H**, risk **M** (Spider machine would read an optional external trigger; must keep behaviour byte-identical when absent).

### 8.5 Generative planner (M3)

| Item | Detail |
|---|---|
| Missing | `PathVariationSettings`, `PathPlanner` (a machine like the Spider one), compatibility table, phrase source. |
| State | Plan, segment index, `u`, velocity, easing state. |
| Tests | Seeded determinism; pools respected (nothing outside is ever chosen); change-budget respected; no immediate repeat; home bias statistically; continuity (no jump in `u` across a segment boundary); no draws when variation is null (goldens); a 15-minute soak that asserts no output frame is invalid. |
| Value | **H** (this is what removes DJ intervention). |
| Risk | **M.** Randomness is where identity gets lost; mitigated by the change budget. |

### 8.6 Studio (M4)

See §11. Value **H** (without it the feature is invisible), risk **M** (UI volume).

### 8.7 Cross-cutting concerns

| Concern | Assessment |
|---|---|
| **Seeded stream & goldens** | Safe if (a) every new field is optional/null on all 44 existing profiles and (b) no draw occurs for null variation. Sixth-stream approach is strictly safer than lazy-seed. |
| **Profile serialisation/editing** | Nothing persists to disk [Verified]. `ProfileValues` compares by reflection, so a new record needs no comparer. Lists must be value-comparable — they are handled in order. Studio must rebuild the record on edit as it does for the existing ones. |
| **Timing continuity** | Integrated position (§7.3); `Reset()` rules (F3). |
| **Vibe handover** | Motion is not cross-faded (F3). A path Vibe → non-path Vibe stops the path instantly; the bar's Base and Stage's colours remain. Recommend: no cross-fade in M1; evaluate the visual seam on the rig (U5). |
| **Stage & Transition** | Path reads Stage per tick like wash choreography does, so Stage-cadence changes and blends are already handled. Transition needs no change. |
| **Real-time performance** | O(N) per tick, N = 10. Negligible. No allocation beyond what `PixelBarRunner` already does (reuse arrays). |

---

## 9. Roadmap

**Recommended order is yours, M1 → M4, with an M0 gate in front and the clock additions pulled into M1.**

### M0 — Physical checks and cheap wins (≈ half a day, no code)

1. Run P1–P6 (§6.4).
2. Try the **existing** left/right wash alternation via `Opposing` modulation (§2.3) and judge whether Example B's cheap form is already enough in places.
3. Record the observed Stage `Max` balance for wash vs bar (P3).

*Exit:* confirmed (or corrected) node order; chosen default wash/bar balance; decision on U3.

### M1 — Coordinated spatial choreography (first implementation)

Scope: the Wave gesture on the ten-node curtain path. §12 gives the smallest viable slice.

### M2 — Reusable families

Generalise **only what M1 proves**: Converge/Diverge, Answer, `Occupancy` (cascade), phrase events + bar-aligned steps, path events consumed by the Spider choreography (Layers). Extract the shared "heat → wash level" helper if M1 left it duplicated.

### M3 — Controlled generative variation

`PathVariationSettings` + `PathPlanner`, phrase clock, sixth seeded stream. Then, only if the same planner shape fits, fold in the deferred bar M5 so there is one planner, not two.

### M4 — Studio authoring and preview

Target selector extended to **Spiders | Curtain Path**, a gesture picker, a live path strip, a Variation control. Detail in §11. (A minimal read-only path strip should arrive in M1 or M2 for tuning; it is cheap and removes guesswork.)

**Why not another order.** Generative variation (M3) before the shared path (M1) would multiply parameters before a coordinate system exists. Studio (M4) before the model settles would be redone. The only change recommended is M0, because three of the biggest risks (P1, P3, budget pumping) are physical.

---

## 10. Testing requirements

Applied per milestone; M1's list is the acceptance bar for the first slice.

| Test | Asserts |
|---|---|
| `PathPatterns` pure | For N = 10, every Direction × Wrap × Width × Tail × Motion produces heats in [0,1]; Forward reaches every node once per cycle; PingPong period = 2(N−1); Reverse is Forward mirrored. |
| Spatial coherence | At every step the head's position in node units is the *same number* for the wash node and bar-zone readings (single-cursor property). The key regression the feature exists for. |
| Stage guards | Disabled wash never lit; no wash level above its Stage-composed level; no wash below Stage Min unless `Dark`; bar never above its Stage level. |
| Takeover | Path-claimed washes ignored by `WashChoreography`; unclaimed washes unaffected; bar Base unaffected; `PixelBar.Animation` not run while a path is set. |
| Reset | Removing the path resets the runner; re-adding starts at step 0 (like the bar). |
| Timing | Beat, BarSync, Timer; lock loss continues at last tempo (reuse `MusicalSteppingTests` helpers). |
| Determinism | Same seed ⇒ same output; **zero draws** from any stream. |
| Golden | All 32 Vibe hashes unchanged (no Vibe sets the new field). |
| Budget probe | One wave cycle: record `Estimate`, `BudgetScale` min/max. Informational in M1, asserted in M3. |
| Preview | The path appears in `RigFrame` for washes and bar (nothing preview-specific is needed — canonical source is `RigFrame`). |

M3 adds the planner tests in §8.5.

---

## 11. Studio authoring proposal

**Does the current interface accommodate the extension?** Yes, with one structural change. The Choreography tab is Spider-only today; Lenses already has a *target selector* (the Pixel Bar panel is selected there). Reusing that idiom for Choreography avoids adding a sixth tab (the five-tab structure is a stated principle).

```
Motion → Choreography
  Target:  [ Spiders ]  [ Curtain Path ]            ← existing selector idiom

Curtain Path
  Preset  [ Curtain wave ▾ ]            (path + gesture presets, like WashPresets)
  ┌ Path strip ───────────────────────────────┐
  │ WL  ▪ ▪ ▪ ▪ ▪ ▪ ▪ ▪  WR   (live heat)   │   read-only, driven by a PathDiagnostics snapshot
  └───────────────────────────────────────────┘
  Gesture  [Wave][Converge][Answer]
  Direction [→][←][⇄]   Wrap ☐
  Width ──●─   Tail ──●─
  Motion [Stepped][Smooth]
  Timing [Beat][Bar][Timer]  + interval
  Colour  [Fixed][Gradient]  travel ──●─
  Variation [Off][Gentle][Wide]   ▸ Pools (expander)
```

Principles:

1. **Eight visible controls by default.** Everything else is behind the Variation expander or inherited from the preset.
2. **Reuse `MotionRows`** (one line per setting). No new UI infrastructure.
3. **Path strip is the preview.** Diagnostic payload (suffix `Diagnostics` per naming rules); not a second animation, it reads the same runner state that drove the rig.
4. **Variation presets, not 12 sliders.** Gentle = ChangeBudget 1, narrow pools, strong HomeBias. Wide = ChangeBudget 2, full pools. Raw pools in an expander.
5. **Preview** continues to be the Stage `RigFrame`; the strip supplements it.

---

## 12. Smallest viable first implementation (for review)

**Goal.** Prove that one wave can cross WL → bar → WR as a single coherent object, on the rig and in the preview, with zero change to any existing Vibe.

**In scope**

| # | Piece | Notes |
|---|---|---|
| 1 | `PathNode`, `PathChoreographySettings` (Wave only), optional `MotionProfile.PathChoreography` | Nodes, Direction, Wrap, Width, Tail, Motion, Timing, Colour (Fixed role and Gradient with Rate), Background |
| 2 | `PathPatterns` (pure) | Heat from `(N, u, direction, wrap, width, tail, smooth)`; unit-testable alone |
| 3 | `PathRunner` | One `StepClock`, `u`, sub-step progress, `Reset()` |
| 4 | `MotionEngine.ApplyPath` | ~40 lines: resolve nodes → run → apply to washes (floor→composed / Suppress) and bar (`Compose` over Base). Washes it claims removed from `ApplyWashChoreography` participants; `PixelBar.Animation` skipped while set |
| 5 | Shared wash-level helper | Extract the inline floor→composed branch so wash chase and path share it (no duplicated logic) |
| 6 | **Three new Motion profiles** (e.g. forward-wrap, ping-pong, wide-tail) | **Not bound to any Vibe.** Selectable as a Studio Motion override so you can see them on the rig. The 32-Vibe catalog is untouched |
| 7 | Tests per §10 (M1 rows) | |
| 8 | A one-cycle budget probe | Informational |

**Out of scope for the first slice:** generative planner, phrase clock, Converge/Answer, Spider events, Studio path card, any change to existing profiles/Vibes/Stage/Budget, any change to `StepCounter` semantics.

**Why this slice.**

- It exercises the one structural question (shared coordinate across two intensity mechanisms) and nothing else.
- It adds **no randomness**, so determinism and goldens are trivially preserved.
- It is entirely additive: all 44 existing profiles leave the new field null.
- It is reviewable on the rig the same day (via the Motion override picker) and in the preview with no new UI.

**Estimated size:** two new engine files, one model addition, ~40 lines of glue, one small extraction, one test file. Smaller than the Pixel Bar M2.

**Stop point.** Hardware review of P1–P6 and the budget probe; then decide M2 scope from what was seen.

---

## 13. Risks

| # | Risk | Likelihood | Mitigation |
|---|---|---|---|
| R1 | Logical order is wrong or mirrored on the real rig | M | M0 P1; fix is preset data |
| R2 | Wave dies or looks lopsided at the wash↔bar boundary | H | Stage-side balance (§6.2); long enough Tail to overlap |
| R3 | Budget pumping dims the whole room per pass | M (if budget binds) | Probe in M1; keep Stage Max below the cap; constant-power as last resort |
| R4 | Refactoring the wash level formula shifts existing wash output and breaks goldens | L | Extract with no behavioural change; run goldens before and after |
| R5 | Bar's smooth gradient vs. washes' stepped three-role colour reads as two systems | M | Quantise bar to the same roles as an option; judge on rig |
| R6 | Generative variation drifts off-identity | M | Change budget, Home bias, pools |
| R7 | Planner and Spider machine both draw from `_rng`, coupling their sequences | L | Dedicated sixth stream (F7) |
| R8 | Clock changes break existing step timing | M | Additive API only; never modify `Advance` |
| R9 | Instant Motion switch on Vibe change leaves a visible seam | M | Evaluate on the rig; a short wave fade is a possible M2 item, not assumed |
| R10 | Studio grows too many controls | M | Eight visible controls rule; presets |

---

## 14. Unresolved decisions

| # | Decision | Options | Recommendation |
|---|---|---|---|
| U1 | Name of the new field | `PathChoreography` · `SpatialChoreography` | `PathChoreography`. Avoid "Curtain" (F8). |
| U2 | Skipped (Stage-disabled) nodes | Compact the path (like wash chase) · leave a gap | **Compact** for washes; the bar's zones never skip. Confirm on rig. |
| U3 | Non-uniform spacing | Uniform nodes · per-node `Span` | Start uniform; add `Span` only if P2 fails. |
| U4 | Bar-aligned beat steps | New `AlignedAdvance` · fix `Advance` | New method only (R8). |
| U5 | Vibe-handover seam | Instant · short fade | Instant in M1; revisit after seeing it. |
| U6 | Does the planner serve both the path and the bar's M5? | One shared planner · two | One, if M3 shows the fit. |
| U7 | Do Spiders ever join the path? | Events only · lens nodes | Events only. |
| U8 | Budget weights | Leave · recalibrate | **Out of scope here;** measure first, calibrate on the rig separately. |
| U9 | Where do path presets live | `Catalog/PathPresets.cs` (like `WashPresets`) | Yes. |

---

## 15. Distinguishing current, proposed and unknown

| | Current [Verified] | Proposed | Needs physical test |
|---|---|---|---|
| Shared clock/step primitives | ✔ | — | — |
| Phrase indices published by Audio | ✔ | exposed to Motion | — |
| Private per-consumer clocks | ✔ | shared cursor | — |
| Bar-aligned beat steps | ✘ (F2) | additive method | — |
| Cross-fixture shared coordinate | ✘ | `PathChoreography` | P1, P2 |
| Generative wash/bar variation | ✘ | planner | — |
| Generative Spider variation | ✔ | unchanged | — |
| Motion cross-fade on handover | ✘ | not planned | R9 |
| Even wash/bar brightness | — | Stage authoring rule | P3 |
| Budget stable under a travelling wave | — | probe in M1 | yes |
| Logical order matches the room | — | preset data | P1 |
