# Aurora — Creative Composition P0: Measurement & Baseline Results

**Status:** P0 complete. A headless measurement harness exists; 135 runs of 16 simulated minutes were measured. **No Composition Director was built, no production code, Vibe, profile, catalog entry or golden was changed.**
**Baseline:** commit `3134d67` / tag `aurora-pre-composition-director`. **Companion:** `Aurora-Creative-Composition-Architecture.md` (the design this tests).
**Reproducible:** every number below regenerates from the commands in §1.4; runs are bit-for-bit deterministic per seed (§1.5).

> **Note (2026-11-02):** measurements are historical and unchanged; they were independently reproduced at consolidation (see the Implementation Baseline). The §9 recommendation is refined by the Supplemental Review in `Aurora-Show-Architecture-Review.md`.

**Evidence labels.** **[Measured]** from the harness. **[Code]** verified by reading the source. **[Hypothesis]** needs the rig. All thresholds are **provisional placeholders** until calibrated against a person in the room (§8).

---

## 0. Summary

1. **Most of the "static" feel of the existing ambient Vibes is authoring, not engine capability.** Using only existing engine features, a fixed-profile WL/WR Sunset control reaches **76 %** of sliding 20 s windows above the provisional change threshold, against **28 %** for Immersive Glow and **24 %** for Living Gradient — with zero constraint violations, zero snaps, no Effects. **[Measured]** The levers were hue-step size and colour cadence, both already profile fields.
2. **That change is bought with a calm-vs-lively trade-off that one dial controls.** Coverage rises 44 → 61 → 80 → 99 % as the per-second change p95 rises 0.19 → 0.22 → 0.50 → 0.60. Where "calm" ends is unmeasurable until the proxy is calibrated. **[Measured, threshold-dependent]**
3. **P0 found one real cross-engine gap, and it is not variety:** with Stage's levels fixed, total luminance wanders **≈ 7×** (max/min) over a run because Color walks the hue wheel and a blue is far dimmer than a green by luminance; Stage does not know the palette. This holds for Immersive Glow too. **[Measured; mechanism Code; whether it is *noticed* is a Hypothesis.]**
4. **The existing Sunset ambient Vibes ignore the music completely** (Timer-mode Transition and Timer Motion); the one music-aware Sunset Vibe is *static in silence* (0 % coverage, 880 s without a notable change). **[Measured + Code]**
5. **The path choreography repeats a short loop** (dominant period 5–23 s) and its "Dark" background hard-cuts the washes (1,800–16,100 snap ticks per run). **[Measured + Code]**
6. **P0 does not demonstrate a deficiency that *only* a Composition Director can fix** for the 20-second goal. It shows where a Director might add value (relationship *kinds*, luminance coordination, long-form shape) and that the cheaper question to answer first is the luminance gap. Recommendation in §9: **no-go on the full Director for now; go on three small follow-ups.**

---

## 1. Harness

### 1.1 Design
Headless, deterministic, reusing the **real `ShowDirector`** and its `RigIntent`; no separate lighting simulation. It lives in the **test project** (`Aurora.Show.Tests/Measurement/`) because Show's types are `internal` and that project already has access; nothing in a production assembly changed.

| File | Role |
|---|---|
| `Perceptual.cs` | sRGB→linear, OKLab, ΔE, CIE L\*, Rec.709 luma, hue helpers |
| `SyntheticAudio.cs` | five closed-form audio conditions (pure functions of time) |
| `Recording.cs` | `Scenario`, `RunRecord`, `Recorder.Run`: drives the director tick by tick, captures per-unit output, runs compliance/continuity counters |
| `Analysis.cs` | the frame-pair proxy, sliding 20 s windows, and every summary metric |
| `Scenarios.cs` | catalog references, path references, and the fixed-profile control candidates |
| `P0Runner.cs` | opt-in experiment: determinism check, control screening, 135-run matrix, report files |
| `MeasurementTests.cs` | 21 tests of the instruments themselves |

### 1.2 What is captured
Every tick (25 ms, 40 Hz) the composed `RigIntent` is read; per **measured unit** (6 washes, Spot, 2 Spiders, **8 Pixel Bar zones** = 17 units) the harness derives linear luminance Y (Rec.709 luma of the output colour × master dimmer) and the OKLab of the undimmed colour. Every 0.25 s it stores a sample (4 Hz) plus each layer's **blend progress**, `HandoverActive`, the live palette's hues (`GetCurrentPalette`), and the budget model's room estimate (**default, uncalibrated weights**). Per tick it counts continuity snaps and compliance. A run is 960 s; **the first 60 s are discarded** (the override-based setup forces one blend at start), leaving 900 s (15 min) analysed. Samples, ≈ 3,840 × 17 units, are preallocated; a 960 s run takes ≈ 0.5 s of wall time. The harness only *reads* (`Tick`, `BuildStatus`, `GetCurrentPalette`); a test proves a director that is also observed composes tick-for-tick the same output as one that is not.

### 1.3 Audio conditions (synthetic — **not music**)
| Condition | Snapshot |
|---|---|
| **None** | `null`, as with no audio device |
| **Silent** | `Quiet.IsSilent`/`IsQuiet`, no rhythm |
| **Steady120** | perfect lock: `Stable`, `Locked`, 120 BPM, beat phase, `BeatInBar` 1–4, bar and phrase indices from the beat count, mid energy |
| **LockLostRegained** | Steady120 for 240 s, no rhythm for 60 s, relocked at a new phase with the bar count restarting, repeating every 300 s |
| **VariableEnergy** | locked, tempo drifting 118–126 BPM (closed-form integral), energy on a 90 s wave plus a 7 s build-and-drop each 60 s |

They exercise the code paths that read audio. They say nothing about a real tracker's jitter, real transients, or how music is perceived. **Note:** 120 BPM equals the engine's no-lock default tempo (0.5 s a beat), so "Steady120" and "None" are indistinguishable for anything that falls back to the default; VariableEnergy is what separates them.

### 1.4 How to run
```
dotnet test Aurora.Show.Tests --filter FullyQualifiedName~MeasurementTests          # the instruments (21 tests, < 1 s)
set AURORA_P0=1                                                                       # opt in (bash: AURORA_P0=1 …)
dotnet test Aurora.Show.Tests --filter FullyQualifiedName~P0Runner --logger "console;verbosity=detailed"   # ≈ 2.5 min
```
Raw output goes to `artifacts/p0/` at the repository root (`screening.md`, `matrix.md`, `audio.md`, `runs.json`, `timeline-A|B.csv|.txt`, `log.txt`), **git-ignored** (a new `artifacts/` entry in `.gitignore`, alongside `Specs/Screenshots/`). Without `AURORA_P0=1` the runner test returns immediately.

### 1.5 Determinism and non-interference **[Measured]**
Seed 1 run twice: identical hash (`543924eed48b98e2`); seed 2: different. Runs reproduce exactly. Scenarios are installed only through `SetVibeFromAnyPhase` and `SetProfileOverrides`.

---

## 2. Scenarios

| Id | Scenario | What it is |
|---|---|---|
| **A** | Immersive Glow | Catalog Vibe, unchanged (six washes + bar, `Meander` cadence, Slow Analogous, no Motion) |
| **B** | Fixed-profile WL/WR control | Experimental, non-catalog; see §5. Installed as five overrides; not in a draft slot |
| **B2** | Control + music breath | B with the music-reactive breath instead of the incommensurate one |
| **C1** | Living Gradient | Catalog Vibe, unchanged — Pixel Bar reference |
| **C2** | Curtain Serenity | Catalog Vibe, unchanged — Pixel Bar / curated-palette reference |
| **E1** | Musical Undercurrent | Catalog Vibe, unchanged — the Sunset Vibe closest to music-responsive |
| **D1** | Path wave WL → PB → WR | M1 *Curtain Wave Forward* (10 nodes, smooth, gradient) on Curtain Field |
| **D2** | Path converge (bar only) | M2 Converge over the Pixel Bar alone (4 rings) |
| **D3** | Path wave, beat-driven | M1 *Curtain Wave Rhythmic* (one hop per beat) |

Each runs under 5 audio conditions × 3 seeds = 135 runs. Seed-to-seed spread of the headline measure: A 26–32 %, B 74–80 %, C2 36–49 %, E1 38–46 %, paths 100 %.

---

## 3. Measurement definitions

All are computed from the recorded composed output. **Thresholds are placeholders.**

| Dimension | Measure |
|---|---|
| **Colour difference** | OKLab distance between a fixture's undimmed colour at two times, weighted by the smaller of the two luminances, for units lit in both; **1.0 ≈ 0.06**, the ΔE of a 30° hue step at mid chroma (2·0.12·sin 15°) |
| **Brightness difference** | mean per-fixture \|ΔL\*\| over units lit in either frame; **1.0 ≈ 4 L\*** |
| **Spatial redistribution** | ½ Σ \|share₁ − share₂\| of luminance shares; **1.0 ≈ 0.15** |
| **Motion variation** | peak-to-peak of total luminance within the window relative to its mean; **1.0 ≈ 0.20** |
| **Glance score** *S* | max of the four normalised components for the frames 20 s apart; "changed" ⇔ *S* ≥ 1 |
| **Watcher score** | the same, but the worst intermediate frame (someone watching, not glancing) |
| **Coverage** | % of sliding 20 s windows (stride 0.25 s) with *S* ≥ 1; also ≥ 0.5 and ≥ 2 to show threshold sensitivity |
| **Longest low interval** | longest run of consecutive window starts with *S* < 1 |
| **Blend runs** | runs of `ColorTransitionProgress` / `StageTransitionProgress` > 0: count, mean length, mean start-to-start cadence |
| **Moving / still** | one-second change below 5 % of threshold = still; longest still run |
| **Dominant period** | strongest autocorrelation peak of the detrended total luminance, 3–60 s (0 if < 0.3) |
| **Variety** | 10 s slices → discrete signature (hue 30° bucket, chroma, top-two hue separation, level, participation); distinct signatures at 5/10/15 min; repeat within the last 6; revisit fraction (slice nearly identical, by *S* < 0.5, to one ≥ 60 s earlier) |
| **Continuity** | a **snap tick**: a tick where any unit's lightness changes > 4 L\* or its colour > 0.02 ΔE; and max single-tick ΔL\* |
| **Compliance** | forbidden-fixture-active ticks, Effects ticks (laser, UV, strobe, haze pump, active effect set), forced-blend samples, max dimmer, room estimate |

---

## 4. Results

*Mean of 3 seeds. Timer-driven scenarios are identical across audio conditions (§4.4), so the table is Steady120.*

### 4.1 Comparative table

| | **A** Immersive Glow | **B** WL/WR control | **C1** Living Gradient | **C2** Curtain Serenity | **E1** Musical Undercurrent | **D1** path wave | **D2** converge | **D3** beat wave |
|---|---|---|---|---|---|---|---|---|
| **Colour** hue travel °/min | 27 | 108 | 28 | 77 | 132 | 428 | 515 | 340 |
| chroma std | 0.036 | 0.033 | 0.009 | 0.026 | 0.013 | 0.033 | 0.028 | 0.033 |
| WL/WR-style role separation mean (std) ° | 30 (9) | 26 (13) | 26 (19) | 0 (0) | 36 (39) | 9 (7) | 28 (13) | 13 (10) |
| **Brightness** L\* change /s | 0.20 | 0.52 | 0.10 | 0.78 | 0.42 | 9.5 | 13.7 | 7.0 |
| total-luminance max / min | 6.9 | 7.0 | 2.7 | 12.2 | 2.7 | 10.0 | 6.6 | 10.9 |
| L\* range (p5–p95) | 60.6 | 30.7 | 36.8 | 75.5 | 31.9 | 47.4 | 41.3 | 43.2 |
| room estimate max (default weights) | 0.126 | 0.042 | 0.082 | 0.091 | 0.126 | 0.065 | 0.069 | 0.053 |
| **Spatial** active units (mean) | 14.0 | 2.0 | 10.0 | 10.0 | 14.0 | 5.7 | 9.0 | 3.0 |
| emphasis changes /min | 0.5 | 0.9 | 0.5 | 0.0 | 1.2 | 42.9 | 11.6 | 100.4 |
| **Motion** ripple (10 s) | 0.05 | 0.22 | 0.03 | 0.18 | 0.08 | 0.74 | 0.47 | 0.90 |
| dominant period s | 29 | none | 41 | none | none | 8 | 23 | 5 |
| **Transition** colour cadence / blend s | 46 / 14 | 37 / 14 | 43 / 16 | 65 / 18 | 58 / 8 | 45 / 13 | 45 / 13 | 45 / 13 |
| stage cadence / blend s | 124 / 19 | 81 / 16 | 166 / 19 | 124 / 19 | 39 / 8 | 122 / 20 | 122 / 20 | 122 / 20 |
| moving % / longest still s | 29 / 112 | 80 / 7 | 34 / 77 | 24 / 155 | 89 / 4 | 100 / 0 | 100 / 0 | 100 / 0 |
| **Repetition** distinct signatures @15 min (of 90) | 42 | 37 | 35 | 21 | 55 | 70 | 74 | 23 |
| revisit % | 2 | 12 | 18 | 64 | 0 | 13 | 9 | 14 |
| **20 s change coverage** *S* ≥ 1 | **28 %** | **76 %** | 24 % | 41 % | 43 % | 100 % | 100 % | 100 % |
| ≥ 0.5 / ≥ 2 | 54 / 5 | 94 / 50 | 54 / 1 | 49 / 36 | 76 / 4 | 100 / 100 | 100 / 94 | 100 / 100 |
| watcher ≥ 1 | 28 | 76 | 24 | 41 | 46 | 100 | 100 | 100 |
| longest low interval s | 140 | 23 | 148 | 83 | 70 | 0 | 0 | 0 |
| driven by (colour / light / space / ripple, % of windows ≥ 1) | 26 / 12 / 0 / 19 | 71 / 48 / 15 / 58 | 24 / 11 / 2 / 3 | 39 / 29 / 0 / 36 | 41 / 16 / 8 / 14 | 44 / 100 / 100 / 100 | 59 / 96 / 81 / 100 | 22 / 9 / 1 / 100 |
| **Continuity** snap ticks (of 36,000) / max tick ΔL\* | **0** / 0.03 | **0** / 0.08 | 0 / 0.02 | 0 / 0.18 | 0 / 0.18 | **11,765** / 53.7 | **16,143** / 52.4 | **1,800** / 53.8 |
| **Compliance** forbidden / Effects / forced blends | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 | 0 / 0 / 0 |
| max dimmer | 0.31 | **0.32 (cap 0.32)** | 0.34 | 0.42 | 0.26 | 0.34 | 0.34 | 0.34 |

(For A, C and E the "role separation" is between the two brightest lit units, not WL/WR specifically.)

### 4.2 Representative timelines (one row per 20 s; seed 1, Steady120; `▓▓` = a blend is running)

```
A  Immersive Glow                                     B  Fixed-profile control
 t(s) pal. hue P/S   totalY colour stage  glance       t(s) pal. hue P/S   totalY colour stage  glance
  60  14° / 44°      0.656   ▓▓    ··    0.47 ████       60  113° / 143°    0.265   ··    ··    0.90 ███████
  80  19° / 49°      0.724   ··    ··    0.77 ██████     80  128° / 158°    0.262   ▓▓    ▓▓    1.85 ███████████████
 100  26° / 56°      0.838   ▓▓    ··    1.19 █████████  100  153° / 183°    0.261   ··    ··    4.11 ████████████████████
 120  32° / 62°      1.067   ··    ▓▓    0.64 █████      120  189° / 219°    0.105   ▓▓    ··    2.72 ████████████████████
 140  33° / 63°      1.215   ▓▓    ··    1.31 ██████████ 140  195° / 225°    0.127   ··    ▓▓    5.77 ████████████████████
 160  46° / 76°      1.551   ··    ··    0.00            160  264° / 294°    0.066   ··    ··    1.08 █████████
 180  46° / 76°      1.551   ··    ··    1.46 ████████████ 180  278° / 308°   0.075   ▓▓    ··    3.23 ████████████████████
 200  65° / 95°      1.956   ▓▓    ··    0.24 ██         200  342° / 12°     0.087   ··    ··    6.36 ████████████████████
```
A's palette creeps ~20° a minute; the 20 s glance score straddles the threshold and falls to 0.00 when nothing is blending. B moves ~60° a look and is rarely below 1. **Note the `totalY` column in B:** 0.26 at 113–153° (greens), 0.066 at 264° (blue) — the luminance wander of §4.5.

### 4.3 Cadence check against the profiles **[Measured vs Code]**
A's colour cadence measured 46 s vs the `Meander` profile's 26–38 s hold + 14 s blend = 40–52 s; Stage 124 s vs 90–120 + 20 = 110–140 s. B's 37 s and 81 s vs 18–28 + 14 and 45–90 + 16. The harness reproduces the authored cadences, which is independent evidence that it is reading real engine behaviour.

### 4.4 Audio conditions
| | None | Silent | Steady120 | LockLost | VarEnergy |
|---|---|---|---|---|---|
| A, B, C1, C2, D1, D2 coverage % | identical across all five | | | | |
| B2 (music breath) | 75 | 75 | 74 | 74 | 75 |
| **E1 Musical Undercurrent** | 36 | **0** | 43 | 42 | 43 |
| E1 longest low interval s | 101 | **880** | 70 | 63 | 53 |
| D3 (beat-driven) hue °/min | 340 | 340 | 340 | 340 | 345 |

**Every Timer-driven scenario is independent of audio** [Code: Transition Timer mode and Timer Motion read none]. The music-aware Vibe E1 is **motionless in silence** by design (quiet suppression is Music-mode behaviour). The beat-driven path is audio-independent here only because the synthetic 120 BPM equals the engine's fallback tempo; VariableEnergy shows a small difference.

### 4.5 The luminance finding **[Measured; mechanism Code]**
With Stage's band fixed at 0.18–0.32 the *Stage alone* can move a wash's level by 1.8×. Measured total-luminance max/min over the run is **7.0× in B and 6.9× in A**, L\* range 31 and 61. The remainder is the palette: `ColorProfile.Brightness` is HSV *value*, and Rec.709 luminance of a saturated blue is ≈ 0.07 against ≈ 0.72 for a saturated green. Color walks the whole wheel [Code: `ColorEngine` progression is across the whole hue wheel] and Stage composes levels without knowing the palette [Code: `StageEngine.Plan`]. Whether a person finds a 7× slow luminance drift unacceptable in a lounge is a **Hypothesis**; that it exists is measured.

### 4.6 Choreography **[Measured + Code]**
D1–D3 score 100 % because the light is always moving (ripple 0.5–0.9, 12–100 emphasis changes a minute); that is a different regime from "calm lounge", so they are references for activity, not candidates. Two things stand out. (1) **Continuity:** 1,800–16,143 snap ticks per run, max single-tick drop ≈ 53 L\*: the "Dark" background switches an unlit wash fully off in one tick (`Suppress`), and on Curtain Field a wash sits at a flat level (Min = Max) so it jumps from that level to zero. This is the documented M1 behaviour; the harness now quantifies it. (2) **Short loops:** the dominant period is 5–23 s; D3 visits only 23 distinct signatures in 15 minutes against 70–74 for D1/D2, because colour changes are the only long-term variety once the gesture is a fixed loop. There is no generative variation (M3 is deferred), so this is expected.

---

## 5. The fixed-profile control (B)

**Constraints held for every candidate:** WL and WR only; Stage band 0.18–0.32 and ceiling 0.32; saturation 0.55–0.80; modulation depth ≤ 0.35; Procedural colour (curated variants were tested separately); layered Color/Stage cadence; Effects profile `Standard`; no room budget. Installed via `SetProfileOverrides`.

**Screening.** 26 candidates (one-factor-at-a-time around a calm centre, plus combinations and three curated-palette variants), 960 s each, two audio conditions, seed 1. The **selection rule is stated before the numbers, and is not "maximise coverage"**: gate = no snaps, 1 s score p95 ≤ 0.5, 10 s ripple ≤ 0.35, chroma 0.04–0.18, no forbidden fixture, no Effects, dimmer ≤ 0.32; then the highest coverage, with candidates within 2 points separated by the calmer one. The gate values are as arbitrary as the other thresholds; the whole table is given so a different calm line can be drawn.

| id | what changed from the centre | coverage % | 1 s p95 | ripple | role sep mean±std (range) ° | gate |
|---|---|---|---|---|---|---|
| centre | Analogous, Drift Medium (30–90°), colour hold 10–18 s + 12 s blend, stage 45–90 + 16 s, incommensurate breath 0.25, DualRoll, Random band | 99 | 0.60 | 0.27 | 28±14 (0–56) | fail |
| s-slow | hue step Slow (10–30°) | 61 | 0.22 | 0.13 | 28±13 | pass |
| **t-slow (chosen)** | colour hold 18–28 s + 14 s blend | **80** | **0.50** | 0.23 | 26±13 (0–56) | **pass** |
| c-calm | Slow step + slow cadence + breath 0.20 | 44 | 0.19 | 0.12 | 26±12 | pass |
| h-split / h-compl | Split-complementary / Complementary harmony | 98 / 98 | 0.68 / 0.75 | 0.27 / 0.25 | **135±38 / 158±38** (0–171 / 0–180) | fail |
| h-mono | Monochrome | 98 | 0.54 | 0.25 | **3±2** (0–7) | fail |
| r-unison / r-tri | all-Primary / 3-role roll | 98 / 98 | 0.65 / 0.61 | 0.30 / 0.26 | **0±0 / 38±22** (0–95) | fail |
| s-random / s-fast | Random hue / Fast step (90–180°) | 97 / 100 | 1.11 / 1.21 | 0.41 / 0.48 | 25 / 28 | fail |
| m-none / m-breath / m-anti / m-music / m-deep | motion variants | 98–99 | 0.60–0.61 | 0.24–0.30 | 28 | fail |
| cur-serene / -slow, cur-soft-slow | curated palette sets | 85–95 | **1.03–1.46** | 0.37–0.48 | 16–19±16–22 (0–179) | fail |
| c-lively | Split + Random + quick | 100 | 1.37 | 0.42 | 132±39 | fail |

**Chosen: `t-slow`** — Analogous harmony, Procedural **Drift, Medium step** (30–90° a look), saturation 0.68, brightness 0.85; **colour hold 18–28 s with a 14 s blend**; **independent Stage cadence** hold 45–90 s with a 16 s blend; Stage band 0.18–0.32 (**Random** per look), ceiling 0.32; **WL and WR roll Primary/Secondary** (WL 65/35, WR 35/65); **incommensurate Oscillate breath** — WL 17 s, WR 23 s, depth 0.25 (the pair repeats only every ~391 s); Effects `Standard`.

**Why:** the hue step and the colour cadence are the dominant levers; Medium steps at a 32–42 s colour cycle give visible movement while keeping the per-second change at the lower end of the lively range. Incommensurate breathing adds motion without a single beat-synchronised rhythm (a calm choice) at a ripple of 0.22. A 3-role roll widens the WL/WR separation only to 0–95°; the harmony is what sets the available range (below). **Rejected on the calm gate, not on coverage:** the centre, split/complementary, random and fast variants (coverage ≥ 97 %); curated palettes jump between unrelated palettes (1 s p95 1.0–1.5, occasional snaps).

**What the control shows it cannot do [Code + Measured].** (1) The **relationship between the two walls is capped by the Vibe's one harmony**: Analogous 0–56°, Monochrome 0–7°, Split/Complementary up to 171–180° — a single Vibe cannot visit "close" and "contrasting" relationships; to get wide separation you must give up the Analogous calm. (2) **Luminance coupling** (§4.5). (3) Hue progression is **across the whole wheel** — there is no way to confine it to an arc of similar luminance. (4) **Motion character is fixed per Vibe** (no mixing of unison/antiphase/incommensurate over time). (5) **No memory**: each look is blind to the last few (revisit 12 %, low only because a monotone hue walk rarely returns).

---

## 6. Findings, classified

### 6.1 Measured limitations
- The shipped ambient Sunset Vibes (A, C1) leave **72–76 % of 20 s windows below the provisional threshold**; their longest low spans are **140–148 s**; they are "moving" 29–34 % of the time. Their mechanism is a hue step of 10–30°, a 40–52 s colour cycle, and no Motion.
- **Authoring alone moves coverage 28 → 76 % (→ 99 %)** with no engine change, at the cost of a higher per-second change.
- Total luminance **drifts ~7×** across a run because the palette's luminance is uncoordinated with Stage (A and B).
- Sunset ambient Vibes are **audio-independent**; the music-aware one is **inert in silence**.
- Path gestures **repeat a 5–23 s loop** and **hard-cut** washes (Dark background).
- Role-relationship range is **bounded by the single harmony**.

### 6.2 Architectural limitations verified in code
Color and Stage compose independently, with Stage unaware of palette luminance (`ColorEngine`, `StageEngine.Plan`); Color progression is across the whole wheel; each engine's profile is one fixed parameter point per Vibe; Motion is not blended and Stage participation/role is rolled per look from fixed weights; Transition's Timer mode reads no audio; Motion and Stage have no shared history. (Architecture document §2.)

### 6.3 Hypotheses requiring physical testing
That 20 s coverage ≈ 76 % reads as "evolving" while remaining calm; that the 7× luminance drift is noticeable or objectionable (human lightness perception, the real LEDs' blue output, the room's surfaces); that incommensurate breathing feels organic; that a 30°-hue ΔE of 0.06 is the right "noticeable" unit; that a 1 s p95 of 0.5 is still calm; that the synthetic audio conditions represent anything a real tracker produces.

---

## 7. Evidence for and against the Composition Director

| Claim in the architecture document | P0 evidence |
|---|---|
| *A fixed Vibe can already reach most of Sunset #1's variety* | **Supported.** B hits 76 % (99 % at a livelier setting) with all constraints met, using only existing fields. The Director is **not needed to reach the 20 s goal**. |
| *Fixed Vibes cannot change harmony / relationship kind* | **Supported but not shown to matter yet.** The role-separation ranges (0–56° vs 0–171°) are bounded by one harmony; whether a listener wants both in one Vibe is untested. |
| *Choices across engines need to be mutually compatible* | **One concrete case measured: luminance.** The Stage/Color luminance gap is real and large (7×). No *incompatibility* between Stage coordination and Motion was observed in the screened candidates (Antiphase worked). So coordination evidence = the luminance gap only. |
| *Memory / history avoids repetition* | **Not supported for Procedural colour** (revisits 2–12 %; a drift walk does not repeat). **Supported for curated pools** (C2: 64 % revisits) and for **loop choreography** (D3: 23 distinct states). |
| *Long-form shape (sections, home, stability)* | **Not testable with these windows.** P0's measures are 20 s and 15 min aggregates; they cannot show whether sections make a show feel developed. |
| *Music responsiveness adds value* | **Untested for value.** Differences by audio exist only for E1 and are about "dead in silence", not creativity. |
| *Perceptual proxy is useful offline* | **Partly supported:** it reproduced the authored cadences, ranked candidates, and exposed the luminance and snap issues. Its thresholds are uncalibrated. |

**Cost side.** The Director adds a planner, a policy model, an inspector and a test surface; P0 found a cheaper and better-targeted candidate for the one clear gap (luminance), and showed the headline goal reachable without it.

---

## 8. Limitations of the perceptual proxies

- **Not perception.** They are computed from *commanded* colour and level, treating Aurora's 0–1 colours as sRGB. The real emitters (RGBWA, Lime, Amber, UV), the colour-mixing in the renderers, gamma, the sheer curtain, ambient UV, surfaces, adaptation and individual observers are not modelled.
- **Luma weights** (Rec.709) rank a saturated blue ≈ 10× dimmer than a green; the real LED may differ, which changes the luminance finding's size (not its existence).
- **L\* at low light is steep**, so small absolute level changes in a dim lounge score large; this inflates the lightness component for Stage-band blends.
- **Thresholds are placeholders** (0.06 ΔE, 4 L\*, 0.15 share, 0.20 ripple). Coverage depends strongly on them: B scores 94 / 76 / 50 % at 0.5× / 1× / 2×; A 54 / 28 / 5 %. The *ordering* of scenarios is stable across those scales; the *percentages* are not claims.
- **Max-of-components** treats any one component crossing as "noticed"; a sum or a learned weighting could rank differently.
- **Two fixtures** make the spatial component nearly meaningless for WL/WR (share changes only).
- **Synthetic audio** is closed-form and regular (§1.3). **Three seeds** show the spread but not rare behaviour. **Setup by overrides** means the control starts with one forced blend (excluded by the warm-up).
- **No stage-time effects**: the harness runs at simulated time and cannot see UI or DMX latency.

---

## 9. Recommended P1 go / no-go

**No-go on building the Composition Director as specified.** P0 shows the headline objective (a visible, bounded change about every 20 s in a WL/WR lounge) is reachable with existing engines and a few profile decisions, and finds no measured failure that only a Director fixes. Building it now would be spending the largest complexity on the least-evidenced claims (history, sections, music).

**Go on three small, evidence-led follow-ups (each independent):**
1. **Rig A/B, no new code:** run the fixed control (B, and the livelier `centre` as an upper bound) against Immersive Glow in the room, with the observer protocol of the architecture document. This **calibrates the proxy** (sets τ and the calm line) and answers the one question P0 cannot: does 76 % coverage read as evolving, and is it still calm?
2. **A targeted luminance-coordination study:** the 7× wander is the one measured cross-engine gap. Decide on the smallest fix that is not a Director — candidates: a Stage-side level compensation by palette luminance, a hue-arc limit on Procedural progression, or curated sets chosen for equal luminance — and measure each with this harness.
3. **Extend the harness** (cheap): add the Beat-mode and Music-mode references, a rig-calibrated threshold file, and an A/B scoring mode, so the Director question can be re-asked with the same instrument if a later gap warrants it (for example relationship kinds or long-form shape).

Re-open the Director question if the rig session shows (a) the control feels repetitive in *kind* over 10–15 minutes despite high coverage, or (b) the luminance and relationship gaps cannot be closed inside the engines.

---

## 10. Reproducibility and status

- **Files created:** `Aurora.Show.Tests/Measurement/{Perceptual,SyntheticAudio,Recording,Analysis,Scenarios,P0Runner}.cs`, `Aurora.Show.Tests/MeasurementTests.cs`, this document; `.gitignore` gained `artifacts/`. No production file changed.
- **Tests:** Show 1,007 pass (985 + 21 instrument tests + the opt-in runner, which returns immediately by default), Rig 232, Audio 126, Dmx 148 (6 skipped), UI 50. The 32 Vibe goldens, the M1 synthetic path golden and the 17 slot tests pass unchanged.
- **Not done:** no rig observation; no calibration; no Director; thresholds provisional.
