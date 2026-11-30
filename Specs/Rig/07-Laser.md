# Aurora.Rig — Laser Channel Semantics

Evidence-backed channel model for the 34-channel pattern laser fixtures (Laser F, Laser B), based on direct hardware testing of the Ehaho L2600-style dual-bank vector laser. Observed behavior takes precedence over the manufacturer manual.

---

## Architecture

The fixture exposes two independent projection banks composited through a shared scanner:

```text
Projection Bank A (CH1–17)
        +
Projection Bank B (CH18–34)
        ↓
Shared Laser Scanner Compositor
        ↓
Final Laser Output
```

Both banks can render simultaneously. Each bank has its own content selection, transform, color, and drawing engine. The compositor merges both banks onto a single physical scanner.

---

## Enable Semantics

CH1 is both the master output gate and the Bank A participation gate. CH18 is the Bank B participation gate.

| CH1   | CH18  | Result              |
|------:|------:|---------------------|
| 0     | any   | all off             |
| 1–254 | 0     | Bank A only         |
| 1–254 | 1–255 | Bank A + Bank B     |
| 255   | 0     | all off             |
| 255   | 1–255 | Bank B only         |

**CH1=255 disables Bank A but still allows Bank B when CH18 > 0.** This differs from the manufacturer manual and is based on direct observation.

Operational logic:
```csharp
bool bankAVisible = ch1 >= 1 && ch1 <= 254;
bool bankBVisible = ch18 > 0 && ch1 != 0;
bool outputVisible = bankAVisible || bankBVisible;
```

### LaserRenderer Enable Mapping

The enable byte for each bank cannot be computed independently because CH1 controls both the master gate and Bank A participation. `LaserRenderer` must derive CH1 from both `BankA.Enabled` and `BankB.Enabled` together:

| BankA.Enabled | BankB.Enabled | CH1 | CH18 |
|---|---|---:|---:|
| true  | true  | 128 | 128 |
| true  | false | 128 | 0   |
| false | true  | 255 | 128 |
| false | false | 0   | 0   |

128 is used as the canonical active value for both CH1 and CH18. Any value in 1–254 is valid for CH1 Bank A activation; any value in 1–255 is valid for CH18.

---

## Scanner Budget Constraint

Simple and procedural geometry compositions are stable under simultaneous bank rendering. Two simultaneous `MovieFrameAnimation` banks flicker due to scanner point-budget exhaustion.

**Avoid:** `MovieFrameAnimation` + `MovieFrameAnimation`

**Prefer:**
- `MovieFrameAnimation` + `SupportSceneGeometry`
- `MovieFrameAnimation` + `StaticGeometry`
- `ProceduralGeometryAnimation` + `ProceduralGeometryAnimation`
- `StaticGeometry` + any animation

| Composition | Result |
|---|---|
| StaticGeometry + StaticGeometry | stable |
| ProceduralGeometryAnimation + ProceduralGeometryAnimation | stable |
| simple rotating/zooming shapes on both banks | stable |
| SupportGeometry + MovieFrameAnimation | stable — intended scene composition |
| StaticGeometry + MovieFrameAnimation | generally stable |
| MovieFrameAnimation + MovieFrameAnimation | both visible, but flicker increases |

`LaserRenderer` does not enforce the budget — it renders whatever intent it is given. Neither does Aurora.Show: its two banks are authored independently, so clip + clip is now expressible. It used to be unreachable by construction, because bank B could only ever hold a clip's static support frame; that guarantee was bought with a derivation model that also produced mirrored and counter-drifting twins, which through this one aperture read as clutter (see `Specs/07-Profiles.md`, "One bank by default"). The trade was accepted: the operator is the only author of a second bank, the flickering row above is the documented reason not to stack two clips, and the catalog guards the one composed pairing it ships — a clip named as another's `ComposesWith` is a single frame.

---

## Channel Mapping

Both banks have identical channel roles, offset by 17:

| Semantic Concept                  | Bank A | Bank B | Semantic Field                  |
|-----------------------------------|-------:|-------:|---------------------------------|
| Enable / bank gate                | CH1    | CH18   | `Enabled`                       |
| Primary scale / bounds            | CH2    | CH19   | `Transform.BoundaryScale`       |
| Content bank selector             | CH3    | CH20   | `Pattern.Group`                 |
| Content frame / pattern selector  | CH4    | CH21   | `Pattern.Select`                |
| Uniform zoom                      | CH5    | CH22   | `Transform.Zoom`                |
| Rotation                          | CH6    | CH23   | `Transform.Rotation`            |
| X movement                        | CH7    | CH24   | `Transform.X`                   |
| Y movement                        | CH8    | CH25   | `Transform.Y`                   |
| X distortion                      | CH9    | CH26   | `Transform.XDistortion`         |
| Y distortion                      | CH10   | CH27   | `Transform.YDistortion`         |
| Palette remap                     | CH11   | CH28   | `Color.PaletteRemap`            |
| Color animation / fixed color     | CH12   | CH29   | `Color.ColorAnimation`          |
| Line / dot rendering balance      | CH13   | CH30   | `LineStyle.SampleRendering`     |
| Drawing progress / hold           | CH14   | CH31   | `Drawing.HoldDuration`          |
| Drawing playback mode / speed     | CH15   | CH32   | `Drawing.AnimationMode`         |
| Zoom shrink depth limiter         | CH16   | CH33   | `Transform.ZoomDepthLimit`      |
| Cyclic secondary scale quantizer  | CH17   | CH34   | `Transform.CyclicGrating`       |

`LaserRenderer` maps each `LaserProjectionBankIntent` field to its corresponding channel offset. See `Specs/Rig/04-Renderers.md` for the translation algorithm.

---

## Content Hierarchy

CH3/CH20 and CH4/CH21 form a two-level content hierarchy — not a flat pattern index.

```text
CH3 / CH20 = content bank selector (broad category)
CH4 / CH21 = frame or pattern selector within that bank
```

### CH3 / CH20 — Content Bank Selector

| CH3 Range | Content Bank              |
|-----------|--------------------------|
| 0–239     | Movie/animation bank      |
| 240–255   | Static geometry bank      |

To use movie content: set CH3 to any value 0–239, then select frame with CH4.  
To use geometry content: set CH3 to any value 240–255, then select pattern with CH4.

---

## Movie / Animation Content Bank

```text
CH3 = 0–239 (any value)
CH4 = frame index
```

### Movie-Frame Catalog

| CH4 Range | Content Type             | Description                                                         |
|-----------|--------------------------|---------------------------------------------------------------------|
| 0–30      | FrameSequenceAnimation   | Dolphin swim/jump cycle. CH4=0 first frame, CH4=30 last frame.     |
| 31        | StaticSymbol             | Standing ostrich. Establishes subject for scene composition.        |
| 32        | SupportSceneGeometry     | Ground lines. Two wiggly horizontal lines; intended ground for ostrich. |
| 33–47     | FrameSequenceAnimation   | Running ostrich loop. Designed to compose with CH4=32 on the other bank. |
| 48–55     | FrameSequenceAnimation   | Bear + butterfly interaction narrative.                             |
| 56        | StaticSymbol             | Butterfly. Static; suitable for transform-driven motion.            |
| 57        | StaticSymbol             | Flower. Static.                                                     |
| 58–73     | FrameSequenceAnimation   | Dancer body dissolves into pearls and drops off screen. Best as one-shot or ping-pong transition FX rather than continuous loop. |
| 74        | StaticSymbol             | Winged hearts entry frame — two hearts visible at edges only.       |
| 75–128    | FrameSequenceAnimation   | Two winged hearts flap wings and orbit each other. Suitable as ambient loop. |
| 129–148   | FrameSequenceAnimation   | Girl dancer with readable clothing detail.                          |
| 149–196   | FrameSequenceAnimation   | Ribbon/belly dancer. White body with cyan and red accents.          |
| 197–234   | FrameSequenceAnimation   | Breakdancer. Colourful clothing.                                    |
| 235–255   | Hold/buffer              | Static final pose. Not meaningful animation content; do not expose. |

### Recommended Playback per Category

| Category                | Examples                         | Recommended Playback |
|-------------------------|----------------------------------|----------------------|
| Creature locomotion     | Dolphin, ostrich                 | ForwardLoop          |
| Scene composition       | Ostrich + ground (two-bank)      | Authored scene       |
| Interaction narrative   | Bear + butterfly                 | OneShot or short loop|
| Transformation cinematic| Dissolving dancer (58–73)        | OneShot or PingPong  |
| Ambient decorative      | Winged hearts (75–128)           | ForwardLoop          |
| Human performance       | Girl dancer, belly dancer, breakdancer | ForwardLoop    |
| Static symbol           | Butterfly (56), flower (57)      | Static or externally transformed |
| Hold/buffer             | 235–255                          | Never expose         |

---

## Static Geometry Content Bank

```text
CH3 = 240–255 (any value)
CH4 = geometry/pattern selector
```

### Static Geometry Catalog Structure

| CH4 Range  | Content                                        |
|------------|------------------------------------------------|
| 0–79       | Static, support, and procedural geometry       |
| 80–96      | FrameSequenceAnimation: cell division / multiplying circles |
| 97–120     | FrameSequenceAnimation: tunnel / warp toward dot |
| 121–127    | Fallback simple primitives (square, triangle, diamond, etc.) |
| 128–255    | Empty / reserved — no visible output           |

The static geometry bank is not semantically ordered. Adjacent values may differ by palette, scale, orientation, segmentation, or spatial placement. Some entries are support layers designed for two-bank scene composition. Raw DMX values should not be used as semantic names.

---

## Content Catalog

`LaserContentCatalog` (Aurora.Rig) is the single place where this fixture's content bytes are named. It exists because `LaserIntent` carries fixture-native values — `Pattern.Group`, `Pattern.Select`, `Transform.Rotation` and friends are bytes, not abstract units — and Aurora.Show must not author byte literals.

The catalog holds fixture knowledge only, never artistic choice:

- **Clips** — named movie-frame sequences from the catalog above: name, group, first frame, frame count, and the playback style the content was authored for. A clip may also name another clip it was drawn to share a fixture with (`ComposesWith` — the running ostrich stands on the ground lines). The support layer is still an ordinary clip on an ordinary second bank, not a companion-frame mechanism; what changed is that `ComposesWith` is now **applied rather than merely suggested**. Both the Rig page and the Effects editor put the named clip on bank B whenever its subject is selected, so the name must resolve.
- **Selectable clips** — `SelectableClips` is `Clips` minus every clip that some other clip names in `ComposesWith`. Pickers bind to this; `Clips` keeps everything so a composition can still resolve its support layer by name. The distinction is derived from the `ComposesWith` references rather than declared on the record, so a clip cannot be marked a support layer while nothing composes with it, nor be referenced and still offered as a standalone look. Bare ground lines are real content and a bad look — hence in one list and not the other.
- **Geometry patterns** — `LaserGeometryPattern` (`Name`, `Select`): a curated, named subset of the static geometry bank. The bank is not semantically ordered and its upper range is empty, so only verified-usable shapes are listed. Names come from `Specs/Fixtures/Ehaho-L2600-Behavioral-Model.md`, "Selected Static Geometry Observations", which describes all 25 — the same table the curation was drawn from. What the curation dropped is wider than the empty and animation ranges: also near-duplicate line variants, incomplete frames (byte 12's square with a missing side, byte 17's octagon with a missing segment), single-dot primitives, and multi-shape layout variants. Whether some of those earn a place back is an open question, not a settled exclusion.

**The list is held in selector order, and that is load-bearing.** The show cycles geometry by stepping it, the Rig page's shape stepper indexes it, and bank B offsets into it by half its length — so sorting by name would silently change what the show emits at each step and move shapes out from under an operator who has learned where they sit. `Aurora.Rig.Tests` asserts ascending selector order alongside unique, non-blank names. Naming is not reordering.

**The curated list is a fraction of what the bank holds, by choice and by accident.** The observations table documents 67 working selectors; 25 are exposed. Unexposed-but-working includes the whole 121–127 primitive range — triangle (123), diamond (125), square (126), three circles (124), chevrons (127) — which is an omission rather than a decision, plus the low-range support lines, half-circles, incomplete frames and dot layouts. A further 18 selectors (46–49, 53, 54, 56, 57, 69–71, 73–79) appear nowhere in the table and have never been observed; they are unknown, not empty, since the empty range starts at 128 — hardware-confirmed 2026-09-30, and since all 18 sit below it, the geometry vocabulary is bounded at 0–127. The Rig page's Shape slider reaches every one of them, so no catalog widening and no raw-selector mode over `LaserIntent.RawChannels` was needed. Tracked in `BACKLOG.md`.

**`LastAddressableSelect` is a function of the bank, not a constant.** The geometry bank's last addressable selector is 127 and the movie bank's is 234 — above those the fixture emits nothing. `FrameSelect` clamps against it, and the Rig page's Shape slider takes its maximum from it so that none of the slider's travel is silently dark. Any new control that lets the operator move `Pattern.Group` has to ask rather than assume.

Note also that the geometry bank is not the fixture's whole shape vocabulary: the movie bank's single-frame symbols (Butterfly, Flower, Ground Lines) are shapes reached as `Clips` from Animation mode, and the transform pipeline alters apparent shape rather than only position — CH9/CH10 distortion collapses any shape to a line and cycles its aspect ratio.

**Nine of the names are unconfirmed.** Bytes 0, 2, 3, 6, 7, 10, 11, 18 and 25 are circle variants the observations separate only by segment count, size and brightness; those descriptions fix each shape's identity but not a name that reads at a glance. They are marked `unconfirmed` in the catalog and are what the commissioning session is for. The nine are named `Circle …` rather than `… Circle` on purpose: nine names ending in the same word are indistinguishable in a one-line readout, so the prefix puts the distinguishing word in a consistent place. There is no `Provisional` field on the record — the distinction stops existing after the session, and nothing behaves differently on it.
- **Named motion levels** — `LaserMotion` (Off / Slow / Medium / Fast) mapped onto the byte ranges documented in Channel Behavioral Details below.
- **Named colour treatments** — `LaserColorTreatment`: `Native`, the seven solid colours, and the two animated palettes.

### Laser colour is a fixed, discrete set

A laser is not a wash and cannot be treated as one. Its colour comes from combining a few diodes, so CH12 offers exactly **seven** solid colours — red, lime, green, cyan, blue, pink, white — with nothing in between them. There is no laser equivalent of a wash's continuous hue field.

Two consequences bind the whole system:

- **No `RgbColor` ever reaches a laser.** `ColorPalette` describes hues that laser hardware mostly cannot produce, so laser colour is deliberately excluded from it (see `03-Show.md`). Aurora.Show names a treatment; it never converts a palette colour into a laser colour, because most such conversions would have to round to something visibly different.
- **`LaserColorTreatment` enumerates the gamut, not a preference.** `LaserContentCatalog.SolidColors` lists all seven so callers can enumerate what exists. The enum grows only when the fixture documentation does.

For content whose own palette is worth keeping — most movie clips are authored multicolour — `Native` is the right choice, and CH11's palette-family remap is the tool for nudging it toward a colour scheme without flattening it to one colour.

Aurora.Show names content (`"Winged Hearts"`, `LaserMotion.Slow`) and the catalog supplies the bytes. Aurora.UI's manual laser controls read the same catalog, so operator-facing pattern lists and show-authored looks can never disagree about what a name means.

Frames 235–255 of the movie bank are hold/buffer and must not appear in any clip. Nothing outside the catalog is addressable except through `LaserIntent.RawChannels`.

---

## Channel Behavioral Details

### CH2 / CH19 — Primary Scale / Bounds Controller

| Range   | Behavior                                        |
|---------|-------------------------------------------------|
| 0       | Native/full size                                |
| 0–49    | Progressive shrink                              |
| 49      | Smallest / dot                                  |
| 50      | Reset to native                                 |
| 50–99   | Repeats shrink cycle                            |
| 100–149 | Repeats shrink cycle                            |
| 150–159 | Native/full size                                |
| 160–199 | Expands up to ~2×; clips outside scan field     |
| 200–209 | Native/full size                                |
| 210–249 | Expands up to ~2×; clips                        |
| 250–255 | Native/full size                                |

Applies equally to movie-frame and geometry content.

---

### CH5 / CH22 — Uniform Zoom

| Range   | Behavior                                        |
|---------|-------------------------------------------------|
| 0–127   | Static scale — pattern size fixed               |
| 128–159 | Dynamic zoom out; speed increases with value    |
| 160–191 | Dynamic zoom in; speed increases with value     |
| 192–223 | Dynamic zoom in/out; speed increases            |
| 224–255 | Dynamic zoom rotation / zoom motion; speed increases |

Applies equally to movie-frame and geometry content. Each bank zooms independently.

---

### CH6 / CH23 — Rotation

True geometric rotation. Banks A and B rotate independently and can spin in opposite directions. Composes with zoom.

---

### CH7–8 / CH24–25 — X / Y Translation

| Range   | Behavior                                                    |
|---------|-------------------------------------------------------------|
| 0–127   | Static offset                                               |
| 192–223 | Movement in negative direction; speed varies by value       |
| 224–255 | Movement in positive direction; speed varies by value       |

Low-speed movement may exit the visible field and hold at the edge. High-speed movement wraps and reappears. Movie frames may appear to move asymmetrically if the authored frame is off-center.

---

### CH9–10 / CH26–27 — X / Y Distortion

Non-uniform axis distortion. Can collapse shapes into lines along an axis. With both CH9 and CH10 active, the shape cycles through aspect-ratio distortion:

```text
horizontal line → normal shape → vertical line → normal shape
```

Applies equally to movie-frame content.

---

### CH11 / CH28 — Palette Remap

CH11 is a **palette remap** channel, not a simple fixed-color override. It consists of four 64-value palette groups. Inside each group the first values produce multicolor palettes with decreasing color count; the upper values produce a two-color remap.

| CH11 Range | Behavior                                              |
|------------|-------------------------------------------------------|
| 0          | Native palette                                        |
| 1–63       | Palette group 0: multicolor → two-color remap         |
| 64–127     | Palette group 1: yellow/blue palette family           |
| 128–191    | Palette group 2: cyan/pink palette family             |
| 192–255    | Palette group 3: white/red palette family             |

`0` preserves native palette. CH11 and CH12 interact: CH11 constrains the palette family; CH12 animates within or across that palette space.

---

### CH12 / CH29 — Color Animation / Fixed Palette Color

| CH12 Range | Behavior                                              |
|------------|-------------------------------------------------------|
| 0–7        | Native/static palette                                 |
| 8–15       | Fixed red                                             |
| 16–23      | Fixed lime / yellow-green                             |
| 24–31      | Fixed green                                           |
| 32–39      | Fixed cyan                                            |
| 40–47      | Fixed blue                                            |
| 48–55      | Fixed pink                                            |
| 56–63      | Fixed white                                           |
| 64–95      | Whole-shape RGB cycle; speed increases                |
| 96–127     | Whole-shape pink/lime/cyan cycle; speed increases     |
| 128–159    | Whole-shape full-color including white cycle; speed increases |
| 160–255    | Segmented/chasing color modes                         |

`0` preserves native palette.

---

### CH13 / CH30 — Line / Dot Rendering Balance

| CH13 Range | Behavior                                              |
|------------|-------------------------------------------------------|
| 0          | Native/normal line rendering                          |
| 1–63       | Increasing dot/point emphasis; lines fade             |
| 63         | Maximum dot emphasis; strong flicker risk             |
| 64–255     | Repeats same pattern in cycles of 64                 |

High CH13 values increase scanner complexity and flicker, especially on movie-frame content. Avoid high values on movie-frame animations.

---

### CH14 / CH31 — Drawing Progress / Hold Parameter

Behavior depends on CH15 mode. At CH15=0 (manual mode), CH14 controls the draw-reveal progress manually — value 3–103 draws content progressively like an artist sketching. In automatic drawing modes (CH15 ≥ 128), CH14 controls the hold duration after the draw cycle completes.

---

### CH15 / CH32 — Drawing Playback Mode and Speed

| CH15 Range | Behavior                                              |
|------------|-------------------------------------------------------|
| 0–127      | Manual drawing mode; CH14 controls progress directly  |
| 128–159    | Auto-draw/reveal; speed increases with value          |
| 160–191    | Full render, then erase; speed increases              |
| 192–223    | Two-sided erase/draw ping-pong; speed increases       |
| 224–255    | One-sided erase/draw ping-pong; speed increases       |

Drawing effects work on both geometry and movie-frame content. Prefer static symbols and simple geometry for drawing effects. Use cautiously on movie-frame animations.

---

### CH16 / CH33 — Zoom Shrink Depth Limiter

Limits how much a pattern shrinks during autonomous zoom animation (CH5 ≥ 128).

| CH16 | Behavior                                       |
|-----:|------------------------------------------------|
| 0    | Full shrink to a dot                           |
| 128  | Shrink to roughly half size                    |
| 255  | No shrink; other zoom transforms continue      |

---

### CH17 / CH34 — Cyclic Secondary Scale Quantizer

Repeats every 20 DMX values. Progressively shrinks the pattern within each cycle.

| CH17 Range | Behavior                      |
|------------|-------------------------------|
| 0          | Native/full size              |
| 1–19       | Progressive shrink            |
| 20         | Reset to native               |
| every 20 values | Cycle repeats           |

---

## Composition Guidance

**Allowed by default:**

```text
StaticGeometry + StaticGeometry
ProceduralGeometryAnimation + ProceduralGeometryAnimation
MovieFrameAnimation + SupportSceneGeometry   ← authored scene pattern
MovieFrameAnimation + StaticGeometry
MovieFrameAnimation + SimpleProceduralGeometry
```

**Avoid by default:**

```text
MovieFrameAnimation + MovieFrameAnimation    ← flicker under scanner budget
MovieFrameAnimation + high CH13 point sampling
Heavy drawing effects on both banks simultaneously
```

Special authored two-bank scenes (such as the ostrich + ground example) should be explicit named presets, not automatically generated combinations.

---

## Remaining Unknowns

- Confirmation of the nine `unconfirmed` circle-family names, and whether tags (support layer, point array, procedural) earn a place on `LaserGeometryPattern` — nothing reads them yet, so none were added.
- Exact scanner point-budget thresholds that trigger flickering.
- Whether any channels share global state across both banks.
- Whether some pattern families are bank-specific.
- Exact compositor implementation in fixture firmware.
- Whether hardware revisions differ in channel behavior.

---

## Raw Channel Escape Hatch

`LaserIntent.RawChannels` provides a 34-byte verbatim override for experimentation, diagnostics, and effects not yet modeled semantically. When non-null with exactly 34 bytes, `LaserRenderer` copies it verbatim, bypassing all semantic translation. Aurora.Show should use the raw path only when the semantic model is insufficient.
