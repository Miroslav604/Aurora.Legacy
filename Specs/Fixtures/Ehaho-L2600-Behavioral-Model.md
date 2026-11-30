# Aurora Laser 34CH Behavioral Model

## Status

This document captures the current empirical behavioral model for the Ehaho-style 34-channel RGB animation laser used by Aurora.

It is based on direct fixture testing through Aurora/legacy manual DMX control. It intentionally prioritizes observed behavior over the manufacturer manual, because the manual contains ambiguous, mistranslated, or behaviorally incomplete descriptions.

This is not a firmware specification. It is a practical implementation model for Aurora.

---

## Core Finding

The laser is not a normal RGB fixture and should not be modeled as a simple color/dimmer/effect device.

It behaves as:

```text
A dual-bank vector content renderer
with embedded static geometry,
authored movie-frame animations,
post-content transform effects,
palette remapping,
drawing effects,
and a shared scanner/compositor budget.
```

The most important architectural conclusion is:

```text
Bank A: CH1-17
Bank B: CH18-34

Both banks are semantically mirrored.
Both banks can render simultaneously.
Both banks have independent transforms/effects.
Both feed one shared laser scanner/compositor.
```

---

## High-Level Architecture

```text
DMX Universe
  -> Bank A content/effects pipeline (CH1-17)
  -> Bank B content/effects pipeline (CH18-34)
  -> shared scanner compositor
  -> final projected laser output
```

This disproves earlier assumptions that:

- Bank B is only an animation mode.
- CH18-34 are not true mirrors.
- Only one bank can render at a time.
- Bank B overrides Bank A.

Observed behavior confirms:

- Bank A can render geometry and movie-frame animations.
- Bank B can render geometry and movie-frame animations.
- Bank A and Bank B can render simultaneously.
- Bank A and Bank B can independently zoom, rotate, translate, distort, colorize, and draw.
- Two simple/procedural geometry animations can run in parallel normally.
- Two complex movie-frame animations can render simultaneously but visibly flicker.

---

## Bank Layout

| Semantic Concept | Bank A | Bank B |
|---|---:|---:|
| Enable / bank gate | CH1 | CH18 |
| Primary scale / bounds | CH2 | CH19 |
| Content bank selector | CH3 | CH20 |
| Content frame / pattern selector | CH4 | CH21 |
| Uniform zoom | CH5 | CH22 |
| Rotation | CH6 | CH23 |
| X movement | CH7 | CH24 |
| Y movement | CH8 | CH25 |
| X distortion | CH9 | CH26 |
| Y distortion | CH10 | CH27 |
| Palette remap | CH11 | CH28 |
| Color animation / fixed color mode | CH12 | CH29 |
| Line/dot rendering balance | CH13 | CH30 |
| Drawing progress / hold parameter | CH14 | CH31 |
| Drawing playback mode / speed | CH15 | CH32 |
| Zoom shrink depth limiter | CH16 | CH33 |
| Cyclic secondary scale quantizer | CH17 | CH34 |

---

## Enable Semantics

### Observed Behavior

| CH1 | CH18 | Result |
|---:|---:|---|
| 0 | any | all off |
| 1-254 | 0 | Bank A only |
| 1-254 | 1-255 | Bank A + Bank B |
| 255 | 0 | all off |
| 255 | 1-255 | Bank B only |

### Interpretation

CH1 is both:

- master output gate, and
- Bank A participation gate.

CH18 is:

- Bank B participation gate.

Operational logic:

```csharp
bool bankAVisible = ch1 >= 1 && ch1 <= 254;
bool bankBVisible = ch18 > 0 && ch1 != 0;
bool outputVisible = bankAVisible || bankBVisible;
```

Special case:

```text
CH1 = 255 disables Bank A but still allows Bank B if CH18 > 0.
```

This differs from the manual wording and is based on direct observation.

---

## Content Hierarchy

The most important content discovery is that CH3/CH20 and CH4/CH21 form a hierarchy.

```text
CH3 / CH20 = content bank/category selector
CH4 / CH21 = frame/pattern selector inside that bank
```

### CH3 / CH20 Content Bank Selector

Observed with CH4 = 0:

| CH3 Range | Observed Content | Interpretation |
|---|---|---|
| 0-239 | first dolphin frame | movie/animation content bank |
| 240-255 | circle | static geometry content bank |

This means CH3 is not merely a pattern group. It selects the broad content bank.

---

# Movie / Animation Content Bank

Use:

```text
CH3 = 0-239
CH4 = frame index
```

Equivalent for Bank B:

```text
CH20 = 0-239
CH21 = frame index
```

## Confirmed Movie-Frame Catalog

| CH4 Range | Content Type | Semantic Meaning | Notes |
|---|---|---|---|
| 0-30 | FrameSequenceAnimation | Dolphin locomotion | Dolphin swim/jump cycle. CH4=0 first frame, CH4=30 last frame. |
| 31 | Setup / subject frame | Standing ostrich | Establishes ostrich subject. |
| 32 | SupportSceneGeometry | Ground lines | Two horizontal wiggly lines, intended as ground for ostrich. |
| 33-47 | FrameSequenceAnimation | Ostrich locomotion loop | Running ostrich loop. Designed to compose with CH4=32 ground on the other bank. |
| 48-55 | FrameSequenceAnimation | Bear + butterfly interaction | Narrative interaction scene. CH4=55 last frame. |
| 56 | StaticSymbol | Butterfly | Static butterfly icon. May be intended for transform-driven motion in demo scenes. |
| 57 | StaticSymbol | Flower | Static flower icon. |
| 58-73 | FrameSequenceAnimation | Abstract dancer dissolve | Dancer body turns into pearls/particles and drops off screen. Better as one-shot/ping-pong/transition FX than continuous loop. |
| 74 | Intro frame | Winged hearts entry | Two winged hearts enter stage from left/right edges; only halves visible at edges. |
| 75-128 | FrameSequenceAnimation | Winged hearts ambient choreography | Two blue winged hearts flap wings and orbit/gravitationally move around each other. |
| 129-148 | FrameSequenceAnimation | Human dancer | Readable girl dancer; blond hair, red top/shorts, pink shoes. |
| 149-196 | FrameSequenceAnimation | Ribbon / belly dancer | White body, cyan bra/scarf, red ribbon/veil arcs. |
| 197-234 | FrameSequenceAnimation | Breakdancer | Yellow baseball cap, red hoodie, white pants, yellow shoes. Breakdance choreography. |
| 235-255 | Hold / buffer | Static final pose | Same final pose repeats; not meaningful animation content. |

## Movie Content Types

Observed animation categories:

| Category | Examples | Recommended Playback |
|---|---|---|
| Creature locomotion | Dolphin, ostrich | forward loop |
| Scene locomotion | Ostrich + ground | authored two-bank scene |
| Interaction narrative | Bear + butterfly | one-shot or short loop |
| Transformation cinematic | Dissolving dancer | one-shot or ping-pong |
| Ambient decorative choreography | Winged hearts | forward loop / ambient |
| Human performance | Girl dancer, belly/ribbon dancer, breakdancer | forward loop |
| Static symbol | Butterfly, flower | static or externally transformed |
| Hold/buffer | 235-255 | do not expose as meaningful content |

---

# Static Geometry Content Bank

Use:

```text
CH3 = 240-255
CH4 = geometry/pattern selector
```

Equivalent for Bank B:

```text
CH20 = 240-255
CH21 = geometry/pattern selector
```

## Observed Static Geometry Catalog Structure

High-level structure:

| CH4 Range | Meaning |
|---|---|
| 0-79 | static/support/procedural geometry catalog |
| 80-96 | movie-frame clip: cell division / multiplying circles |
| 97-120 | movie-frame clip: tunnel / warp toward red dot |
| 121-127 | fallback/simple primitive set |
| 128-255 | empty / unused |

Important: the static geometry bank still contains some authored frame-sequence clips. Therefore the fixture is not cleanly split into “geometry bank” vs “animation bank.” It is a hybrid content library.

## Selected Static Geometry Observations

| CH4 | Observed Pattern | Classification |
|---:|---|---|
| 0 | segmented multicolor circle | StaticGeometry |
| 1 | segmented multicolor star | StaticGeometry |
| 2 | circle with 4 colored segments | StaticGeometry |
| 3 | dotted circle with colored segment groupings | StaticGeometry |
| 4 | slightly horizontally stretched green ellipse | StaticGeometry |
| 5 | slightly vertically stretched green ellipse | StaticGeometry |
| 6 | circle with many alternating colored segments | StaticGeometry |
| 7 | solid green circle | StaticGeometry |
| 8 | diagonal backslash line, two colors | SupportGeometry |
| 9 | two small multicolored circles, top-right and bottom-left | MultiShapeLayout |
| 10 | large bright multicolor circle | StaticGeometry |
| 11 | similar circle with more segments | StaticGeometry |
| 12 | partial square/frame, left side missing | FrameGeometry |
| 13 | polygonal circle / decagon-like outline | StaticGeometry |
| 14 | 8 green dots around large circular space | PointArray |
| 15 | 4 green dots at square corners | PointArray |
| 16 | single white center dot | PointArray / calibration-like primitive |
| 17 | segmented octagon with missing top segment | FrameGeometry |
| 18 | small white circle | StaticGeometry |
| 19 | horizontal multicolor segmented line | SupportGeometry |
| 20 | three small colored circles in V layout | MultiShapeLayout |
| 21 | static white spiral | ProceduralGeometry |
| 22 | horizontal alternating two-color line | SupportGeometry |
| 23 | horizontal alternating line with more segments | SupportGeometry |
| 24 | vertical alternating two-color line | SupportGeometry |
| 25 | 6-segment multicolor circle | StaticGeometry |
| 26 | shorter horizontal white line | SupportGeometry |
| 27 | no visible output | Empty / reserved |
| 28 | two centered nested green circles | MultiShapeLayout |
| 29 | 12 repeated heart/triangle-like primitives arranged radially | DecorativeGeometry |
| 30 | white square | StaticGeometry |
| 31 | green forward-slash diagonal line | SupportGeometry |
| 32 | two green dots at ends of forward-slash line | PointArray |
| 33 | two horizontal alternating-color lines, upper and lower | MultiShapeLayout |
| 34 | horizontal dotted line | SupportGeometry |
| 35 | horizontal dotted line with one segment different color | SupportGeometry |
| 36 | V-shaped 3-circle composition with different colors | MultiShapeLayout |
| 37 | horizontal line variant | SupportGeometry |
| 38 | green backslash diagonal line | SupportGeometry |
| 39 | longer green backslash diagonal line | SupportGeometry |
| 40 | top half of colored circle | SupportGeometry |
| 41 | larger/brighter colored half-circle | SupportGeometry |
| 42 | square with missing left line | FrameGeometry |
| 43 | horizontal line | SupportGeometry |
| 44 | 3 green dots in triangle formation | PointArray |
| 45 | horizontal green line | SupportGeometry |
| 50 | four stars, one per quadrant | MultiShapeLayout |
| 51 | sine-wave-like line | ProceduralGeometry |
| 52 | two green circles left/right | MultiShapeLayout |
| 55 | zig-zag / M-like waveform | ProceduralGeometry |
| 58-68 | three-dot incomplete-square layout in different positions | PointArray / LayoutVariants |
| 72 | figure-8 / intersection-like X topology | ComplexGeometry |
| 80-96 | cell division / multiplying circles animation | FrameSequenceAnimation |
| 97-120 | tunnel/warp sequence toward red dot | FrameSequenceAnimation |
| 121 | white square | StaticGeometry |
| 122 | no visible output | Empty / reserved |
| 123 | triangle | StaticGeometry |
| 124 | three circles | MultiShapeLayout |
| 125 | diamond | StaticGeometry |
| 126 | square | StaticGeometry |
| 127 | two chevrons, one up and one down | SupportGeometry |
| 128-255 | no visible output | Empty / reserved |

## Static Geometry Catalog Conclusions

The static pattern catalog is not semantically ordered by DMX value.

Adjacent values can represent:

- same topology with different palette
- same topology with different scale
- same topology with different orientation
- same topology with different segmentation
- same topology in different spatial positions
- point-only variants of line/shape content
- support layers intended for scene composition
- empty/reserved entries

Therefore Aurora should not expose raw DMX pattern values as primary semantic names.

Recommended approach:

```text
SemanticPattern
  -> one or more representative DMX values
  -> tags: topology, role, complexity, content type, preferred usage
```

---

# Transform Pipeline

Transforms apply to both static geometry and movie-frame content.

Observed pipeline:

```text
Content bank + frame/pattern selection
  -> primary scale/bounds control
  -> uniform zoom
  -> rotation
  -> X/Y translation
  -> X/Y distortion
  -> palette/color processing
  -> line/drawing processing
  -> bank compositor
```

The content frame is rendered first, then transforms are applied.

Movie-frame content behaves like geometry under transform, except authored content may be off-center, producing asymmetric clipping during translation.

---

## CH2 / CH19 — Primary Scale / Bounds Controller

Applies equally to geometry and movie-frame content.

Observed behavior:

| Range | Behavior |
|---|---|
| 0 | native/full size |
| 0-49 | progressive shrink |
| 49 | smallest / dot |
| 50 | reset to native |
| 50-99 | repeats shrink cycle |
| 100-149 | repeats shrink cycle |
| 150-159 | native/full size |
| 160-199 | grows up to approximately 2x; clips outside scan field |
| 200-209 | native/full size |
| 210-249 | grows up to approximately 2x; clips |
| 250-255 | native/full size |

Semantic name:

```text
PrimaryScaleBounds
```

---

## CH5 / CH22 — Uniform Zoom

Applies equally to geometry and movie-frame content.

Observed behavior:

| Range | Behavior |
|---|---|
| 0-127 | static size / scale |
| 128-159 | dynamic zoom out; speed increases |
| 160-191 | dynamic zoom in; speed increases |
| 192-223 | dynamic zoom in/out; speed increases |
| 224-255 | dynamic zoom rotation / related zoom motion; speed increases |

Observed with star:

- CH5=192 makes star shrink/grow from a dot to full size and back.

Observed with dancer frame:

- CH5=192 makes dancer shrink/grow identically.

---

## CH6 / CH23 — Rotation

Applies equally to geometry and movie-frame content.

Observed behavior:

- CH6=192 rotates geometry clockwise.
- On symmetric circles, rotation is only visible through segment/color orientation.
- On star and dancer frames, true geometric rotation is clear.
- Rotation composes with zoom.
- Bank A and Bank B can rotate independently and in different directions.

Semantic name:

```text
RotationTransform
```

---

## CH7 / CH24 — X Translation

Applies equally to geometry and movie-frame content.

Observed behavior:

| Range | Behavior |
|---|---|
| 0-127 | static X offset |
| 192-223 | left translation; speed varies by value |
| 224-255 | right translation; speed varies by value |

Additional behavior:

- Low-speed movement may translate once, exit the visible field, and stop.
- Higher-speed movement can wrap/reappear and repeat.
- Movie frames may appear to move asymmetrically if the authored frame is off-center.

---

## CH8 / CH25 — Y Translation

Same as X translation, but vertical.

Observed behavior:

- Same translation/wrap/exit behavior as CH7.
- Controls up/down movement rather than left/right.

---

## CH9 / CH26 — X Distortion

Observed behavior:

- non-uniform X-axis scaling/distortion
- can stretch/collapse a star toward a horizontal/vertical line when combined with CH10
- applies equally to movie-frame content

---

## CH10 / CH27 — Y Distortion

Observed behavior:

- non-uniform Y-axis scaling/distortion
- with CH9, cycles through aspect-ratio distortion:

```text
horizontal line -> normal shape -> vertical line -> normal shape
```

Applies equally to movie-frame content.

---

## CH16 / CH33 — Zoom Shrink Depth Limiter

Applies equally to geometry and movie-frame content.

Observed with CH5=192:

| CH16 | Behavior |
|---:|---|
| 0 | full shrink to dot |
| 128 | shrink to roughly half size |
| 255 | no shrink; rotation/other transforms continue |

Semantic name:

```text
ZoomEffectDepth
```

Not a standalone twist effect.

---

## CH17 / CH34 — Cyclic Secondary Scale Quantizer

Applies equally to geometry and movie-frame content.

Observed behavior:

| CH17 | Behavior |
|---:|---|
| 0 | native/full size |
| 1-19 | progressively shrinks |
| 20 | reset to native |
| 20-39 | repeats |
| every 20 values | same cycle repeats |

Semantic name:

```text
CyclicScaleQuantizer
```

Despite manual wording, no clear multi-copy grating effect was observed during testing. The observed behavior is size quantization/shrink cycling.

---

# Color and Palette System

The color system is more sophisticated than a simple RGB or fixed-color override.

There are two main color controls:

| Channel | Role |
|---|---|
| CH11 / CH28 | palette remap / palette family phase |
| CH12 / CH29 | fixed color, whole-shape color cycle, segmented/chasing color animation |

---

## CH11 / CH28 — Palette Remap

CH11 is not simply “fixed color.”

Observed on human dancer movie-frame content:

| CH11 Range | Behavior |
|---|---|
| 0 | native palette |
| 1-34 | many colors, gradually reducing color count; near 34 body becomes green and head/hair red |
| 35-63 | red tracing/replacement across body lines |
| 64 | native/reset-like boundary |
| 64-127 | same pattern, yellow top / blue bottom palette family |
| 128-191 | same pattern, cyan bottom / pink top palette family |
| 192-255 | same pattern, white top / red bottom palette family |

Refined structure:

```text
CH11 consists of four 64-value palette groups.
Inside each group:
  phase 0 = native/reset
  first half = multicolor palette with decreasing color count
  second half = two-color remap where top/head color progressively replaces body/bottom color
```

Semantic name:

```text
PaletteRemap
```

---

## CH12 / CH29 — Color Animation / Fixed Palette Color

Observed behavior:

| CH12 Range | Behavior |
|---|---|
| 0-7 | native/static palette |
| 8-15 | fixed red |
| 16-23 | fixed lime / yellow-green |
| 24-31 | fixed green |
| 32-39 | fixed cyan |
| 40-47 | fixed blue |
| 48-55 | fixed pink |
| 56-63 | fixed white |
| 64-95 | whole-shape RGB cycle; speed increases |
| 96-127 | whole-shape pink/lime/cyan cycle; speed increases |
| 128-159 | whole-shape full-color including white cycle; speed increases |
| 160-255 | segmented/chasing color modes; different portions of shape use different colors |

Observed interactions:

- CH12=0 preserves native palette.
- CH12 fixed-color ranges can recolor entire content.
- CH12 cycling ranges animate color across the content.
- CH11 and CH12 interact: CH11 constrains/remaps the palette family; CH12 animates within or across that palette space.

Semantic model:

```csharp
LaserColorIntent
{
    PaletteRemap;      // CH11 / CH28
    ColorAnimation;    // CH12 / CH29
}
```

---

# Line Rendering and Drawing System

## CH13 / CH30 — Line/Dot Rendering Balance

Observed behavior:

| CH13 Range | Behavior |
|---|---|
| 0 | native/normal line rendering |
| 1-63 | increasing dot/point emphasis; lines fade |
| 63 | maximum dot emphasis and strong flicker |
| 64-127 | repeats same pattern |
| 128-191 | repeats same pattern |
| 192-255 | repeats same pattern |

Interpretation:

```text
CH13 controls line-to-point sampling balance.
```

High values increase scanner complexity and flicker, especially on movie-frame content.

Aurora guidance:

```text
Avoid high CH13 / CH30 values on movie-frame animations.
Use mostly native/low values for readable animation playback.
```

---

## CH14 / CH31 — Drawing Progress / Hold Parameter

Behavior depends on CH15.

Observed with movie-frame content:

| CH14 | Behavior |
|---:|---|
| 0 | native/normal when CH15 is neutral |
| 1 | may produce no visible output in some contexts |
| 2 | empty/invisible in tested movie-frame context |
| 3-103 | manually reveals/draws content like an artist drawing the figure |
| ~75 | breakdancer drawing was complete around this value |

Earlier geometry tests also showed CH14 influencing hold/dwell duration when automatic draw modes complete.

Refined interpretation:

```text
CH14 is a drawing progress / draw amount / hold parameter, depending on CH15 mode.
```

---

## CH15 / CH32 — Drawing Playback Mode and Speed

Observed behavior:

| CH15 Range | Behavior |
|---|---|
| 0-127 | manual drawing mode; CH14 controls draw progress manually |
| 128-159 | auto-draw/reveal; speed increases |
| 160-191 | full render, then erase lines; speed increases |
| 192-223 | two-sided erase/draw ping-pong; speed increases |
| 224-255 | one-sided erase/draw ping-pong; speed increases |

Semantic model:

```csharp
LaserDrawingIntent
{
    DrawingMode Mode;
    byte ManualProgress; // CH14 / CH31
    byte Speed;          // derived from CH15 / CH32 phase
}
```

Aurora guidance:

- Drawing effects work on movie frames and geometry.
- They are visually expressive but add complexity.
- Prefer them on static symbols/simple geometry.
- Use cautiously on movie-frame animations.

---

# Bank Composition and Scanner Budget

## Confirmed Stable Compositions

| Composition | Result |
|---|---|
| static geometry + static geometry | stable |
| procedural geometry animation + procedural geometry animation | stable |
| simple rotating/zooming shapes on both banks | stable |
| support geometry + movie-frame animation | stable / intended |
| geometry + movie-frame animation | generally stable |

## Confirmed Problematic Composition

| Composition | Result |
|---|---|
| movie-frame animation + movie-frame animation | both appear, but flicker increases visibly |
| complex animation + transforms + drawing on both banks | visually overloaded / hard to classify |

## Practical Rule

```text
Avoid two complex movie-frame animations simultaneously.
Use one bank for the main movie subject and the other for support geometry, accent geometry, frame, ground, aura, or simple procedural motion.
```

This explains the built-in-style ostrich scene:

```text
Bank A: ground/support lines
Bank B: running ostrich frames
```

That is an authored composite scene, not accidental layering.

---

# Recommended Aurora Semantic Model

> **Note:** The C# type definitions below reflect the original modeling recommendations from fixture testing. The authoritative type contracts implemented in Aurora are in `Specs/Rig/02-Models.md`. Where the two diverge, `02-Models.md` takes precedence. In particular:
> - `LaserContentComplexity` enum values differ (see `02-Models.md` for the authoritative set)
> - `LaserSceneRole` enum values differ (no `Background` value in the implemented spec)
> - `LaserPlaybackMode` and `LaserFrameSequenceDefinition` are Aurora.Show territory and are not part of the Rig layer contracts
>
> The type definitions below are preserved as design history and behavioral context, not as implementation authority.

## LaserIntent

```csharp
public sealed record LaserIntent
{
    public LaserProjectionBankIntent BankA { get; init; }
    public LaserProjectionBankIntent BankB { get; init; }
}
```

## LaserProjectionBankIntent

```csharp
public sealed record LaserProjectionBankIntent
{
    public bool Enabled { get; init; }

    public LaserContentBank ContentBank { get; init; }
    public LaserContentSelection Content { get; init; }

    public LaserTransformIntent Transform { get; init; }
    public LaserColorIntent Color { get; init; }
    public LaserLineRenderingIntent LineRendering { get; init; }
    public LaserDrawingIntent Drawing { get; init; }

    public LaserContentComplexity Complexity { get; init; }
    public LaserSceneRole SceneRole { get; init; }
}
```

## Content Types

```csharp
public enum LaserContentType
{
    None,
    StaticGeometry,
    SupportGeometry,
    DecorativeGeometry,
    ProceduralGeometry,
    MultiShapeLayout,
    PointArray,
    FrameGeometry,
    StaticSymbol,
    FrameSequenceAnimation,
    Reserved
}
```

## Content Complexity

```csharp
public enum LaserContentComplexity
{
    None,
    SimpleGeometry,
    ProceduralGeometryAnimation,
    SupportSceneGeometry,
    StaticSymbol,
    MovieFrameAnimation,
    ComplexMovieFrameAnimation
}
```

## Scene Roles

```csharp
public enum LaserSceneRole
{
    None,
    PrimarySubject,
    SupportLayer,
    Environment,
    Accent,
    Background,
    TransitionEffect
}
```

## Playback Mode

```csharp
public enum LaserPlaybackMode
{
    Static,
    ForwardLoop,
    OneShot,
    PingPong,
    Hold,
    ManualFrame
}
```

## Frame Sequence Definition

```csharp
public sealed record LaserFrameSequenceDefinition
{
    public string Id { get; init; }
    public int StartFrame { get; init; }
    public int EndFrame { get; init; }
    public LaserPlaybackMode RecommendedPlayback { get; init; }
    public LaserContentComplexity Complexity { get; init; }
    public LaserSceneRole SceneRole { get; init; }
}
```

Example definitions:

```csharp
Dolphin = new("Dolphin", 0, 30, ForwardLoop, MovieFrameAnimation, PrimarySubject);
OstrichGround = new("OstrichGround", 32, 32, Static, SupportSceneGeometry, Environment);
OstrichRun = new("OstrichRun", 33, 47, ForwardLoop, MovieFrameAnimation, PrimarySubject);
DancerDissolve = new("DancerDissolve", 58, 73, OneShot, ComplexMovieFrameAnimation, TransitionEffect);
WingedHearts = new("WingedHearts", 75, 128, ForwardLoop, MovieFrameAnimation, PrimarySubject);
Breakdancer = new("Breakdancer", 197, 234, ForwardLoop, ComplexMovieFrameAnimation, PrimarySubject);
```

---

# Aurora Implementation Guidance

## Do Not Model the Laser as RGB

This fixture does not expose meaningful RGB channels.

Color is controlled through:

- palette remapping
- fixed palette colors
- color cycling
- segmented/chasing color modes

Therefore Aurora should not represent laser color as plain RGB.

Use:

```csharp
LaserPaletteRemap
LaserColorAnimation
```

---

## Do Not Expose Raw Pattern Values as Semantics

Raw CH4/CH21 values are implementation details.

Many values are:

- duplicates
- variants
- alternate palette versions
- spatial placement variants
- empty/reserved entries
- individual movie frames

Instead, expose:

```text
Semantic content library
  -> mapped to DMX values/ranges
```

---

## Preserve Raw DMX Escape Hatch

Aurora should still keep a raw 34-channel representation for:

- diagnostics
- reverse engineering
- unsupported discoveries
- manual testing
- future fixture revision differences

Recommended internal fallback:

```csharp
public sealed record LaserRawIntent
{
    public byte[] Channels { get; init; } = new byte[34];
}
```

But Show/Rig semantic logic should prefer:

```csharp
LaserProjectionBankIntent
```

---

## Recommended Composition Policy

Allowed by default:

```text
Geometry + Geometry
GeometryAnimation + GeometryAnimation
MovieFrameAnimation + SupportGeometry
MovieFrameAnimation + StaticGeometry
MovieFrameAnimation + SimpleProceduralGeometry
```

Avoid by default:

```text
MovieFrameAnimation + MovieFrameAnimation
MovieFrameAnimation + MovieFrameAnimation + heavy transforms
MovieFrameAnimation + high CH13 point sampling
MovieFrameAnimation + heavy drawing effects on both banks
```

Special authored exceptions should be explicit presets, not generic automatic combinations.

---

# Confirmed High-Confidence Findings

- The laser has two mirrored logical banks.
- Bank A and Bank B can render simultaneously.
- Bank transforms are independent.
- CH1/CH18 enable behavior is fully mapped.
- CH3/CH20 select content bank/category.
- CH4/CH21 select content frame/pattern within the selected bank.
- Movie-frame animations are true frame sequences.
- Static geometry bank also contains frame-sequence clips.
- Transform channels apply equally to geometry and movie content.
- CH11 is palette remapping, not fixed color.
- CH12 controls fixed color and color animation/chase modes.
- CH13 controls point/dot sampling and can cause flicker.
- CH14/CH15 form a drawing/manual reveal/playback system.
- CH16 limits zoom shrink depth.
- CH17 is a cyclic scale quantizer repeating every 20 values.
- Two movie-frame clips at once flicker more than geometry compositions.

---

# Remaining Unknowns

Still worth mapping later:

- exact built-in demo choreography
- whether butterfly/flower are procedurally animated in demo mode
- exact hidden/unused content in other content-bank variants, if any
- exact scanner overload thresholds
- whether some hardware revisions differ
- complete curated static geometry catalog names/tags
- ideal Aurora preview representation for each semantic content class

---

# Final Practical Understanding

The laser should be understood by Aurora as:

```text
a dual-bank semantic vector content engine
with frame-addressable movie clips,
static and support geometry,
post-content transform layers,
palette animation,
drawing effects,
and scanner-budget constraints.
```

It should not be modeled as:

```text
a generic RGB laser
or
a flat set of raw pattern IDs
or
a single animation channel with effects
```

The correct Aurora abstraction is:

```text
LaserIntent
  -> BankA: semantic content + transform + palette + drawing
  -> BankB: semantic content + transform + palette + drawing
  -> composition policy / scanner complexity guardrails
```
