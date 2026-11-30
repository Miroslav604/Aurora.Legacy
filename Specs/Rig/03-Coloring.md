# Aurora.Rig — Coloring

Aurora.Rig owns the color mathematics that renderers need to convert semantic `RgbColor` intent into fixture-family-specific emitter channel values. It does not own show-level color planning, palette selection, or phase-driven color decisions — those belong to Aurora.Show.

> Aurora.Rig coloring = color space conversion + emitter routing + clamping.
> Aurora.Show coloring = palette selection + harmony models + beat-synchronised color plans.

---

## Show vs. Rig Responsibilities

| Responsibility | Owner |
|---|---|
| Palette selection (primary/secondary/accent hue positions) | Aurora.Show — ColorEngine |
| Harmony model selection (Analogous, Triadic, Complementary…) | Aurora.Show — ColorEngine |
| Beat-synchronised color plan refresh | Aurora.Show — ColorEngine |
| Phase/vibe intensity modulation | Aurora.Show — StageEngine |
| Color intent as `RgbColor` or `SegmentColors` in `FixtureIntent` | Aurora.Show → Aurora.Rig via RigIntent |
| RGB → RGBLA decomposition (Wash) | Aurora.Rig — WashRenderer via ColorMath |
| UV channel passthrough | Aurora.Rig — WashRenderer (from FixtureIntent.UV) |
| RGB → RGBL decomposition (Spot) | Aurora.Rig — SpotRenderer via ColorMath |
| RGB → RGBW conversion per lens | Aurora.Rig — SpiderRenderer |
| Per-lens hardware brightness calibration | Aurora.Rig — SpiderRenderer |
| Clamping all emitter floats to [0, 1] | Aurora.Rig — all renderers |

---

## EmitterColor (internal)

Return type of both decompositions. Does not cross the Show→Rig boundary.

```csharp
internal readonly record struct EmitterColor(
    float R,
    float G,
    float B,
    float Lime,
    float Amber,
    float UV);
```

A plain carrier with no members — clamping happens inside the decompositions, and nothing scales an `EmitterColor` because level is the fixture's own `Dimmer` field, applied by the hardware and never mixed into the colour math.

The struct is the union of what the two fixtures carry, so a decomposition leaves the channels its fixture does not have at 0: `DecomposeToRgbl` (Spot) always returns `Amber = 0`.

**UV note:** `UV` is **never set by either decomposition** — always 0 on return. `WashRenderer` assigns it afterward from `FixtureIntent.UV`. This separation is intentional: UV is an independent special-effect emitter, not part of color decomposition.

---

## RGB → RGBLA Decomposition

`ColorMath.DecomposeToRgbla` is an `internal static` method. It decomposes a `RgbColor` into the five color channels of a Wash fixture: R, G, B, Lime, Amber.

**Purpose:** Exploit the fixture's native Lime and Amber emitters where they can stand in for an RGB mix. There are two such cases, and one quantity covers both:

- **Saturated yellows and oranges** — replacing a mix of two wrong-coloured LEDs with one right-coloured one.
- **Desaturated colours** — filling in the spectrum that makes RGB-mixed white look thin. This is the case that matters most, because low saturation is where an RGB-only wash is at its worst.

This is a practical renderer for the known Betopper LPC1218 RGBLA+UV fixture. Calibration constants are static and not profile-driven. It is not a physically accurate spectral reconstruction engine — that would need measured chromaticity per emitter, which Aurora does not have.

### Algorithm

The decomposition hangs on one quantity: **`min(R, G)` — the colour's yellow content.** Lime and Amber are yellow-green and orange emitters, so that is precisely the part of a colour they are able to produce. There is no hue lookup, no branch on hue region, and therefore **no seam anywhere on the wheel**.

It lands correctly at every extreme on its own: pure red, pure green, pure blue, cyan and magenta all have zero yellow content and so recruit neither emitter, while yellow and white have the most and get the most help.

#### Step 1 — Extract the yellow content

```
extract = min(R, G) × SubstitutionDepth
```

If `extract == 0` the colour has no yellow content. Return early with RGB unchanged — pure reds, greens, blues, cyans and magentas pass through at exactly the drive requested.

#### Step 2 — Split by warmth

```
warmth = R / (R + G)
```

Which side of yellow the colour sits on: red-dominant leans Amber, green-dominant leans Lime, an even yellow splits evenly. Continuous, so there is no hue at which the mix jumps. Safe to divide — `extract > 0` implies both R and G are positive.

#### Step 3 — Assemble

```
R     = R − extract
G     = G − extract
B     = clamp(B − extract × (1 − BlueRetention))
Lime  = extract × (1 − warmth)
Amber = extract × warmth
UV    = 0            // assigned by WashRenderer from FixtureIntent.UV
```

The extracted amount is subtracted from the channels that contributed it — the same extract-then-subtract shape `SpiderRenderer` uses for White, so all three renderers reason about their extra emitters the same way. Because extraction can never exceed `min(R, G)`, neither R nor G can go negative.

### Constants

Both are estimates chosen to be audible-but-safe, not measurements. They are named constants so tuning is a matter of changing numbers rather than reworking the algorithm.

| Constant | Value | Meaning |
|---|---|---|
| `SubstitutionDepth` | `0.5` | How much of the yellow content is handed over. 0 reproduces RGB-only behaviour; 1 hands over everything it can. |
| `BlueRetention` | `1.0` | How much Blue survives substitution. The white-point control: 1 leaves Blue untouched and keeps the hue where the palette put it; lowering it trades blue away for a warmer white. |

**There is no per-emitter gain.** An earlier release multiplied the Wash's Red channel by `1.4` because a red die read weak on the rig (reported 2026-09-16, at a low-Brightness operating point Aurora no longer uses). That coefficient was never measured; it clipped every red above ~0.71 to full drive (so a catalogue red at Brightness 0.85 was indistinguishable from full red) and shifted the hue of every warm colour. It was removed; Red is passed at the drive the palette asked for. If the emitters turn out to differ in output, the defensible correction is one measured weight per emitter, added here deliberately.

### Examples

At `SubstitutionDepth = 0.5`, `BlueRetention = 1.0`:

**Pure red** `(1, 0, 0)` — no yellow content, early return:
```
EmitterColor(R=1, G=0, B=0, Lime=0, Amber=0)
```

**Partial red** `(0.5, 0, 0)` — same branch, passed through unchanged:
```
EmitterColor(R=0.5, G=0, B=0, Lime=0, Amber=0)
```

**Yellow** `(1, 1, 0)` — maximum yellow content, even split:
```
extract = 0.5, warmth = 0.5
EmitterColor(R=0.5, G=0.5, B=0, Lime=0.25, Amber=0.25)
```

**Orange** `(1, 0.5, 0)` — red-dominant, leans Amber:
```
extract = 0.25, warmth = 0.667
EmitterColor(R=0.75, G=0.25, B=0, Lime=0.083, Amber=0.167)
```

**Pure green** `(0, 1, 0)` — no Red, so no yellow content:
```
EmitterColor(R=0, G=1, B=0, Lime=0, Amber=0)
```
Lime is a yellow-green emitter, not a second green one; substituting here would pull the hue warm.

**White** `(1, 1, 1)` — maximum yellow content:
```
extract = 0.5, warmth = 0.5
EmitterColor(R=0.5, G=0.5, B=1, Lime=0.25, Amber=0.25)
```
Blue is untouched at the current white point (`BlueRetention = 1.0`).

**Low-saturation red** `(1, 0.65, 0.65)` — HSV(0°, 0.35, 1). Well below the single saturation the catalog currently authors (0.70), but reachable from Studio and Manual, so the arithmetic still has to hold here:
```
extract = 0.325, warmth = 0.606
EmitterColor(R=0.675, G=0.325, B=0.65, Lime=0.128, Amber=0.197) — a large share of the colour moves off the RGB dice
```

---

## Spot Color: RGBL Decomposition

### Rendering Philosophy

The Spot is a focused accent fixture aimed primarily at the mirror ball. It carries palette accent colors and creates vivid reflected highlights.

The Spot renderer optimizes for:
- beam clarity and saturation preservation
- vivid accent-color reproduction
- mirror-ball reflection punch

It does **not** attempt:
- physically accurate spectral reconstruction
- smooth atmospheric blending
- full-gamut emitter replacement

### Algorithm

`ColorMath.DecomposeToRgbl` — the same yellow-content primitive the Wash uses, with one emitter missing.

```
extract = min(R, G) × SubstitutionDepth        // same constant as the Wash
if extract == 0 → RGB passes through unchanged, Lime = 0

Lime = extract × (1 − R / (R + G))            // cool share only
R    = R
G    = G − Lime
B    = B
```

One difference from the Wash, deliberate: **no Amber emitter**, so only the cool share of the warm/cool split is realisable. The warm share has nowhere to go and stays in Red and Green. (Neither fixture applies any per-emitter gain.)

**The conservation invariant:** Lime is taken *entirely out of Green*, so `G + Lime` always equals the requested green and recruiting the emitter can never brighten the fixture. Red and Blue are never touched. This fixture lights the mirror ball rather than the room, so a hue that stays predictable is worth more than a spectrum that is fuller.

### Key Behavioral Properties

At `SubstitutionDepth = 0.5`:

- **Red, blue, magenta, cyan:** `Lime = 0` — no yellow content. Pure RGB passthrough, accent identity unaffected.
- **Pure green:** `Lime = 0`. No Red means no yellow content. Lime is a yellow-green emitter, not a second green one, and substituting here would pull the hue warm. The Wash treats pure green the same way.
- **Yellow** `(1,1,0)`: `Lime = 0.25`, `G = 0.75`.
- **Chartreuse** `(0.5,1,0)`: `Lime = 0.167`, `G = 0.833`. Green-leaning, so per unit of green drive more reaches Lime than at an even yellow.
- **White** `(1,1,1)`: `Lime = 0.25`, `G = 0.75`, `B = 1`. The same share as yellow — white has the most yellow content of anything.
- **Saturation:** preserved for all hues. R and B never reduced; G gives up exactly what Lime takes.

### What this replaced, and why

The previous algorithm reimplemented RGB→HSV inline and derived a `limeFactor` from a **six-branch hue table**, fronted by a hard rule at `S < 0.15` that pinned `limeFactor = 0.15`. Three problems, in increasing order of severity:

- **Duplicated conversion.** `RgbColor.ToHsv` already existed; the renderer carried a second, subtly different copy.
- **Three inconsistent heuristics.** Wash, Spot and Spider each reasoned about their extra emitters in an unrelated way, so nothing learned about one transferred to the others.
- **A real discontinuity.** The saturation rule was a step, not a ramp. At hue 240°, saturation `0.151` gave `Lime = 0` and saturation `0.149` gave `Lime ≈ 0.128` — roughly 33 DMX steps across two thousandths of saturation. Any slow desaturating blend crossed it and visibly jumped.

Keying off channel relationships rather than hue regions removes the branch and so removes the seam. Two output behaviours changed with the rewrite: pure green lost its Lime (it was `0.45 × G`), and white gained the full share instead of the token `0.15`. Both now match the Wash. A regression test sweeps saturation at hue 240° and asserts no adjacent step exceeds the sweep's own resolution.

---

## Spider Color: Per-Lens RGBW

### Rendering Philosophy

The Spider is a kinetic beam-array fixture. In Aurora's rig its job is articulated moving beams seen through haze, so its eight RGBW lenses are controlled one by one and their emitters mix freely: any palette colour — yellow, orange, cyan, magenta, a pastel — is reproduced by running the emitters it needs at the same time.

The Spider renderer is a **plain, neutral conversion**: no hue snapping, no saturation thresholds, no per-emitter correction. A single-emitter look (pure Red, Green, Blue or White) is not a mode: it is simply what those palette colours convert to. There is deliberately **no discrete mode** and none should be added; a discrete look is chosen by choosing the palette.

**History.** Between 2026-10-13 and the retirement of Spider C the renderer drove exactly one emitter per lens (nearest of R/G/B/W, at the colour's HSV value, with a 0.35 saturation threshold routing pale colours to White). It was introduced after physical testing found that mixed colours on the curtain-mounted Spiders reproduced as separate coloured dots, because each lens's four emitters sit apart. That fixture and mounting are gone: the two remaining Spiders are used as beam fixtures through haze, where the beams merge. Whether separate emitter dots are still visible at close range is a physical-validation item (see below).

### RGB → RGBW Conversion

```
W  = min(R, G, B)          // the neutral part of the colour
R' = R − W
G' = G − W
B' = B − W
```

Each lens converts independently from its own `SegmentColors` entry (or from `Color` when there are none). Properties:

- **Nothing is invented or lost.** `R' + W = R`, `G' + W = G`, `B' + W = B`, so neither hue nor peak brightness changes, and every channel stays in [0, 1].
- **Scaling is linear.** Dimming a colour scales every emitter by the same factor, so the emitter ratios (and thus the hue) are unchanged.
- **At most three emitters are lit**, and a colour with a zero channel has no white content (W = 0).
- Black gives all zeros.

Assumption, unmeasured: the White emitter's output equals the R+G+B it replaces. See "Remaining calibration" below.

| Requested colour | R' | G' | B' | W | Notes |
|---|---|---|---|---|---|
| Red `(1,0,0)` | 1 | 0 | 0 | 0 | single emitter, naturally |
| Green `(0,1,0)` | 0 | 1 | 0 | 0 | |
| Blue `(0,0,1)` | 0 | 0 | 1 | 0 | |
| White `(1,1,1)` | 0 | 0 | 0 | 1 | White emitter alone |
| Yellow `(1,1,0)` | 1 | 1 | 0 | 0 | Red + Green |
| Cyan `(0,1,1)` | 0 | 1 | 1 | 0 | Green + Blue |
| Magenta `(1,0,1)` | 1 | 0 | 1 | 0 | Red + Blue |
| Orange `(1,0.5,0)` | 1 | 0.5 | 0 | 0 | |
| Pink `(1,0.65,0.65)` | 0.35 | 0 | 0 | 0.65 | |
| Pastel `(0.9,0.8,0.8)` | 0.1 | 0 | 0 | 0.8 | |
| Catalogue red at Brightness 0.85 `(0.85,0,0)` | 0.85 | 0 | 0 | 0 | stays distinct from full red |

(Outer-lens values; centre lenses are further multiplied by 0.7.)

### Processing Order

Per lens, processing occurs in this order:

1. **RGB → RGBW conversion** — formula above
2. **Hardware calibration** — per-bar multipliers applied to RGBW (neutral)
3. **Ergonomic center-emitter attenuation** — applied after calibration
4. **Clamp** to [0, 1]

The DMX layer then writes the bytes and applies the LM80 activation-threshold lift (`Specs/Dmx/05-Mappers.md`); that lift is hardware compensation and is independent of the conversion here.

### Hardware Calibration

Static constants for the Betopper LM80 physical units, intended to compensate for per-unit brightness differences between bars. Not configurable at runtime.

**All eight are currently `1.00` — the calibration is inert.** The values this section used to document (Bar A ×0.82/0.95/1.10/1.15, Bar B ×1.00/0.88/0.78/0.42) were never measured, and an invented per-bar difference is worse than none: it makes the two bars deliberately disagree with no evidence that they do. They were unified pending measurement.

| Bar | R | G | B | W |
|---|---|---|---|---|
| Bar A (lenses A1–A4) | × 1.00 | × 1.00 | × 1.00 | × 1.00 |
| Bar B (lenses B1–B4) | × 1.00 | × 1.00 | × 1.00 | × 1.00 |

The constants stay in the code as named fields so restoring a real calibration is a matter of changing numbers rather than reworking `ApplyLens`.

### Ergonomic Center-Emitter Attenuation

Aurora's Spider fixtures are mounted vertically on T-bars. The two center emitters on each bar (A2, A3 on Bar A; B2, B3 on Bar B) point near eye level, which risks direct audience glare at close range.

Center emitters are intentionally rendered dimmer to reduce this risk:

| Lens position | Attenuation factor |
|---|---|
| Outer (A1, A4, B1, B4) | 1.0 — full output |
| Center (A2, A3, B2, B3) | 0.7 — attenuated |

The attenuation factor is applied to all four RGBW channels of the affected lenses after hardware calibration.

**This is ergonomic/glare behavior, not hardware correction.** It is baked into `SpiderRenderer` as a fixed constant and is kept for now as a separate consideration from colour: with the Spiders now used as beams the glare argument may be weaker, and it is a candidate for review once the rig is validated. It multiplies all four emitters equally, so it never changes a lens's hue.

---

## Colour Constants and Restrictions — Inventory

Every constant, transformation or restriction in Aurora.Rig's colour path, classified. "Unmeasured" means a plausible estimate that has never been checked against the fixture.

| Item | Where | Value | Class |
|---|---|---|---|
| `[0,1]` clamping of every emitter float | all renderers | — | Essential emitter conversion |
| Wash Lime/Amber extraction `min(R,G)` split by `R/(R+G)` | `DecomposeToRgbla` | — | Essential conversion (algorithm); effect on colour point **unmeasured** |
| `SubstitutionDepth` | `ColorMath` | 0.5 | **Unmeasured calibration** (shared by Wash and Spot) |
| `BlueRetention` | `ColorMath` | 1.0 | Neutral no-op; a white-point control waiting on measurement |
| Spot Lime from Green (cool share only) | `DecomposeToRgbl` | — | Essential conversion (no Amber emitter); conservation of `G + Lime` is a design choice |
| Pixel Bar White extraction `WhiteDepth` | `ColorMath` | 0.5 | **Unmeasured calibration** |
| Pixel Bar Amber extraction `AmberDepth` | `ColorMath` | 0.5 | **Unmeasured calibration** |
| Spider White extraction `min(R,G,B)` | `SpiderRenderer` | depth 1.0 | Essential conversion; assumes White ≈ the RGB it replaces (**unmeasured**) |
| Spider per-bar `Bar_R/G/B/W` | `SpiderRenderer` | 1.0 | Neutral placeholders — inert |
| Spider centre-lens attenuation | `SpiderRenderer` | 0.7 | **Ergonomic/glare**; applies to all emitters equally |
| Segment lists padded with black / truncated to 8 | Spider, Pixel Bar renderers | — | Structural |
| Spot strobe suppressed | `SpotRenderer` | — | Hardware fact (the 5-channel mode has no strobe channel); the renderer additionally forces 0 |
| Wash `RedGain` | — | ~~1.4~~ | **Removed** (unmeasured, clipped reds) |
| Spider discrete classification and `WhiteSaturationThreshold` | — | ~~0.35~~ | **Removed** (experimental; superseded by the physical setup) |
| Laser enable-byte derivation (CH1 128/255/0, CH18) | `LaserRenderer` | — | Verified hardware behaviour (`Specs/Rig/07-Laser.md`) |
| `RgbColor.LerpHsv` achromatic threshold | `RgbColor` | 0.01 saturation | Essential (prevents a fabricated hue on greys) |

Not Rig, but relevant to colour: Aurora.Show currently restricts Strobe to the Wash, forces `White` for the strobe-white treatment, and carries intensity in both colour value and `Dimmer`. Those are Show decisions and out of scope here.

### Remaining calibration (needs the rig)

- Relative output of each Wash emitter (R, G, B, Lime, Amber) and the colour point of Lime/Amber — decides whether `SubstitutionDepth` 0.5 and `BlueRetention` 1.0 are right, and whether Wash white is neutral (currently R 0.5, G 0.5, B 1, Lime 0.25, Amber 0.25).
- Whether the Spider's White emitter matches the RGB it replaces, and whether the four emitters in a lens merge at beam distance or show as dots.
- Pixel Bar `WhiteDepth` and `AmberDepth`.
- Whether the Spider centre-lens 0.7 is still wanted.
