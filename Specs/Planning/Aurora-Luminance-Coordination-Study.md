# Aurora — Luminance Coordination Study (S2)

**Status:** Investigation complete. **No production code, Vibe, profile, golden, fixture or DMX mapping changed.** Every correction below is experimental code in `Aurora.Show.Tests/Measurement/Luminance.cs`.
**Baseline:** `cf89d3c`. **Reads:** Show Architecture Review S.4.6, P0 Results, Implementation Baseline.
**Reproduce:** `AURORA_LUM=1 dotnet test Aurora.Show.Tests --filter FullyQualifiedName~LuminanceStudyTests.RunStudy --logger "console;verbosity=detailed"` (≈ 80 s). Output goes to `artifacts/luminance/` (git-ignored). The 15 instrument tests always run; `RunStudy` is the opt-in runner.

**Evidence labels.** **[Modelled]** a number from one of the luminance models below. **[Code]** read from source. **[Observed]** the operator's qualitative physical remarks — *context, not measurement*. **[R]** needs the room. A modelled luminance is never a statement about what the room looks like.

---

## 1. Executive findings

1. **The "7×" is real in the model P0 used and much smaller in the model Aurora already runs.** Reproduced exactly (Immersive Glow 6.9×, Curtain Serenity 12.2×, path wave 10.0×), but those are max/min over 15 minutes in an sRGB-decoded, unweighted sum. In the budget model (`RoomBrightnessModel`) the same frames give 2.7×, 12.1× and 8.1×; the 5th–95th percentile spread of the ambient Vibes is **≈ 1.6–2.4×**, drifting over minutes (≤ 5 % per second at the 99th percentile for the all-washes Vibe). **[Modelled]**
2. **Where the variation comes from depends on the kind of Vibe.** Removing hue luminance (counterfactual X1) cuts the coefficient of variation of the ambient Vibes by 60–80 % (Immersive Glow 0.28 → 0.05); the same operation leaves choreography and Spider scenes almost unchanged (path 0.50 → 0.30, Spiders 0.38 → 0.24). **Ambient wander is a colour-generation effect; choreography variation is Motion's own levels.** Stage levels contribute little (X2: 0.27 vs 0.28).
3. **The cause is a constant, not a bug.** Every procedural palette is built at one HSV value (0.85) for all hues. HSV value is blind to luminance: a fully saturated yellow carries ≈ 13× the commanded luma of a fully saturated blue at the same value. Desaturating collapses it (0.68 saturation: 2.6×; 0.30: 1.4×). The catalogue's own procedural profiles, by sweeping the wheel, produce palette-mean spreads of **1.3–2.5×**; curated palettes 1.4–3.1×. **[Code + Modelled]**
4. **Neither correction is free, and neither is clearly better than doing nothing yet.** Full compensation flattens the spread (≈ 2.4× → 1.2×) but removes **45–65 % of the light**. Half-strength keeps 72–87 % and gets to ≈ 1.6–1.8×. Post-Motion compensation flutters (a multiplier moving up to 0.3 per second per fixture on a path scene), cannot see inside a Pixel Bar frame, and cannot raise anything. Palette-level compensation is stateless, reaches every consumer, and cannot raise blue past full value, so it must dim everything else.
5. **The existing Room Brightness Budget already does the cheapest useful part.** Capped at the uncorrected median it trims the spread to 1.7–1.8× while keeping 87–95 % of the light on ambient Vibes, with zero new code. It cannot lift dim periods.
6. **Several of the operator's physical observations are not luminance-coordination problems at all** (§5): T-bar washes too bright is a Stage level / ceiling matter; green-over-red at low dimmer is per-emitter calibration in `ColorMath`; a bar that is faint at 50 % is a dimmer-curve matter. These have homes that already exist.
7. **Recommendation: no production luminance correction is justified by this evidence.** First measure the room (§8) and use the existing levers. If hue wander is still judged intrusive, the smallest effective change is an **opt-in, default-off, half-strength palette-level balance in `ColorEngine`** (§9) — not a post-Motion pass, not a new engine.

---

## 2. Four things called "brightness"

| # | Quantity | Where it lives | What it ignores |
|---|---|---|---|
| 1 | **HSV value** (largest channel) | `ColorProfile.Brightness`, `ColorEngine.BuildPalette` | Everything about hue: pure red, green and blue at V = 0.85 are identical |
| 2 | **Linear-light luma** (P0): commanded 0–1 sRGB-decoded, Rec. 709 weighted, summed over 17 units, unweighted | `Perceptual.cs`, P0 | Fixture weights; whether DMX values are really sRGB-encoded (they are not curved by the renderers) |
| 3 | **Commanded luma** (budget): Rec. 709 weights on the commanded values as if linear, × master dimmer, fixture-family weights (wash 1, spot 0.6, spider 1.2, bar 2.0) | `RoomBrightnessModel`, `RoomBudgetEnforcer` | Emitter efficacy; any dimmer curve inside the fixture |
| 4 | **Emitter-weighted luma**: the renderer's own RGBLA / RGBWA decomposition (including `RedGain` 1.4), each emitter weighted by an **assumed** efficacy (Rec. 709 for R/G/B, Lime 0.60, Amber 0.35, White 0.85) | `ColorMath`, this study | Everything physical: no emitter has been measured |

Reported as **T1** (model 2), **T2** (model 3, the "room estimate"), **T3** (model 4) and **T3g** (model 4 with green and lime weighted twice as heavily, a sensitivity case for "green looks much brighter"). **None is perceived room brightness**, which depends on the room, the haze, adaptation and the people in it **[R]**. Models 2 and 3 disagree about gamma; that single choice moves the headline spread by 2–3× (§3).

---

## 3. Reproduced P0 baseline and static colour facts

P0 reproduces. Same scenarios, same seeds, T1 = P0's own measure:

Strategy A (no correction), mean of 2 audio conditions × 3 seeds. Ratios are over 4 Hz samples after the 60 s warm-up.

| scenario | T1 max/min | T1 p95/p5 | T2 max/min | T2 p95/p5 | T3 p95/p5 | T3g p95/p5 | T1 cv | T2 mean | T2 max | wash spread (median max/min) |
|---|---|---|---|---|---|---|---|---|---|---|
| S1 WL/WR only (fixed-profile control) | 7.5 | 4.8 | 3.3 | 2.4 | 2.5 | 3.1 | 0.48 | 0.026 | 0.043 | 1.2 |
| S2 WL/WR + Pixel Bar (Living Gradient) | 2.7 | 2.6 | 1.6 | 1.6 | 1.6 | 1.9 | 0.26 | 0.067 | 0.082 | 2.7 |
| S3 All six washes + bar (Immersive Glow) | 6.9 | 5.5 | 2.7 | 2.4 | 2.4 | 3.1 | 0.48 | 0.087 | 0.126 | 1.9 |
| S4 Pixel Bar curated gradient (Curtain Serenity) | 12.2 | 6.8 | 12.1 | 3.5 | 3.4 | 6.0 | 0.76 | 0.037 | 0.091 | 1.0 |
| S5 Spatial path wave WL→bar→WR | 10.0 | 6.0 | 8.1 | 5.9 | 5.6 | 7.8 | 0.51 | 0.033 | 0.065 | 1.0 |
| S6 SpiderSymphony | 8.2 | 4.4 | 11.7 | 4.5 | 4.5 | 6.9 | 0.34 | 0.060 | 0.122 | 1.0 |
| S7 Music-reactive modulation (Musical Undercurrent) | 2.8 | 2.5 | 1.8 | 1.6 | 1.5 | 1.8 | 0.26 | 0.092 | 0.119 | 3.0 |

(S2/S3/S4/S5 are P0's C1/A/C2/D1; P0 reported 2.7 / 6.9 / 12.2 / 10.0 for total-luminance max/min. S1 uses the "centre" control candidate, not P0's chosen control, so 7.5 vs 7.0 is expected.)

**How the model changes the answer** — the same frames, T1 vs T2 vs T3: all-washes 5.5 / 2.4 / 2.4 (p95/p5); WL/WR 4.8 / 2.4 / 2.5. The sRGB decode and the missing fixture weights, not the engines, produce most of P0's headline. The green-heavy sensitivity (T3g) raises the spread by about 30 % (2.4 → 3.1), i.e. an under-estimated green efficacy would make the real wander *larger* than T2 suggests. **[Modelled]**

**Seeds and audio.** Spread is stable across seeds (±10 %) and across audio conditions for every scenario except the Spider scene, which reacts to audio (4.2 vs 4.8, seeds 3.9–6.1 under varying energy).

Strategy A, T2 p95/p5 by audio condition and across seeds (min–max of 3 seeds):

| scenario | None | VariableEnergy | seed spread (None) | seed spread (VariableEnergy) |
|---|---|---|---|---|
| S1 | 2.4 | 2.4 | 2.2–2.6 | 2.2–2.6 |
| S2 | 1.6 | 1.6 | 1.6–1.6 | 1.6–1.6 |
| S3 | 2.4 | 2.4 | 2.2–2.5 | 2.2–2.5 |
| S4 | 3.5 | 3.5 | 3.1–3.7 | 3.1–3.7 |
| S5 | 5.9 | 5.9 | 5.9–6.0 | 5.9–6.0 |
| S6 | 4.2 | 4.8 | 3.9–4.6 | 3.9–6.1 |
| S7 | 1.6 | 1.5 | 1.5–1.7 | 1.4–1.6 |

### 3.1 Hue progression, saturation, harmony, procedural vs curated

### Hue sweep at V = 0.85 (the constant every procedural palette uses): max/min over 72 hues, per saturation

| saturation | HSV value | P0 linear-light | budget (commanded) | emitter (assumed) | emitter (green-heavy) | brightest hue | dimmest hue |
|---|---|---|---|---|---|---|---|
| 1.00 | 1.0 | 12.9 | 12.9 | 10.9 | 20.8 | 60° | 240° |
| 0.85 | 1.0 | 10.1 | 4.4 | 4.3 | 5.9 | 60° | 240° |
| 0.68 | 1.0 | 6.1 | 2.6 | 2.6 | 3.2 | 60° | 240° |
| 0.50 | 1.0 | 3.4 | 1.8 | 1.8 | 2.1 | 60° | 240° |
| 0.30 | 1.0 | 2.0 | 1.4 | 1.4 | 1.5 | 60° | 240° |
| 0.15 | 1.0 | 1.4 | 1.1 | 1.2 | 1.2 | 60° | 240° |

### Procedural harmonies (S = 0.68, V = 0.85): spread within one palette and across the wheel, commanded luma

| harmony | within a palette, mean max/min of its 3 roles | within a palette, worst | palette-mean luma, max/min across 72 seed hues |
|---|---|---|---|
| Analogous | 1.4 | 2.3 | 2.0 |
| Complementary | 1.8 | 2.6 | 1.3 |
| Triadic | 1.9 | 2.2 | 1.4 |
| SplitComplementary | 1.9 | 2.4 | 1.3 |
| Monochrome | 1.5 | 2.2 | 1.6 |

### Catalog colour profiles (every ColorProfile in the 32-Vibe catalog): commanded luma

| profile | kind | S / V | palette-mean luma max/min (over seeds or palettes) | within-palette mean max/min |
|---|---|---|---|---|
| SlowAnalogous | procedural | 0.70 / 0.85 | 2.1 | 1.4 |
| SlowAnalogousRich | procedural | 0.75 / 0.85 | 2.3 | 1.5 |
| SlowTriadic | procedural | 0.65 / 0.85 | 1.4 | 1.8 |
| SlowMonochrome | procedural | 0.75 / 0.85 | 1.7 | 1.6 |
| SlowComplementary | procedural | 0.70 / 0.85 | 1.4 | 1.9 |
| SlowSplitComplementary | procedural | 0.70 / 0.85 | 1.3 | 2.0 |
| SlowSplitComplementaryRich | procedural | 0.75 / 0.85 | 1.3 | 2.1 |
| MediumAnalogous | procedural | 0.80 / 0.85 | 2.5 | 1.5 |
| MediumSplitComplementary | procedural | 0.85 / 0.85 | 1.4 | 2.7 |
| MediumComplementary | procedural | 0.85 / 0.85 | 1.5 | 2.6 |
| MediumTriadic | procedural | 0.90 / 0.85 | 1.7 | 3.0 |
| MediumMonochrome | procedural | 0.80 / 0.85 | 1.8 | 1.7 |
| FastSplitComplementary | procedural | 0.90 / 0.85 | 1.5 | 3.0 |
| FastTriadic | procedural | 0.95 / 0.85 | 1.9 | 3.5 |
| FastComplementary | procedural | 0.95 / 0.85 | 1.7 | 3.5 |
| MediumComplementarySoft | procedural | 0.80 / 0.85 | 1.5 | 2.3 |
| MediumAnalogousSoft | procedural | 0.75 / 0.85 | 2.3 | 1.5 |
| SlowSplitComplementarySoft | procedural | 0.75 / 0.85 | 1.3 | 2.1 |
| SlowAnalogousSoft | procedural | 0.65 / 0.85 | 1.9 | 1.3 |
| SlowSplitComplementaryMuted | procedural | 0.70 / 0.85 | 1.3 | 2.0 |
| SlowMonochromeSoft | procedural | 0.70 / 0.85 | 1.6 | 1.5 |
| SlowAnalogousMinimal | procedural | 0.60 / 0.85 | 1.8 | 1.3 |
| CuratedContrast | curated (5) | authored | 1.4 | 2.6 |
| CuratedSerene | curated (6) | authored | 2.9 | 2.3 |
| CuratedDisco | curated (5) | authored | 1.6 | 2.4 |
| CuratedFestive | curated (6) | authored | 1.9 | 4.2 |
| CuratedSpiderDistinct | curated (10) | authored | 2.4 | 5.3 |
| CuratedStrike | curated (4) | authored | 1.6 | 9.6 |
| CuratedSoft | curated (5) | authored | 3.1 | 1.8 |
| CuratedBlack | curated (1) | authored | - | 1.0 |
| FastRandomTriadic | procedural | 0.95 / 0.85 | 1.9 | 3.5 |

Reading it: (a) the 13× hue spread exists only at full saturation; at 0.68 a single colour sweeping the wheel varies 2.6× (commanded) and at 0.85 4.4×, and the **actual palettes** (three roles, harmony-linked hues) give 1.3–2.5×; (b) within one palette the roles differ by 1.3–3.5× — that is how the roles read as distinct; (c) curated palettes are authored per colour, so their within-palette spread is deliberate (Curated Strike 9.6× is a design choice); (d) emitter substitution (Lime/Amber) *narrows* yellow's lead at saturation 1.0 (12.9 → 10.9) and a green-heavy efficacy *widens* it (→ 20.8).

---

## 4. Method

**Real output.** The study drives the actual `ShowDirector` (seeded) for 960 s at 40 Hz with the P0 synthetic audio, discards the first 60 s, and reads the composed `RigIntent`. Strategies are applied to that frame, tick by tick, in the test project; the director never sees them. **Seven scenarios × 2 audio conditions (None, VariableEnergy) × 3 seeds × 11 strategies = 462 strategy-runs** (the director runs once per scenario/audio/seed; every strategy sees the same frames).

| Id | Scenario | Covers |
|---|---|---|
| S1 | fixed-profile WL/WR control | WL/WR only |
| S2 | Living Gradient | WL/WR + Pixel Bar, bar gradient |
| S3 | Immersive Glow | all six washes + bar |
| S4 | Curtain Serenity | Pixel Bar multicolour gradient, curated palettes |
| S5 | Curtain Wave Forward | spatial path choreography |
| S6 | Spider Symphony | Spider lens patterns |
| S7 | Musical Undercurrent | intensity modulation, music-reactive |

**Strategies** (full list in `artifacts/luminance/strategies.md`):

| Id | Approach | Definition |
|---|---|---|
| **A** | none | The control |
| **B1** | palette-level, equalise | every colour's value scaled to commanded luma 0.20 (`k = Lref/Y`, never past V = 1); hue and saturation preserved |
| **B2** | palette-level, half | `k = (0.30/Y)^0.5` |
| **C1** | post-Motion dimmer, instant | `m = min(1, 0.25/Y)` on each fixture's master dimmer (lens/zone mean for Spiders and the bar); down-only |
| **C2** | + 2 s release | instant attack, slow release (never above Stage) |
| **C3** | + 2 s symmetric | slow both ways (can overshoot Stage while it follows) |
| **C4** | post-Motion, half | `m = min(1, (0.30/Y)^0.5)`, 2 s release |
| **D1/D2** | **existing Room Budget** | the real `RoomBudgetEnforcer` capped at the run's uncorrected median estimate; 0.25 s / 2 s release |
| X1 | diagnostic | colour luma equalised so only levels and activity vary |
| X2 | diagnostic | lit fixtures forced to dimmer 1 so only colour and activity vary |

**Metrics.** Spread = 95th/5th percentile (and max/min) of the 4 Hz total after warm-up; coefficient of variation; light retained = mean T2 relative to A; wash consistency = median max/min among lit washes; within-frame bar-zone and Spider-lens spread; largest one-tick change of any unit's L\*; 99th-percentile one-second change of the total; multiplier flutter = mean |Δm| per fixture per second; hue shift and saturation change against the uncorrected colour; ticks where any dimmer exceeded what Stage composed; gamut over-range.

**Limits of the simulation.** B is applied to the *final* colours, which reaches the same consumers a palette change would but corrects interpolated colours after interpolation, not before. Reference luminances (0.20, 0.25, 0.30) were chosen once, not tuned. Seven scenarios do not cover the catalogue. The room is not modelled.

**Validity checks** (always-on tests): corrections preserve hue and saturation and never exceed V = 1; instant C is down-only and leaves dim colours alone; release is rate-limited; no-correction returns the director's frame by reference; the run is deterministic; every strategy except symmetric smoothing is ceiling-safe; the static palette builder equals what `ColorEngine` generates.

---

## 5. Where the variation comes from

### Attribution (T2 p95/p5 coefficient of variation): A = everything; X1 = hue luminance removed; X2 = levels removed

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 0.29 | 0.11 | 0.17 | 0.11 | 0.11 | 0.12 | 0.18 | 0.11 | 0.26 | 0.17 | 0.17 |
| S2 | 0.13 | 0.00 | 0.07 | 0.00 | 0.00 | 0.01 | 0.07 | 0.00 | 0.13 | 0.08 | 0.08 |
| S3 | 0.28 | 0.05 | 0.16 | 0.05 | 0.05 | 0.05 | 0.16 | 0.05 | 0.27 | 0.20 | 0.20 |
| S4 | 0.45 | 0.06 | 0.24 | 0.09 | 0.09 | 0.10 | 0.23 | 0.00 | 0.45 | 0.13 | 0.13 |
| S5 | 0.50 | 0.30 | 0.39 | 0.30 | 0.29 | 0.29 | 0.39 | 0.30 | 0.49 | 0.31 | 0.32 |
| S6 | 0.38 | 0.25 | 0.31 | 0.30 | 0.30 | 0.32 | 0.34 | 0.24 | 0.31 | 0.25 | 0.25 |
| S7 | 0.13 | 0.03 | 0.07 | 0.03 | 0.03 | 0.04 | 0.07 | 0.03 | 0.12 | 0.08 | 0.08 |

- **Ambient Vibes (S1, S3, S7):** equalising hue luminance removes most of the variation; removing levels (X2) removes almost none. This is the colour-generation effect of §3.1.
- **Pixel Bar scene (S4):** all of it is colour — equalising removes it entirely (0.45 → 0.00).
- **Choreography and Spiders (S5, S6):** a floor of variation remains however colours are equalised — the gesture itself moves light on and off. A luminance rule would be fighting the choreography here, not helping it.

---

## 6. Comparison of the three approaches

### 6.1 Spread of the modelled room estimate

### Modelled room estimate (budget model, T2) p95/p5 — luminance spread

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 2.4 | 1.4 | 1.8 | 1.4 | 1.4 | 1.5 | 1.8 | 1.4 | 2.1 | 1.7 | 1.7 |
| S2 | 1.6 | 1.0 | 1.3 | 1.0 | 1.0 | 1.0 | 1.3 | 1.0 | 1.6 | 1.3 | 1.3 |
| S3 | 2.4 | 1.2 | 1.6 | 1.2 | 1.2 | 1.2 | 1.6 | 1.2 | 2.3 | 1.8 | 1.8 |
| S4 | 3.5 | 1.0 | 2.2 | 1.2 | 1.2 | 1.3 | 2.2 | 1.0 | 3.5 | 1.4 | 1.4 |
| S5 | 5.9 | 2.1 | 3.7 | 2.9 | 2.8 | 2.9 | 4.2 | 2.1 | 5.6 | 3.1 | 3.1 |
| S6 | 4.5 | 2.5 | 3.1 | 3.2 | 3.3 | 3.5 | 3.7 | 2.4 | 3.6 | 2.7 | 2.7 |
| S7 | 1.6 | 1.1 | 1.3 | 1.1 | 1.1 | 1.1 | 1.3 | 1.1 | 1.5 | 1.3 | 1.3 |

### P0 linear-light total (T1) p95/p5

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 4.8 | 1.6 | 2.2 | 2.4 | 2.5 | 2.5 | 3.4 | 1.5 | 4.3 | 3.3 | 3.3 |
| S2 | 2.6 | 1.2 | 1.4 | 1.5 | 1.5 | 1.5 | 2.0 | 1.1 | 2.6 | 2.1 | 2.1 |
| S3 | 5.5 | 1.5 | 2.2 | 2.4 | 2.5 | 2.5 | 3.7 | 1.3 | 4.9 | 4.2 | 4.2 |
| S4 | 6.8 | 2.6 | 2.5 | 2.3 | 2.4 | 2.4 | 4.3 | 1.8 | 6.8 | 2.8 | 2.8 |
| S5 | 6.0 | 1.4 | 2.3 | 4.3 | 4.3 | 4.4 | 5.1 | 1.2 | 5.9 | 3.8 | 3.7 |
| S6 | 4.4 | 3.6 | 1.7 | 2.5 | 2.5 | 2.6 | 3.6 | 3.0 | 3.5 | 3.0 | 3.0 |
| S7 | 2.5 | 1.2 | 1.5 | 1.5 | 1.5 | 1.5 | 1.9 | 1.1 | 2.4 | 2.1 | 2.1 |

### 6.2 What it costs: light retained

### Light retained: mean T2 as % of strategy A (the global-dimming cost)

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 100 | 36 | 72 | 44 | 44 | 45 | 72 | 9 | 399 | 87 | 87 |
| S2 | 100 | 36 | 72 | 45 | 44 | 44 | 72 | 9 | 303 | 95 | 95 |
| S3 | 100 | 35 | 72 | 44 | 44 | 44 | 72 | 9 | 479 | 90 | 90 |
| S4 | 100 | 55 | 87 | 68 | 68 | 68 | 87 | 14 | 357 | 80 | 80 |
| S5 | 100 | 44 | 78 | 61 | 59 | 62 | 81 | 11 | 301 | 76 | 74 |
| S6 | 100 | 41 | 75 | 64 | 63 | 66 | 84 | 11 | 343 | 84 | 84 |
| S7 | 100 | 35 | 72 | 44 | 43 | 44 | 72 | 9 | 454 | 95 | 95 |

### 6.3 Per-family and within-frame behaviour

### Per-fixture consistency among lit washes: median max/min

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 1.2 | 1.2 | 1.2 | 1.2 | 1.2 | 1.2 | 1.2 | 1.1 | 1.1 | 1.2 | 1.2 |
| S2 | 2.7 | 1.2 | 1.4 | 1.5 | 1.5 | 1.5 | 2.0 | 1.1 | 2.7 | 2.7 | 2.7 |
| S3 | 1.9 | 1.8 | 1.8 | 1.8 | 1.8 | 1.8 | 1.9 | 1.1 | 1.1 | 1.9 | 1.9 |
| S4 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 |
| S5 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 |
| S6 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 |
| S7 | 3.0 | 1.4 | 1.7 | 1.8 | 1.8 | 1.8 | 2.3 | 1.0 | 2.6 | 3.0 | 3.0 |

### Within-frame Pixel Bar zone spread (median max/min of lit zones) — what a single dimmer cannot touch

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| S2 | 3.4 | 1.3 | 1.6 | 3.4 | 3.4 | 3.4 | 3.4 | 1.1 | 3.4 | 3.4 | 3.4 |
| S3 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 0.7 | 1.0 | 1.0 | 1.0 |
| S4 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 |
| S5 | 18.9 | 1.0 | 6.6 | 18.4 | 17.9 | 18.4 | 18.8 | 1.0 | 30.5 | 16.8 | 16.8 |
| S6 | 3.3 | 1.9 | 1.5 | 3.3 | 3.3 | 3.3 | 3.3 | 1.4 | 3.3 | 3.3 | 3.3 |
| S7 | 2.3 | 1.2 | 1.5 | 2.3 | 2.3 | 2.3 | 2.3 | 0.0 | 2.3 | 2.3 | 2.3 |

### Within-frame Spider lens spread (median max/min of lit lenses)

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| S2 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| S3 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| S4 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| S5 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |
| S6 | 1.1 | 1.0 | 1.0 | 1.1 | 1.1 | 1.1 | 1.1 | 1.0 | 1.1 | 1.1 | 1.1 |
| S7 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 | 0.0 |

### 6.4 Temporal continuity, flutter and ceilings

### Continuity: 99th percentile one-second change of total, relative to its mean (T1)

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 0.17 | 0.06 | 0.08 | 0.09 | 0.10 | 0.11 | 0.13 | 0.03 | 0.17 | 0.13 | 0.13 |
| S2 | 0.02 | 0.00 | 0.01 | 0.01 | 0.01 | 0.01 | 0.01 | 0.00 | 0.02 | 0.01 | 0.01 |
| S3 | 0.05 | 0.02 | 0.02 | 0.02 | 0.03 | 0.03 | 0.04 | 0.01 | 0.05 | 0.04 | 0.04 |
| S4 | 0.39 | 0.33 | 0.19 | 0.19 | 0.20 | 0.23 | 0.27 | 0.80 | 0.39 | 0.20 | 0.20 |
| S5 | 0.75 | 0.21 | 0.51 | 0.65 | 0.63 | 0.61 | 0.59 | 0.19 | 0.71 | 0.54 | 0.55 |
| S6 | 0.51 | 0.37 | 0.32 | 0.51 | 0.51 | 0.59 | 0.49 | 0.54 | 0.36 | 0.38 | 0.41 |
| S7 | 0.05 | 0.02 | 0.03 | 0.03 | 0.04 | 0.04 | 0.04 | 0.02 | 0.05 | 0.04 | 0.04 |

### Multiplier flutter: mean |Δm| per fixture per second

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 0.000 | 0.000 | 0.000 | 0.076 | 0.067 | 0.063 | 0.052 | 0.000 | 0.000 | 0.000 | 0.000 |
| S2 | 0.000 | 0.000 | 0.000 | 0.013 | 0.013 | 0.013 | 0.010 | 0.000 | 0.000 | 0.000 | 0.000 |
| S3 | 0.000 | 0.000 | 0.000 | 0.016 | 0.016 | 0.015 | 0.012 | 0.000 | 0.000 | 0.000 | 0.000 |
| S4 | 0.000 | 0.000 | 0.000 | 0.071 | 0.068 | 0.063 | 0.023 | 0.000 | 0.000 | 0.000 | 0.000 |
| S5 | 0.000 | 0.000 | 0.000 | 0.322 | 0.226 | 0.164 | 0.108 | 0.000 | 0.000 | 0.000 | 0.000 |
| S6 | 0.000 | 0.000 | 0.000 | 0.138 | 0.121 | 0.111 | 0.059 | 0.000 | 0.000 | 0.000 | 0.000 |
| S7 | 0.000 | 0.000 | 0.000 | 0.033 | 0.027 | 0.025 | 0.021 | 0.000 | 0.000 | 0.000 | 0.000 |

### Stage ceiling: ticks where a dimmer exceeded what Stage composed

| scenario | A | B1 | B2 | C1 | C2 | C3 | C4 | X1 | X2 | D1 | D2 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| S1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 72000 | 0 | 0 |
| S2 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 108000 | 0 | 0 |
| S3 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 252000 | 0 | 0 |
| S4 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 108000 | 0 | 0 |
| S5 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 78880 | 0 | 0 |
| S6 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 180000 | 0 | 0 |
| S7 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 252000 | 0 | 0 |

(X2 is a diagnostic that sets dimmers to 1 and is expected to violate ceilings. **No candidate strategy raised a dimmer above Stage, including symmetric smoothing C3, in any run.** Hue shift is 0.0° and saturation change < 0.001 for every strategy — B and C preserve colour relationships; what they change is *lightness relationships* between roles and between fixtures.)

The remaining tables (emitter-weighted spreads, T2 max/min, per-tick lightness change, room-estimate maxima) are in `artifacts/luminance/compare.md`. Per-tick L\* jumps are dominated by fixtures switching on and off and are not a hue effect; B1's lower value (9 vs 38 L\*) is an artefact of dimmer-equal colours, not smoother behaviour.

### 6.5 Representative timeline

All six washes + bar, no audio, seed 1 (modelled room estimate, one row per 20 s):

```
S3 All six washes + bar, no audio, seed 1 — modelled room estimate (T2), one row per 20 s after the 60 s warm-up
  t(s)     A      B2     C2     D2     A (bar)
    60   0.073  0.055  0.035  0.073  █████████████████████
    80   0.077  0.057  0.035  0.077  ███████████████████████
   100   0.084  0.060  0.035  0.084  █████████████████████████
   120   0.096  0.066  0.038  0.090  ████████████████████████████
   140   0.102  0.070  0.040  0.090  ██████████████████████████████
   160   0.115  0.074  0.040  0.090  ██████████████████████████████████
   180   0.115  0.074  0.040  0.090  ██████████████████████████████████
   200   0.126  0.078  0.040  0.090  █████████████████████████████████████
   220   0.124  0.077  0.040  0.090  █████████████████████████████████████
   240   0.117  0.075  0.040  0.090  ███████████████████████████████████
   260   0.116  0.075  0.040  0.090  ██████████████████████████████████
   280   0.111  0.073  0.040  0.090  █████████████████████████████████
   300   0.111  0.073  0.040  0.090  █████████████████████████████████
   320   0.112  0.074  0.040  0.090  █████████████████████████████████
   340   0.112  0.073  0.040  0.090  █████████████████████████████████
   360   0.107  0.070  0.038  0.090  ███████████████████████████████
   380   0.104  0.069  0.038  0.090  ███████████████████████████████
   400   0.104  0.069  0.038  0.090  ███████████████████████████████
   420   0.095  0.066  0.038  0.090  ████████████████████████████
   440   0.095  0.066  0.038  0.090  ████████████████████████████
   460   0.067  0.054  0.036  0.067  ████████████████████
   480   0.064  0.052  0.035  0.064  ███████████████████
   500   0.055  0.048  0.033  0.055  ████████████████
   520   0.044  0.043  0.035  0.044  █████████████
   540   0.044  0.043  0.035  0.044  █████████████
   560   0.050  0.046  0.035  0.050  ███████████████
   580   0.050  0.046  0.035  0.050  ███████████████
   600   0.055  0.048  0.035  0.055  ████████████████
   620   0.056  0.049  0.035  0.056  ████████████████
   640   0.059  0.050  0.035  0.059  █████████████████
   660   0.060  0.050  0.035  0.060  █████████████████
   680   0.060  0.050  0.035  0.060  █████████████████
   700   0.057  0.049  0.035  0.057  █████████████████
   720   0.060  0.052  0.037  0.060  █████████████████
   740   0.065  0.057  0.041  0.065  ███████████████████
   760   0.065  0.057  0.041  0.065  ███████████████████
   780   0.064  0.056  0.041  0.064  ███████████████████
   800   0.071  0.059  0.041  0.071  █████████████████████
   820   0.073  0.060  0.041  0.073  █████████████████████
   840   0.090  0.067  0.041  0.090  ██████████████████████████
   860   0.089  0.065  0.040  0.089  ██████████████████████████
   880   0.113  0.072  0.038  0.090  █████████████████████████████████
   900   0.113  0.072  0.038  0.090  █████████████████████████████████
   920   0.117  0.073  0.038  0.090  ███████████████████████████████████
   940   0.117  0.073  0.038  0.090  ███████████████████████████████████
```

A wanders 0.044–0.126 over the 16 minutes, in slow ramps; D2 (the budget) clips the peak at 0.090 but cannot lift the trough; B2 compresses both ends together; C2 flattens to a near-constant 0.035–0.041 — by dimming most of the room to the level of its dimmest colour.

### 6.6 Assessment

| | A none | B palette-level | C post-Motion | D existing budget |
|---|---|---|---|---|
| Spread reduced (ambient, p95/p5) | — | yes (full ≈ 2.0×, half ≈ 1.5×) | yes (similar) | partly (peaks only) |
| Light given up | 0 | 13–28 % (half), 45–65 % (full) | 16–28 % (half), 32–56 % (full) | 5–24 % |
| Reaches bar zones / Spider lenses | — | **yes**, per colour | **no** (one dimmer; mean) | no |
| State / determinism | none | **none; pure function of colour** | per-fixture multiplier, needs time | one scale value (exists) |
| Pumping risk | — | none introduced | flutter 0.01–0.32 /s | release-limited |
| Respects Stage ceilings | — | yes (dimmers untouched) | yes if down-only | yes |
| Fights choreography | — | no — it changes colours, not the gesture's timing or shape | **yes** (re-dims gesture steps) | no |
| Raises dim hues | — | only to V = 1 (blue: 1.18×) | never | never |
| Production change | — | `ColorEngine` + profile field | new stage in `ShowDirector.Tick` | none |

**Does dark-hue headroom force global dimming?** Yes, and it is the central cost of B and C. Blue cannot be raised past V = 1, and at V = 0.85 there is only 1.18× of headroom. Equalising to blue means cutting green and yellow 5–10×; the study's targets (0.20–0.30) were set above blue's ceiling, so blue stays the dimmest and the others are cut toward it.

---

## 7. Results by fixture family

- **Washes (WL/WR, T-bars).** The hue effect is clearest here: S1/S3 spread 2.4× → 1.2–1.4× (full), 1.6–1.8× (half). The median max/min among lit washes is 1.2× in the WL/WR control but 1.9–3.0× in Immersive Glow, Living Gradient and Musical Undercurrent; corrections bring the latter two to ≈ 1.2–1.8× (so part of that difference is colour), while Immersive Glow barely moves (1.8–1.9×) — its difference is Stage's. Emitter decomposition (RGBLA) changes the spread little at the palette's saturations (T3 ≈ T2), more at full saturation. Effect of correction on the real emitters (Lime/Amber recruitment follows `min(R,G)`, so scaled-down colours recruit proportionally less) **[R]**.
- **Spot.** Not isolated in this study (it is inside the totals only). **Gap.**
- **Pixel Bar.** One master dimmer for eight zones, so a per-fixture dimmer correction (C) sees only the mean zone luma and leaves the zone-to-zone difference untouched (S2: 3.4× before and after C; B takes it to 1.3–1.6×). Whether that difference is a defect is the opposite question: a blue-to-yellow gradient *is* the design. In S5 the 18.9× is the gesture's lit/dark zones. A bar luminance rule would erase intent.
- **Spiders.** Within-frame lens spread is small (median 1.1×); variation is between times (S6 CV 0.38, 0.24 even with colour luma equalised). Spiders have one dimmer for eight lenses, the same limitation as the bar.
- **Lasers and haze.** Outside every model (a laser's brightness is in its bank bytes; the hazer emits no light). Not touched by any strategy.

---

## 8. Physical considerations and required calibration

| Observation **[Observed]** | What kind of problem | Where it can be addressed today |
|---|---|---|
| WL/WR generally acceptable at moderate intensity | none | — |
| T-bar LPC1218 washes too bright for the room | **Level**, per fixture | Per-fixture `StageFixtureRules.MaxIntensity` / `Ceiling`; per-fixture `RoomBrightnessBudget.FixtureWeights` for the budget. Not a colour issue; a hue correction would not fix it |
| Green much brighter than red or blue at low dimmer | **Per-emitter efficacy** (and possibly the fixture's dimmer curve) | `ColorMath` already has one gain (`RedGain` 1.4, noted in source as over- or under-correcting and "waiting on measurement"). The defensible form is one gain per emitter measured on the rig. This is Rig calibration, a different mechanism from hue-wander coordination — and it should be done *before* any luminance correction, because Aurora would otherwise correct against a wrong efficacy model |
| Pixel Bar at full output pleasant; 50 % faint | **Dimmer curve / level mapping** | Bar's Stage level and its own dimmer response. Not hue. Needs a lux or camera sweep of the bar's dimmer |

Why one global formula is insufficient: the wash (RGBLA, `RedGain`, Lime/Amber substitution), the Spot (RGBL, no Amber), the Spider (one emitter per lens) and the bar (continuous RGBWA mix, shared dimmer) turn the same commanded colour into different light, and their weights in the room differ (budget weights 1 / 0.6 / 1.2 / 2.0, the bar's explicitly "provisional and uncalibrated").

**Required measurements before any correction is tuned [R]** (each takes minutes with a phone camera on fixed exposure or a lux meter):
1. Per emitter, per fixture family: full drive of R, G, B, Lime, Amber (and White/UV on the bar) at dimmer 100 %, 50 %, 20 % — relative output. Gives efficacy *and* the dimmer curve.
2. A hue sweep at the catalogue's saturation and V = 0.85 on WL/WR, in the dark, with haze as played: does the room wander read as drift or as noise? Pair with the T2 timeline above.
3. Bar dimmer sweep 100 / 75 / 50 / 25 % — fixes the "faint at 50 %" question directly.
4. The room budget: with the existing budget off and then at the uncorrected median (D1), do the peaks stop being intrusive?

---

## 9. Architectural placement and recommendation

**Placement (if anything is built), in order of preference:**
1. **Existing infrastructure first.** Stage per-fixture `MaxIntensity` / `Ceiling`, the Room Brightness Budget as a peak limiter, and per-emitter calibration in `ColorMath`. No new code beyond measurement-driven constants.
2. **Palette level, in `ColorEngine`, opt-in.** The only placement that is stateless, deterministic, reaches every consumer (Stage rolls, bar gradients, paths, Spiders) and cannot fight Motion, because it acts before Stage and Motion exist. A pure function of the generated colour; no new component.
3. **Rejected:** a post-Motion pass (flutter, cannot see inside the bar or Spider frame, dims the choreography's own steps, adds a stage and state to `ShowDirector.Tick`); the Color/Stage merge point (already ruled out, S.3 row 2); a dedicated luminance-coordination engine (no evidence of a need that justifies a new general-purpose component).

**Runtime cost and determinism.** B is a handful of multiplications per colour per look generation or per tick; C needs a per-fixture state machine. B keeps determinism trivially; C needs fixed-step handling and is sensitive to tick timing.

**Studio.** B needs one `ColorProfile` field, and `ColorEngineControl.BuildProfile()` today **drops fields it does not know** (S.4.6) — that must be fixed first or a tuned profile would silently lose the setting. C would need a Stage field; the Stage control keeps its record.

**Goldens.** Any production correction changes palette or dimmer values. It is golden-safe only as an opt-in field whose default leaves output byte-identical; otherwise all 32 hashes re-pin, which this project treats as a decision, not a side effect.

### Recommendation

**A production correction is not justified yet.** The evidence supports: the effect is real in the model, mostly confined to ambient Vibes, slow, and expensive to remove (28–65 % of the light); whether it is *noticed* remains unmeasured **[R]**; and the physical complaints on record are level and calibration problems with existing homes.

**Staged plan, each step gated on the previous:**
1. **Measure** (§8, items 1–4). No code.
2. **Use the existing levers**: T-bar ceilings, bar level, budget cap, and a per-emitter gain table in `ColorMath` replacing `RedGain` (a Rig-level change with its own goldens in Rig/DMX, to be scoped separately).
3. **Only if hue wander is still intrusive:** `ColorProfile` gains a *hue-luminance balance* strength, **default 0, capped at 0.5**: `k = min((Lref/Y)^strength, 1/V)` on each generated role colour, `Lref` ≈ 0.30 on commanded luma. Expected cost at 0.5: up to ≈ 28 % less light (Stage bands re-read), spread 2.4× → 1.6–1.8×, zero state, hue and saturation exact. Prerequisite: fix `BuildProfile()`. Golden-safe at default.

---

## 10. Risks, assumptions, open decisions

**Assumptions.** Commanded values are what the fixtures receive, with no extra curve (true of the renderers; unknown inside the fixtures). Emitter efficacies are Rec. 709 plus guesses. Reference luminances untuned. B simulated post-hoc on final colours.

**Risks.**
- Equalising luminance is not the same as improving the show: blue rooms are dimmer *because blue is dimmer*; the contrast between roles is part of what makes a palette read.
- Scaled colours change Lime/Amber substitution on the wash in ways only the room can judge.
- The model understates green if the real green efficacy is high (T3g); a correction tuned on T2 would then under-correct.
- Spot, haze interaction and perceived brightness are not covered.
- Any added profile field meets the `BuildProfile()` field-dropping hazard.

**Open decisions for the operator.**
1. Run the room measurements (§8) before further luminance work?
2. Treat per-emitter calibration (generalising `RedGain`) as a separate Rig item ahead of any luminance work?
3. If a correction is still wanted after measuring: accept the opt-in, default-off, half-strength `ColorEngine` balance of §9 (rather than a post-Motion pass)?

**Readiness for S3 (MotionCue).** Unblocked. S3 does not depend on a luminance correction; the decisions here concern Color. One interaction to remember: a cue that lerps a gesture's brightness toward Stage's composed level (S.1.2) inherits whatever hue wander Color produces, and a future colour-level balance would sit upstream of it without interacting.

---

## Appendix — files

- `Aurora.Show.Tests/Measurement/Luminance.cs` — models, strategies, runner.
- `Aurora.Show.Tests/LuminanceStudyTests.cs` — instrument tests and the opt-in `RunStudy`.
- `artifacts/luminance/` — `baseline.md`, `compare.md`, `static.md`, `timeline.txt`, `runs.json`, `strategies.md` (regenerated by the command above).
