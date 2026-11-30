# Aurora — Profiles

## Purpose

Profiles constrain engine behavior. Each profile type defines what one engine is allowed to produce for a given Vibe.

Profiles are immutable C# records authored in code. The code is the configuration — no file I/O, no deserialization pipeline. Tuning a profile means editing a field value and recompiling.

Each Vibe holds direct references to five profiles — one per engine.

---

## Musical Timing Hierarchy

Aurora uses a fixed musical hierarchy as the canonical time reference for all beat-driven behavior:

```
beat       =  1 beat        =  60000 / BPM ms
bar        =  4 beats
phrase     =  4 bars        =  16 beats
```

At 120 BPM: beat ≈ 500 ms, bar ≈ 2 s, phrase ≈ 8 s.

The phrase dot visualization on the Audio page shows **two consecutive phrases** as 32 dots (4 bars × 4 beats × 2), making the phrase boundary visible at the midpoint gap.

All beat-driven profile parameters (transition intervals, chase step rates) are expressed in multiples of these units.

---

## PartyPhase

```csharp
public enum PartyPhase
{
    Sunset,     // guests arriving — conversation dominant, music background, room-as-canvas
    Moonlight,  // transition phase — attention gradually shifting toward music and dancing
    Starbound,  // peak energy — full vocabulary, dance floor active, music foreground
    Afterglow,  // collective celebration first (sing-alongs, kolo), gradual departure later
}
```

**Phase names are metaphorical. They are not color themes.** Sunset is not orange. Moonlight is not blue. Starbound is not purple. Afterglow is not warm white. See `01-Product-Model` for the full phase descriptions.

Assets resolved by name: `Assets/Phases/{PhaseName}.png` (e.g. `Assets/Phases/Sunset.png`). Every Vibe tile in a phase shares that phase's image as its background — see `Specs/08-UI.md`, "Vibe selector".

---

## VibeDefinition

`VibeDefinition` is the complete definition of a Vibe: its identity and its engine profile bindings.

```csharp
public sealed record VibeDefinition
{
    public Guid Id { get; init; }
    // Stable internal handle. Fixed at authoring time.

    public string Name { get; init; }
    // Stable PascalCase string (e.g. "VioletDrift").
    // Used as the UI asset key for icons and styles. Immutable once defined.

    public string DisplayName { get; init; }
    // Human-readable label (e.g. "Violet Drift"). May change freely.

    public ColorProfile Color { get; init; }
    public StageProfile Stage { get; init; }
    public MotionProfile Motion { get; init; }
    public TransitionProfile Transition { get; init; }
    public EffectsProfile Effects { get; init; }
}
```

Profile references are direct — no ID lookup at runtime. Aurora.Show resolves profiles once when a Vibe is activated.

### VibeDraft (reserved catalog slots)

A Phase offers **twelve slots**: its designed Vibes (`PhaseDefinition.Vibes`, eight today) and four reserved drafts (`PhaseDefinition.Drafts`, reserved numbers 9–12) — 48 slots across the four Phases.

```csharp
public sealed record VibeDraft
{
    public Guid   Id          { get; init; }   // Reserved. The designed Vibe that fills the slot takes this Id.
    public string Name        { get; init; }   // Placeholder key, e.g. "SunsetSlot09". Never a Vibe name.
    public string DisplayName { get; init; }   // "Sunset · Slot 9 (draft)"
    public int    Slot        { get; init; }   // Reserved identity number, 9–12. Never changes.
    public int    Position    { get; init; }   // Where it is shown in the grid, 1–12. Presentation only.
}

public sealed record PhaseSlot { int Position; VibeDefinition? Vibe; VibeDraft? Draft; }   // one place in a phase's grid

```

A draft has **no profile bindings and is not a `VibeDefinition`**, so there is no lighting behaviour for it to produce and no code that lists, activates, tunes or exports Vibes can reach one. `VibeCatalog.Find`, `FindAnyPhase`, `GetVibesForPhase`, `ShowService.SetVibe` and `SetVibeFromAnyPhase` search designed Vibes only; handing them a draft's name or Id is an unknown key and is ignored without disturbing the running look. The Live and Vibes pages build their tiles from `GetVibesForPhase`, so they show the eight designed Vibes and no draft. Ids follow the designed Vibes' pattern `d00P00NN` (`d0010009`…`d0010012` for Sunset, `d002…` Moonlight, `d003…` Starbound, `d004…` Afterglow). To design one: add a `VibeDefinition` to the phase's `*Vibes.cs` with the reserved Id and delete the draft from `Catalog/VibeDrafts.cs`; `VibeSlotTests` will then need its slot counts updated deliberately.

**Four things are kept apart.** *Reserved identity* is the draft's `Id` and `Slot` (9–12): it never changes, and the designed Vibe that fills the slot takes the Id. *Display position* is `Position` (1–12): where the slot sits in the phase's grid, and it may differ from `Slot` — Sunset's four drafts are positioned 1–4 (the new opening Vibes lead the phase) while keeping slots 9–12; the other phases position them 9–12. A designed Vibe has no position of its own: `PhaseDefinition.Slots` places each draft at its `Position` and lets the designed Vibes fill the remaining positions in `Vibes` order, so a Vibe keeps its Id and relative order wherever it is shown. *Draft status* is being a `VibeDraft` and not a `VibeDefinition`. A *fully implemented Vibe* is a `VibeDefinition` bound to five profiles; designing a slot deletes its draft and adds the Vibe with the reserved Id. `PhaseDefinition.ShowDrafts` (true for Sunset only) decides whether the phase's grid (`IShowService.GetSlotsForPhase`) includes its drafts as inert tiles; `GetVibesForPhase` never does.

---

## Vibe and Phase Catalog

Vibes are grouped into Party Phases. The catalog is defined in code.

Each Party Phase has:
- a fixed set of Vibes,
- and a designated default Vibe (used when switching into the Phase).

Profiles may be shared across Vibes — two Vibes may reference the same `ColorProfile` instance. Profiles are authored once and reused by name.

---

## ColorProfile

Constrains what `ColorEngine` generates. ColorEngine always produces exactly 3 harmonically related colors as a `ColorPalette`. The palette drifts continuously around the full color wheel — there is no authored starting hue. Every family that both emits light and takes its colour from the show draws from the same palette; per-family physical differences (RGBLA for Wash, RGBL for Spot, RGBW for Spider) are handled entirely by the renderers in Aurora.Rig.

Two families sit outside that, for unrelated reasons:

- **Laser** is excluded from palette generation entirely — laser color is owned by EffectsEngine.
- **Atmosphere** is excluded because it has no colour to be given. `Haze` emits no light, its intent carries pump and fan instead of a `Color`, and no engine authors its level at all — see "AtmosphereProfile — a catalog with no per-Vibe binding" below.

ColorEngine knows nothing about fixtures either way: it produces one three-colour palette per look, and the two excluded families simply never read it.

### ColorPalette

`ColorPalette` is an internal ShowDirector type — it does not cross the Show→Rig boundary. ColorEngine produces one per generated look. StageEngine consumes it to distribute colors across fixture groups.

```csharp
public sealed record ColorPalette
{
    public RgbColor Primary   { get; init; }
    public RgbColor Secondary { get; init; }
    public RgbColor Accent    { get; init; }

    // Hue angles [0..360) carried alongside RGB so UI consumers (hue wheel,
    // palette preview) don't need to reverse-engineer HSV from rendered RGB.
    public float PrimaryHue   { get; init; }
    public float SecondaryHue { get; init; }
    public float AccentHue    { get; init; }
}
```

All three colors are always populated and harmonically related per `ColorProfile.Harmony`.

- **Primary** — the seed hue. The dominant color in the room.
- **Secondary** — the main harmonic partner. Complement, triadic step, or analogous neighbor depending on harmony.
- **Accent** — the supporting third. Used by Spot to illuminate the disco ball — a single point of color punctuation.

StageEngine routes `Accent` to Spot directly. Wash and Spider groups distribute `Primary`/`Secondary`/`Accent` across fixtures by position using `DistributionPattern`.

### ColorProfile

```csharp
public sealed record ColorProfile
{
    public string Name        { get; init; }
    // Stable PascalCase identifier, e.g. "SlowAnalogous". Never shown directly in UI.
    // See "Naming" below — this is the key, so renaming one is a real change.

    public string DisplayName { get; init; }
    // Human-readable label shown in pickers, e.g. "Slow · Analogous".

    public string Description { get; init; }
    // Picker subtitle: when to pick it first, mechanics after. E.g. "Pick for an ambient
    // wash that holds one cohesive colour and moves off it slowly. Saturation 0.70,
    // Brightness 0.85. Slow drift. Analogous."

    public HueProgression Progression { get; init; } = HueProgression.Drift;
    // How the seed hue moves between looks. Defaults to Drift, so a profile that never
    // mentions it keeps its original behavior. (M3)

    public HueStep DriftSpeed { get; init; }
    // Movement magnitude, independent of Progression: per-look advance (Drift), minimum
    // separation between successive hues (Random). Always across the whole wheel.

    public ColorHarmony Harmony { get; init; }
    // Harmonic relationship between the three generated colors.

    public float Saturation { get; init; } = 0.9f;  // [0..1] — a new profile starts vivid; Studio offers 80–100% in steps of 5, a profile may hold any value (the catalog uses 60–95%) and Studio carries it unchanged until the slider is moved
    public float Brightness { get; init; } = 1f;  // [0..1] — HSV value, full by default (the catalog uses 85%); the room's light level is Stage's, not this

    // ── Palette source (M9) ──
    public PaletteGeneration Generation { get; init; } = PaletteGeneration.Procedural;
    // Where the palette comes from. Defaults to Procedural, so every existing profile is unchanged.
    // Curated reads only Palettes; Procedural reads Progression, DriftSpeed, Harmony, Saturation and Brightness.

    public IReadOnlyList<string> Palettes { get; init; } = [];
    // Enabled curated palette ids (kebab-case, see the catalog). Empty — or naming nothing that
    // exists — enables the whole catalog; a stale id never leaves a Vibe without colours.
}

public enum PaletteGeneration
{
    Procedural,  // seed hue + Harmony (everything above)
    Curated      // a catalog palette, used exactly; a different one each look
}

public enum HueStep
{
    Slow,    // subtle evolution — hue shifts a small amount each look
    Medium,  // natural movement — noticeable but unhurried
    Fast     // dynamic — palette character changes with energy
}

public enum HueProgression
{
    Drift,   // advance forward around the whole wheel by a HueStep-sized increment (the original behavior)
    Random   // jump to an unpredictable hue anywhere on the wheel, at least a HueStep-minimum away
}

public enum ColorHarmony
{
    Analogous,           // adjacent hues — smooth, cohesive
    Complementary,       // opposite hues — high contrast
    Triadic,             // three evenly spaced hues — energetic
    SplitComplementary,  // base hue plus two split opposites — softer contrast than Complementary
    Monochrome           // same hue with brightness/saturation variation — unified hue field
}
```

### Generation Rules

ColorEngine owns the current seed hue as runtime state. On each look generation it advances the seed hue by an amount governed by `DriftSpeed`, then derives three colors from that seed using `Harmony` and the profile `Saturation`/`Brightness`.

**Seed hue drift:**
- `Slow` — small random advance per look (~10–30°)
- `Medium` — moderate random advance per look (~30–90°)
- `Fast` — large random advance per look (~90–180°)

The seed starts at a random position and drifts freely around the full 360° wheel. No authored starting hue. The same profile running on two different evenings will produce different color sequences.

**Progression modes.** The step band above is the movement magnitude for both modes; `Progression` chooses how it is used. Both always range over the **whole wheel** — there is no hue-range restriction. ColorEngine still moves exactly once per look and holds no clock — *when* a look is requested is Transition's decision.

- `Drift` — the original behavior: `seed = (seed + step) % 360`, one random step in the band, always forward. Draw-for-draw identical to the pre-M3 engine.
- `Random` — a uniform draw over the whole wheel excluding the neighbourhood of the current hue, so consecutive looks are never a repeat or an imperceptible nudge. The excluded distance is the band's minimum (10° / 30° / 90°), capped at 150° so the draw always has room: `seed = wrap(seed + d + u × (360 − 2d))` with `u` one uniform draw.

Saturation, brightness and harmony derivation are untouched by progression: the same seed → palette function runs afterward in both modes.

**Harmony derivation (3 colors from seed hue S):**
- `Analogous` → S, S+30°, S−30°
- `Complementary` → S, S+180°, midpoint S+90° (softer third)
- `Triadic` → S, S+120°, S+240°
- `SplitComplementary` → S, S+150°, S+210°
- `Monochrome` → S at full saturation, S at reduced saturation, S at low saturation

All colors are generated at the profile `Saturation` and `Brightness`. Monochrome is the exception — it varies saturation across the three slots while holding hue constant.

### Curated Palettes (M9)

`Generation` chooses where a palette comes from — exactly two sources, Procedural and Curated. ColorEngine still generates exactly one palette per look and holds no clock; Transition still decides when a look is requested and how it blends.

**The catalog** (`CuratedPalettes.All`, 16 entries) is hand-authored Primary / Secondary / Accent triples stored as HSV, each with a stable kebab-case `Id`, a `Name`, a `Relationship` label, a `Description` and a `SpiderDistinct` flag. It names colour relationships, never party phases — any Vibe of any phase may use any palette. The flag means the three roles land on three *different* RGBW emitters of the Spider renderer (which drives one emitter per lens, snapping a saturated colour to its largest channel and a pale one to white); a test renders every palette through the real renderer and checks the flag. Ten entries are Spider-distinct; six are close analogous/monochrome relationships that suit washes and collapse on a Spider. The catalog is deliberately modest until it has been seen on the rig.

**Curated.** Each look picks one palette from the enabled set (`Palettes`; empty = all) with equal probability, excluding the previous pick whenever the set offers a choice, and uses it exactly. Saturation, Brightness, Harmony, Progression and Step are not read.

The first Curated look is a palette exactly as authored. `ColorEngine.SeedHue` always tracks the Primary hue just produced, so switching a profile back to Procedural carries on from it. `Simulate` samples picks for Curated.

**Spider independence.** Selection depends only on the enabled set and the previous pick — never on Stage participation or intensity — and the Spider renderer and its quantization are unchanged.

**Studio.** Color's Level 3 navigation is exactly `PROCEDURAL | CURATED`. Procedural shows Colour (Saturation 80–100% in 5% steps, Harmony) and Evolution (Hue Progression Drift/Random, Hue Step); Curated shows the palette library (two columns, All / Spider-friendly, descriptions in tooltips). Brightness has no control — the profile's value is carried through every edit unchanged — and a saturation outside the slider's range is shown as it is and kept until the slider moves. Below the configuration region, a visualization (Primary/Secondary/Accent swatches, hue wheel, and an *illustrative* sample of possible next palettes) is pinned to the bottom of the Color workspace at a fixed size and position in both modes.

### Saturation Authoring Notes

`Saturation` is a single value applied across the whole palette. Profile authors should choose it based on which fixtures the paired Vibe activates and what mood is intended.

The catalog currently authors exactly one saturation — `0.70`, the baseline (see **Catalog baseline** below). What follows is the guidance for rebuilding the tiers, not a description of what ships today.

- **Mid saturation (0.65–0.75):** rich hue at a soft pace. Spider's RGBW extraction still routes a share of these to White, so the beams read tinted rather than vivid — an early-evening look rather than a compromise.
- **High saturation (0.85–1.0):** vivid, punchy. This is where a Spider beam carries hue rather than white, so reach for it when the beams are meant to be the colour in the room. **Not** a requirement for active Spiders — a paler beam is a legitimate look.

Within a tier, saturation should rise with how far the harmony spreads its hues. Desaturating pulls every hue toward the same white, so two opposites still read as contrast at 0.65 where three hues 120° apart need 0.75 to stay legible as three.

**Below 0.65, author nothing without seeing it.** A tier at 0.35–0.45 existed and was removed: not because pastel is wrong — pastel on beam fixtures is ordinary industry practice — but because this room desaturates twice over. Cream walls wash the bounce, and the stage intensity band then runs the fixtures well under half output, so what was authored as a soft mauve read as dim off-white. That range is the muddy middle: neither vivid nor legibly pastel. Studio tuning and Manual still reach the whole 0–1 range.

The pairing decision — which `ColorProfile` saturation level to use with which `StageProfile` fixture activation — is made at Vibe authoring time, not enforced by the engine.

---

## Naming

Profile names are picker labels, not specifications. The Vibes page shows each profile as `DisplayName` with `Description` beneath it, so the name carries only enough to tell siblings apart — the numbers are one line below it, and in the fields. Three strings, three jobs:

| Field | Job | Changes when |
|---|---|---|
| `Name` | stable key, matches the C# field | the profile's identity changes — a rename is a real edit across every vibe that binds it |
| `DisplayName` | what the author scans in the picker | the name does |
| `Description` | when to pick it, then the mechanics | any value is retuned (generated, so it cannot drift) |

### Rules

1. **The name must survive every retuning the rebuild plans.** Nothing in the catalog is measured yet (see **Catalog baseline**), so every interval, band and saturation will move. A name that encodes a value becomes a lie the first time the value is corrected, and in a name a lie is load-bearing: it is the key, so fixing it means touching every vibe.
2. **Name from the axis's own vocabulary** — the enum values, feature sets and group sets the profile actually sets. `Analogous` is `ColorHarmony.Analogous`, `Timer` is `TransitionTriggerMode.Timer`, `BackdropOnly` is the group set. These are exact, and they do not move when a number does.
3. **Use ordinal words for magnitude, never numbers.** `Low`/`Mid`/`High`, `Slow`/`Fast`. `Timer8To16sSmooth` and `Saturation70` both pin a value that is a placeholder; `Slow` stays true through a retune from 8–16 s to 12–20 s.
4. **No ordinal until a sibling exists to define the order.** An ordinal is a comparison, and a comparison with nothing to compare against asserts a contrast that is not there. This is what `MidSat` lacked: with the other saturation tiers deleted, "mid" ranked the only entry in the list and implied two neighbours that had been removed. Add the ordinal back when the sibling lands, in the same change.

Rules 3 and 4 gate invented ordinals. An enum-backed word is always allowed under rule 2 — `Slow` in `SlowAnalogous` is `HueDriftSpeed.Slow`, a fixed point on a three-value enum, not a claim about the catalog's contents.

**Stay out of the evocative register.** `Ember`, `Haze`, `Bloom`, `Dusk` are Vibe names. A profile is a reusable component that several vibes bind; naming one atmospherically both competes with the vibes and hides what it sets.

### Per-axis patterns

| Axis | Pattern | Example |
|---|---|---|
| `ColorProfile` | `{DriftSpeed}{Harmony}`, prefixed with a saturation ordinal once tiers exist | `SlowAnalogous`, later `HighSatFastTriadic` |
| `StageProfile` | the group set, plus an intensity ordinal once bands differ within a set | `BackdropOnly`, later `BackdropOnlyBright` |
| `MotionProfile` | the feature set, plus a speed ordinal | `AllOff`, later `SlowSweep`, `BeatChase` |
| `TransitionProfile` | `{Mode}`, plus an interval ordinal and blend style once there is a ladder | `Timer`, later `FastTimer`, `MusicBeat` |
| `EffectsProfile` | describes the baseline laser content, per slot — there is no permission feature set and no cooldown timing to name, since operator triggering is neither gated nor rate-limited | `Standard`, later e.g. `FrontClipLoop` |

`DisplayName` is the same words with spaces and `·` separators: `SlowAnalogous` → "Slow · Analogous", `BackdropOnly` → "Backdrop Only". Where the name is a single word, `DisplayName` equals it.

---

## Catalog baseline

> **Superseded for Vibe bindings — Catalog V1 (experimental).** The 32 Vibes no longer bind one shared set of profiles: `Planning/Aurora-32-Vibe-Catalog-V1.md` records the current bindings (85 new profiles across the five engines, Pixel Bar and Spider included), the pre-V1 vanilla catalog is preserved in `Planning/Aurora-Legacy-32-Vibe-Catalog-Record.md`, and the table below is the older one-profile-per-axis baseline that the profile *libraries* started from. Catalog V1 adds, outside the profile files: curated palettes `all-black` (Value 0 on every role — nothing is emitted) and `linen`; Effects profile `LaserDimension` (the only baseline laser content, geometry shuffle from confirmed shapes); and, for every Vibe, a `TransitionProfile` with its own `StageCadence`. Every procedural `ColorProfile` still has Brightness 0.85; the curated ones carry the same value for consistency. No Vibe authors UV, strobe or haze, and none names Spider C.

**The catalog holds one profile per axis, and all eighteen vibes bind the same five.** They differ in name only.

| Axis | Baseline | What it does |
|---|---|---|
| `ColorProfile` | `SlowAnalogous` | Saturation 0.70, Brightness 0.85, slow analogous drift |
| `StageProfile` | `BackdropOnly` | Two backdrop uplights at 35–50%. T-bars, spiders and spot **off** |
| `MotionProfile` | `AllOff` | No chase, no sweep, no intensity modulation |
| `TransitionProfile` | `Timer` | Timer only, 8–16 s, 6 s cross-fade |
| `EffectsProfile` | `Standard` | No baseline laser authored. Nothing else to set |

This is deliberate, and it is a starting point rather than an end state.

**Why.** Everything the catalog previously authored was written before the rig was in the room — intensity bands extrapolated from one photograph, chase runner sizes and sweep ranges against a guess at throw and glare, laser content against hardware nobody had run, saturation tiers against a guess at how these emitters mix. Rig data has since contradicted several of those guesses directly. A wrong number that looks authored is worse than an absent one, because it gets tuned instead of questioned, so the guesses were removed rather than adjusted.

**What it costs, stated plainly.** Nine of the eleven light-emitting fixtures never light. `MotionEngine`'s chase, sweep and pulsation paths and `TransitionEngine`'s music-trigger path are unreachable from the catalog — `MusicBeatBass` was the only Music-mode entry, so nothing authored consumes a beat. `EffectsEngine`'s UV, strobe and laser paths are the exception: they are operator-triggered instruments, not vibe-authored behavior, and are always reachable from Live regardless of which `EffectsProfile` is active (see "Baseline vs. Temporary" above). The unreachable paths are all still covered by `Aurora.Show.Tests`, which builds its own profiles rather than borrowing catalog ones, so the engines stay verified while the catalog is empty of them.

**How to rebuild.** One axis at a time, and one group at a time within `StageProfile`, each against something seen in the room rather than reasoned about. `BACKLOG.md` tracks the measurements this waits on. The baseline is chosen to be the safe floor: two of the most efficient fixtures in the rig, at a level the room is known to tolerate, with nothing moving and nothing flashing.

---

## StageProfile

**Per-fixture authoring — the only engine-level configuration unit (M2; see
`Specs/Planning/Aurora-Engine-Implementation-Plan.md`).** Constrains what `StageEngine` generates.
There is no group concept anywhere in this model: every fixture independently defines its own
participation, intensity envelope, baseline, ceiling, coordination and color-role weighting.
Groups survive only as Studio-side fixture-chip selection conveniences (`Aurora.UI`), entirely
outside this type — selecting several chips at once is a multi-edit shortcut, not a persistent
engine object.

```csharp
public sealed record StageProfile
{
    public string Name        { get; init; }
    public string DisplayName { get; init; }
    public string Description { get; init; }

    public IReadOnlyDictionary<string, StageFixtureRules> Fixtures { get; init; }
    // Keyed by FixtureInstance.Name (e.g. "WL", "L1", "Spider C") — the same stable string key
    // UvProfile.FixtureNames already uses. A fixture absent from this dictionary is simply dark;
    // there is no implicit default participation.
}

public enum StageIntensityBehavior { Fixed, Random }

public enum StageCoordination { Independent, Synchronized, Opposing }

public sealed record StageFixtureRules
{
    public bool  Enabled      { get; init; }
    public float MinIntensity { get; init; } = 1f;  // [0..1]
    public float MaxIntensity { get; init; } = 1f;  // [0..1]

    public float? Baseline { get; init; }
    // The value Fixed uses every look. Null means the envelope's own midpoint.

    public float Ceiling { get; init; } = 1f;
    // Individual ceiling — clamps the sampled value downward only, after Coordination.
    // Independent of the combined room-brightness budget (a separate, not-yet-built concept).

    public StageIntensityBehavior Behavior     { get; init; } = StageIntensityBehavior.Fixed;
    public StageCoordination      Coordination { get; init; } = StageCoordination.Independent;

    public string? CoordinatesWith { get; init; }
    // The partner fixture's Name, for Synchronized/Opposing. Ignored for Independent. A dangling,
    // disabled, or unset reference degrades gracefully to Independent rather than throwing.

    public ColorWeights ColorWeights { get; init; } = new();
    // Weighted random pick among Primary/Secondary/Accent, rolled once per look — the sole color
    // mechanism now. A "split" or "alternating" look across several fixtures is simply different
    // ColorWeights authored on each one directly, not a shared pattern roll distributed by position.

    public IReadOnlyList<PaletteRole>? LensRoles { get; init; }
    // Per-lens palette-role assignment for an 8-lens Spider-shaped fixture. Null means "use
    // ColorWeights instead"; when set, it bypasses ColorWeights entirely.
}

public sealed record ColorWeights
{
    public float Primary   { get; init; } = 1f;
    public float Secondary { get; init; }
    public float Accent    { get; init; }
}
```

### Intensity

`MinIntensity`/`MaxIntensity` are the composition's level control, authored **per fixture**.
`Behavior.Fixed` uses `Baseline` (or the envelope's own midpoint, if none was authored) every look,
consuming no randomness; `Behavior.Random` samples uniformly within `[Min,Max]`, independently per
fixture, each look. Sampling per look rather than per tick is what makes the band a compositional
tool: successive looks get different balances between fixtures, not one fixed mix.

Both bounds default to `1f`, so a fixture authoring no band runs at full under Fixed.

**Intensity and `ColorProfile.Brightness` are deliberately separate, and intensity is the level authority.** Brightness is the HSV *value* of the generated palette — it shapes the palette's character. Dimming through it instead would shrink the RGB triplet, and the Wash and Spot renderers compute Lime/Amber emitter routing *from* those RGB values, so a low-Brightness palette changes which emitters fire at all — the hue shifts as it dims, and 8-bit resolution is lost. The master dimmer scales the fixture's whole output after routing, leaving hue intact.

Intensity bands are where `Specs/05-Rig.md`'s output constraint is enforced. In this room, profiles that light several fixtures must reduce each fixture's band rather than adding output per fixture — `Ceiling` is the per-fixture backstop for this, independent of whatever combined room-brightness budget M8 eventually adds.

### Coordination

A fixture's sampled intensity can be re-derived from a named partner's result for the same look —
`Synchronized` matches the partner's fractional position within *its own* envelope, re-expressed
against this fixture's envelope; `Opposing` inverts that fraction. This is a name reference
evaluated fresh each look, not a persistent structural pairing, and never implies anything about
color or participation. Time-varying (oscillating) coordination belongs to Motion (M4); Stage's
role is limited to how two fixtures' static per-look baselines relate.

### Color Distribution

StageEngine reads the `ColorPalette` produced by ColorEngine and rolls each fixture's own `ColorWeights` independently — there is no spatial distribution concept left. A look where several fixtures should read as "paired" or "alternating" is authored by giving each fixture its own deliberate `ColorWeights`, directly, rather than by any shared engine mechanism.

`LensRoles` (Spider-shaped fixtures only) bypasses `ColorWeights` entirely when set, assigning each of the 8 lenses its own palette role.

Per-family physical rendering differences (how a given `RgbColor` maps to RGBLA, RGBL, or RGBW channels) are handled entirely by Aurora.Rig renderers — invisible to StageEngine.

Spider `SegmentColors` for chase patterns are assigned by MotionEngine from the same `ColorPalette` — StageEngine provides the steady-state per-fixture color assignment.

---

## MotionProfile

Constrains what `MotionEngine` generates. MotionEngine drives continuous motion — both physical (Spider tilt) and logical (chases, sweeps) — within the bounds defined here.

```csharp
public sealed record MotionProfile
{
    public string Name        { get; init; }
    public string DisplayName { get; init; }
    public string Description { get; init; }
    public MotionGroupSettings    Backdrop   { get; init; }
    public MotionGroupSettings    TBars      { get; init; }
    public MotionGroupSettings    Spiders    { get; init; }
    public MotionGroupSettings    Spot       { get; init; }
    public IReadOnlyList<IntensityModulation>? Modulation { get; init; }
    // Motion's intensity behaviors, each scoped to the fixtures it names (see below).
}

public sealed record MotionGroupSettings
{
    public MotionStyle Style { get; init; }
    public MotionSpeed Speed { get; init; }
    public ChaseSettings? Chase { get; init; }      // populated when Style is Chase
    public SpiderTiltSettings? Tilt { get; init; }  // populated when Style is Sweep
}

/// <summary>
/// Motion's time-varying intensity behaviors (M4). Replaces the single global music pulsation.
/// Each rule governs the fixtures it names; a fixture is governed by at most one rule — the first
/// listed that names it — so two music-reactive effects can never stack on one fixture.
/// </summary>
public sealed record IntensityModulation
{
    public ModulationKind Kind { get; init; }
    public IReadOnlyList<string> FixtureNames { get; init; } = [];   // empty = every fixture Stage lights
    public float Depth { get; init; } = 0.5f;                        // fraction of Stage's available swing

    // Cycle timing (every kind except MusicReactive)
    public MotionTimingMode Timing { get; init; } = MotionTimingMode.Beat;   // Beat | BarSync | Timer
    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.Two;
    public int   StepBars     { get; init; } = 1;
    public float CycleSeconds { get; init; } = 4f;     // Timer only
    public float FallbackBpm  { get; init; } = 120f;   // tempo assumed until one has been heard

    // Kind-specific
    public float RiseFraction { get; init; } = 0.5f;   // RiseAndHold
    public float HoldFraction { get; init; } = 0.25f;  // RiseAndHold; the remainder is the release
    public float DarkFraction { get; init; } = 0.5f;   // Suppression; 1 = held dark
    public MusicReactiveSource Source { get; init; } = MusicReactiveSource.Overall;   // MusicReactive
}

public enum ModulationKind { Pulsation, Oscillate, RiseAndHold, MusicReactive, Suppression }
public enum MusicReactiveSource { Overall, Delta, Beat }

// MotionProfile carries them as:  public IReadOnlyList<IntensityModulation>? Modulation { get; init; }
//
// Composition contract (MotionEngine, applied last in the Motion pass):
//   1. Stage composes each fixture's level (its baseline, or a blend of two looks') and its limits
//      (Min, Max, Ceiling). Motion reads the limits from the active StageProfile; it never owns them.
//   2. A level behavior (Pulsation, Oscillate, RiseAndHold, MusicReactive) moves the level around
//      itself by Depth × w × half the swing, w ∈ [-1,1] being the behavior's waveform, and clamps the
//      result to [Min, min(Max, Ceiling)] — widened only to include the composed level itself, so a
//      mid-blend level outside the band is never snapped. It can neither exceed the ceiling nor go
//      below Min, and never activates a fixture Stage left off. With a zero-width band (Min = Max) there
//      is nothing to swing: widen Stage's band to give Motion room.
//   3. Suppression is a separate path: it darkens the fixture outright (inactive and zero; a Spider stays active with black lenses so its arms stay under Motion), bypassing the
//      band (and the Min floor). It can only darken. The wash chase's non-runners use the same primitive.
//   4. Stage's coordination carries through: a fixture Stage marks Opposing to a partner governed by
//      the same rule runs the behavior inverted around its baseline (for Suppression, lit while the
//      partner is dark). Synchronized and Independent need nothing — a rule's fixtures share one clock.
//   5. The future combined-brightness budget runs after this pass and sees suppressed fixtures as zero.
//
// Shared stepping (MusicalStepping.cs): one MusicalClock per MotionEngine does beat-wrap detection once
// per tick; the wash chase, Spider lens animation and each modulation rule keep a StepCounter against
// it. Locked, they step on the music; unlocked, they fall back to a timer at the last-heard tempo.
// A modulation rule's phase free-runs at the current tempo and is pulled toward the beat grid at each
// locked step boundary, so it is continuous through any loss or return of lock.

// Spider choreography (M5) — see Specs/Show/03-Engines.md, "Spider choreography foundation".
//
// SpiderMovementSettings gains Mode = BeatStepped with: StepBeats (1/2/4), StepSize and StepMin/StepMax
//   (tilt units, 1 = 45°; the band is clamped to the hardware's [-1,1]), Grouping (AllFour | ByFixture |
//   ByArm | Crossed) and Relationship (Identical | Mirrored | Opposing). Spiders scope only; the
//   Curtain scope falls back to Fixed.
//
// SpiderLensAnimationSettings gains (Spiders scope only; defaults reproduce the pre-M5 behaviour):
//   ActivationRelationship, ColorRelationship : LensRelationship = Identical
//   RelationshipOffset (0.5), ColorOffsetSteps (1), IndependentPattern (Chase)
//   ArmBForeground, IndependentForeground : SpiderLensColorSource? = null
//   Global : GlobalLensPattern? = null            // when set, the relationship fields are unused
//
// public enum LensRelationship { Identical, Mirrored, Complementary, Offset, Independent }
// public enum LensRole { Off, Primary, Secondary, Accent }
// public sealed record GlobalLensPattern { IReadOnlyList<int> Order; IReadOnlyList<LensRole>? Roles; }
//   Order: cell indices 0..15 over [L-A1..A4, L-B1..B4, R-A1..A4, R-B1..B4]; bad/repeated entries ignored.
//
// Spider choreography (M6) — see Specs/Show/03-Engines.md, "Spider multi-stage choreography".
//
// MotionProfile.SpiderChoreography : SpiderChoreographySettings?   (Spiders scope; takes over its lens animation and movement)
//
// SpiderChoreographySettings  (every list defaults to empty = "all"; every range is [Min, Max])
//   Timing, StepBeats, StepBars, StepSeconds          what one step is
//   Families      : ChoreographyFamily[]              ArmToArm | ArmByArm | Serpentine | Interleave | Converge | Ripple | Scatter
//   Colors        : LensRole[]                        palette roles an execution may use (Off ignored)
//   ColorModes    : ChoreographyColorMode[]           Uniform | PerFixture | PerArm | PerLens
//   DensityMin/Max (0..16), BuildStyles/ReleaseStyles : RevealStyle[] (Progressive | Grouped | Instant), GroupSize
//   RepositionProbability, MoveProbability, HoldStepsMin/Max, MoveStepsMin/Max, LifetimeMin/Max (soft), LensMotion
//   Groupings : ArmGrouping[], Relationships : ArmRelationship[], IndependentProbability
//   StepSize, StepMin, StepMax                        tilt units (1 = 45°), clamped to [-1,1]
//
// ChoreographyTemplate(Name, Description, Settings) — SpiderChoreographyTemplates.All
//
// Wash choreography (M7) — see Specs/Show/03-Engines.md, "Wash choreography".
//
// MotionProfile.WashChoreography : WashChoreographySettings?     (replaces the old WashChaseSettings / ChaseScope)
//   Pattern : WashPattern        Chase | PairExchange | Ripple | BuildRelease | AlternatingGroups | IntensityWave
//   Fixtures : string[]          WL, WR, L1, L2, R1, R2 — any subset, in run order; empty does nothing
//   Direction : ProgressionMode  Forward | Reverse | PingPong
//   Size, Levels                 runner / block / chunk / wave width; intensity levels for the wave (2 = on/off)
//   Colors : WashColorMode       Primary | Dual | Spread | Traveling      (palette roles only — Motion invents no hue)
//   Timing, StepBeats, StepBars, StepSeconds                              what one step is
//
// WashPresets.All — named fixture orders (data that fills Fixtures; never a limit).
//
// Pixel Bar (M2) — see Specs/Show/03-Engines.md, "Pixel Bar".
//
// MotionProfile.PixelBar : PixelBarSettings?                      null = Motion says nothing; Stage's solid colour stands
//   Base      : PixelBarBase           Source Off|Solid|Gradient, RoleA (null = Stage's colour), RoleB, RoleC?, Blend Hsv|Rgb,
//                                      SpreadZones (8), DriftSeconds (0), DriftDirection, Level (1)
//   Animation : PixelBarAnimation?     Heads, Width, Decay, Occupancy Head|Build|BuildRelease,
//                                      Order Sequential|Random|RandomWalk|Shuffle|AlternatingEnds, Direction, Mirror, Opposed,
//                                      Colour Primary|Secondary|Accent|Dark, Strength, Motion Stepped|Smooth,
//                                      Timing, StepBeats, StepBars, StepSeconds
// PixelBarPresets.All — named parameter sets (Chase, Comet, Ripple, Crossing, Alternating, Alternating Ends,
//   Build & Release, Scatter, Sparkle, Shuffle Fill, Pulse); data that fills Animation, never a limit on it.
// Built only from scalars, enums and nested records, so ProfileValues and ProfileSource need no new case.
//
// Path choreography (M1, experimental) — see Specs/Show/03-Engines.md, "Path choreography".
//
// MotionProfile.PathChoreography : PathChoreographySettings?      null = Motion says nothing; nothing else changes
//   Path       : PathGeometry          Label, Nodes: PathNode(Fixture, Zone?) — a wash by name, or the bar's zone 0–7. PathPresets.Curtain =
//                                      WL, Pixel Bar[0..7], WR; PathPresets.CurtainBarFlipped; PathGeometry.Reversed()
//   Direction  : Forward|Reverse|PingPong      Wrap (ring vs restart; PingPong ignores it)
//   Width, Tail : nodes at full / nodes of fade behind the runner
//   Motion     : Stepped|Smooth        Timing, StepBeats, StepBars, StepSeconds (seconds per node-step for Timer)
//   ColourMode : Fixed|Gradient        ColourA, ColourB, ColourC?, ColourRate (multiple of the head's speed), ColourBlend Hsv|Rgb
//   Background : Floor|Dark            Floor: wash at Stage's Min, bar zone on its Base; Dark: wash suppressed, bar zone black
// While set, the path owns the washes it names (WashChoreography skips them) and the bar zones it names (PixelBar.Animation does not
// run; PixelBar.Base still draws). PathNode is a plain record and PathGeometry names its label `Label` (not `Name`) so ProfileSource
// can emit it. Catalog: Curtain Wave · Forward / Ping-Pong / Rhythmic in MotionProfiles.All, bound to no Vibe; their settings are
// PathPresets.Waves (PathWavePreset), the one definition both the profiles and Studio's Preset picker read. PathPresets.MatchingWave and
// PathPresets.Identify decide when Studio shows "Custom".
//
// Path choreography, M2 additions (all optional; the defaults reproduce M1 exactly):
//   PathChoreographySettings.Gesture : Wave|Converge|Diverge|CallResponse     BarAligned : bool (Beat timing: step on the bar line)
//     CallResponse only: ResponseOrder Sequential|Alternating, ResponseDelay 0-8 (steps), CallRole, ResponseRole, ResponseLevel [0,1]
//   Routes: PathPresets.Curtain (PB1-8), ExtendedCurtain (WL, PB1-8, WR; the default), LeftCascade, RightCascade, WallDialogue;
//     PathGeometry.BarFlipped(), .Reversed(), .HasBar; PathPresets.Identify(route) -> (preset, flipped)?
//   PathPresets.Waves now lists seven gestures (adds Converge, Diverge, Call & Response Sequential / Alternating).
//   SpiderChoreographySettings.StartOn : Immediately (default) | PhraseBoundary | PathWrapped | PathReversed | PathSegmentStarted
//   Normalize (PathPatterns): Wrap only applies to a Wave that is not a Ping-Pong; Converge/Diverge drop Reverse; Call & Response
//     drops Ping-Pong; ResponseDelay clamps to 0-8, ResponseLevel to [0,1]; Width and Tail clamp to the route's node count.
//
// UvProfile.UvOnlyNames : IReadOnlyList<string> (M4)   fixtures from FixtureNames that carry only UV while the profile is lit:
//   colour (Color and every SegmentColors zone) fades to black and the master dimmer rises to 1. Empty = unchanged.
//   Catalog: "Pixel Bar UV" (Pixel Bar alone, UV Only) and "Full Room UV" (six washes + Pixel Bar, UV Only, Spot and Spiders dark). Studio edits it with one checkbox per fixture and a single global UV Only (UvSelection): on = every selected fixture is in UvOnlyNames.
//
// Room brightness budget (M8) — see Specs/03-Show.md, "Room Brightness Budget".
//
// StageProfile.Budget : RoomBrightnessBudget?     null (every catalog profile) = no budget. Read live; not part of a look.
//   Enabled (false), MaxBrightness (0.5 — fraction of the whole rig at full white), ReleaseSeconds (0.25)
//   WashWeight 1.0, SpotWeight 0.6, SpiderWeight 1.2, PixelBarWeight 2.0, UvWeight 0.15
//                                                   PROVISIONAL — not calibrated to the room. UvWeight is a share of a wash's
//                                                   (or the Pixel Bar's) own weight. PixelBarWeight 2.0 is only the LED-count ratio to a wash.
//   FixtureWeights : name -> weight                 per-fixture overrides of the family weight

public enum MotionStyle
{
    Static,     // no motion
    Chase,      // sequential runner across fixtures in the group
    Sweep       // continuous tilt sweep (Spider only)
}

public enum MotionSpeed
{
    Slow,
    Medium,
    Fast
}

public sealed record ChaseSettings
{
    public int RunnerSize { get; init; }            // number of active fixtures in runner
    public ChaseDirection Direction { get; init; }
    public float InactiveIntensity { get; init; }   // [0..1] dimmed intensity for non-runner fixtures

    public ChaseStepBeats StepBeats { get; init; } = ChaseStepBeats.One;
    // How many beats between each runner step. Expressed in musical beats so the
    // chase feels rhythmically aligned when TempoState is Locked.
    // Falls back to energy-delta driven when BPM confidence is low.
}

public enum ChaseStepBeats
{
    One  = 1,   // step every beat   — fast, energetic
    Two  = 2,   // step every 2 beats — moderate
    Four = 4,   // step every 4 beats — slow, deliberate
}

public enum ChaseDirection
{
    LeftToRight,
    RightToLeft,
    CenterOut,
    EdgeIn
}

public sealed record SpiderTiltSettings
{
    public float BaseAngle { get; init; }   // [0..1] normalised center position
    public float SweepRange { get; init; }  // [0..1] normalised sweep width
    public bool Mirror { get; init; }       // SpiderL and SpiderR sweep in opposite directions
}
```

---

## TransitionProfile

Constrains what `TransitionEngine` does. Defines when look changes are triggered and how long they take.

Two trigger modes — mutually exclusive:

- **Timer** — fires after a randomised interval within `[MinSeconds, MaxSeconds]`.
- **Beat** — fires on a musical phrase boundary; the interval is expressed in whole phrases (1, 2, 4, 8, 16, or 32). At 120 BPM one phrase ≈ 8 s; 32 phrases ≈ 4.3 min (roughly the length of one song). When `TempoState` is not `Locked`, Beat mode falls back to timer-like behavior using `FallbackSeconds`.

```csharp
public sealed record TransitionProfile
{
    public string Name        { get; init; }
    public string DisplayName { get; init; }
    public string Description { get; init; }

    public TransitionTriggerMode Mode { get; init; }

    public float BlendDuration { get; init; }
    // Seconds for the crossfade between current and next look.

    public float QuietSuppressionMinDuration { get; init; }
    // Minimum seconds of quiet/silent state before transitions are suppressed.

    // ── Timer mode ────────────────────────────────────────────────────
    public float MinSeconds { get; init; }
    // Required when Mode is Timer. Lower bound of the randomised interval.

    public float MaxSeconds { get; init; }
    // Required when Mode is Timer. Upper bound of the randomised interval.

    // ── Beat mode ─────────────────────────────────────────────────────
    public TransitionPhraseCount Phrases { get; init; }
    // Required when Mode is Beat. Number of phrases between look changes.

    public float FallbackSeconds { get; init; }
    // Beat mode only. When TempoState is not Locked, fire after this many
    // seconds rather than waiting for a phrase boundary that may never come.
}

// ── Independent Stage cadence (M10) ──────────────────────────────────────────
public sealed record TransitionProfile
{
    // … fields above …
    public LayerCadence? StageCadence { get; init; }
    // Null (every catalog profile): Stage follows the cadence above — one clock, Color and Stage change
    // together. Set: the fields above schedule Color alone and this schedules Stage on its own clock.
    // Applies to evolution within a Vibe; a handover always blends both layers at once.
}

public sealed record LayerCadence
{
    public TransitionTriggerMode Mode          { get; init; }
    public float                 BlendDuration { get; init; } = 2f;
    public TimerSettings?        Timer         { get; init; }
    public MusicSettings?        Music         { get; init; }
    // QuietSuppressionMinDuration is shared by the two layers.
}

public enum TransitionTriggerMode
{
    Timer,   // fires on a wall-clock interval (MinSeconds..MaxSeconds)
    Beat,    // fires on phrase boundaries; falls back to FallbackSeconds when not Locked
    Manual   // ForceNextLook() only
}

public enum TransitionPhraseCount
{
    One      =  1,   //  1 phrase  =  16 beats  ≈  8 s @ 120 BPM
    Two      =  2,   //  2 phrases =  32 beats  ≈ 16 s
    Four     =  4,   //  4 phrases =  64 beats  ≈ 32 s
    Eight    =  8,   //  8 phrases = 128 beats  ≈ 64 s
    Sixteen  = 16,   // 16 phrases = 256 beats  ≈ 128 s
    ThirtyTwo = 32,  // 32 phrases = 512 beats  ≈ 256 s  (≈ 1 song)
}
```

---

## EffectsProfile

Constrains what `EffectsEngine` produces — both baseline continuous behavior and temporary operator-triggered overlays.

### Baseline vs. Temporary

EffectsEngine owns two lifecycle categories of effect behavior:

- **Baseline** — runs every tick as part of the current look. Laser ambience, authored once per laser: `FrontLaser` and `BackLaser` independently. Null = that fixture stays dark; non-null = that behavior plays continuously on that fixture alone.
- **Temporary** — time-limited overlays triggered by the operator: strobe hits, Blackout. Governed by their own duration and nothing else.

UV (2026-10-01) and Laser (2026-10-02) both used to have a temporary half too — a toggle sampled once, and a momentary burst, respectively — and both left it. Neither fits either category above cleanly: UV is a held, fading target (`IShowService.SetUvProfile`), and baseline laser content is simply the only laser concept left, now reachable from Live the same way Studio's Effects/Laser tab always reached it. See `Specs/03-Show.md`, "Laser".

**No re-trigger rate limit.** `StrobeCooldown` and `LaserCooldown` once lived on this profile and swallowed a trigger arriving too soon after the last one. They were removed on 2026-09-30: the operator is the only author, stands in the room, and hears and sees the result immediately, so a control that silently does nothing is worse than one that fires twice — its only feedback is indistinguishable from a broken button. A trigger arriving mid-burst now replaces the running profile and re-dates the expiry from that moment, so holding the button reads as a sustained effect. (`MusicTrigger.Cooldown` on `TransitionProfile` is a different concept and is unaffected: that one rate-limits an *automatic* trigger, where nobody is watching for a response.)

**Operator-triggered effects are not gated per Vibe.** UV, Strobe, and Laser used to be constrained by `StrobeAllowed`/`UVAllowed`/`LaserAllowed` booleans on this profile — the catalog reset left 14 of 18 vibes on a profile that permitted none of the three and the other three permitting only UV, which silently rejected every operator trigger on almost every vibe. Those fields are gone. The operator can always reach all three from Live, the same way Blackout works globally from the Crown (`Specs/UI/02-Shell.md`) — Effects are a performance instrument, not part of a Vibe's authored look.

```csharp
public sealed record EffectsProfile
{
    public string Name        { get; init; }
    public string DisplayName { get; init; }
    public string Description { get; init; }

    // Baseline laser content is all this profile carries. No cooldowns, no allowed flags:
    // nothing here has any say over whether an operator trigger is honoured.

    // One per laser, authored independently. Null = that fixture stays dark.
    // Not derived from each other: the two are aimed at different surfaces from
    // different throws, so a profile that wants them matched says the same thing twice.
    public LaserBehavior? FrontLaser { get; init; }   // room-centre
    public LaserBehavior? BackLaser  { get; init; }   // backdrop
}

public enum LaserSlot { Front, Back }
// Two values, not a general per-fixture key: the rig has exactly two lasers and
// will not grow a third. ShowDirector.SlotOf maps fixture → slot by Placement.Zone.

public sealed record LaserBehavior
{
    public LaserBankBehavior  BankA { get; init; }      // the projection; always present
    public LaserBankBehavior? BankB { get; init; }      // null — the default — leaves it dark
}

public sealed record LaserBankBehavior
{
    public LaserContentMode Mode { get; init; }
    // Clip | Geometry | ClipShuffle | GeometryShuffle.
    // Mode means "read this part of the record and ignore the rest".

    // Clip mode
    public string ClipName { get; init; }              // named clip in LaserContentCatalog
    public LaserClipPlayback Playback { get; init; }    // ForwardLoop | PingPong | OnceAndHold
    public float FramesPerSecond { get; init; }         // authored playback rate

    // Geometry mode
    public float ShapeHoldSeconds { get; init; }        // 0 = hold the first pattern

    // Both geometry modes — authored in both, never rolled
    public LaserMotion Rotation { get; init; }
    public LaserMotion Zoom { get; init; }
    public LaserMotion Drift { get; init; }

    // The shuffle modes. Only the authored mode's record is non-null.
    public LaserClipShuffle?     ClipShuffle     { get; init; }
    public LaserGeometryShuffle? GeometryShuffle { get; init; }

    // The two fixed modes
    public LaserColorTreatment Color { get; init; }
}

public enum LaserClipPool { Animated, Everything }
// Animated = LaserContentCatalog.AnimatedClips (FrameCount > 1).
// Everything = SelectableClips, stills included. Derived, never hand-listed.

public sealed record LaserClipShuffle
{
    public LaserClipPool Pool { get; init; }           // default Animated

    public int   MinLoops { get; init; }                // loops, not seconds
    public int   MaxLoops { get; init; }                // Min == Max pins the count
    public float MinFps   { get; init; }
    public float MaxFps   { get; init; }

    public IReadOnlyList<LaserColorTreatment> Colors { get; init; }  // empty = each clip's native palette
}

public sealed record LaserGeometryShuffle
{
    public IReadOnlyList<string> Shapes { get; init; }   // curated names; empty = dark bank
    public float MinHoldSeconds { get; init; }
    public float MaxHoldSeconds { get; init; }
    public IReadOnlyList<LaserColorTreatment> Colors { get; init; }
}
```

### The shuffle modes

*Added 2026-09-30.* `Clip` and `Geometry` each author one decision and hold it. The two shuffle modes
author a **space of decisions** and let the engine walk it, which is what a laser that has to stay
interesting for an hour needs: a single clip at a single rate in a single colour stops being looked at
after the third pass.

**Clip, rate and colour are one selection on one clock.** A new clip arrives already at its new rate and
in its new colour, rather than each dimension drifting on a timer of its own. Three independent clocks
would produce colour changes mid-animation, which read as a fault in the fixture rather than as variety —
the room sees "the laser glitched", not "the laser moved on".

**The loop is the unit, not the second.** A selection lasts a whole number of the clip's own cycles, so
it always ends on a frame the clip was drawn to end on. Cutting the ostrich off mid-stride reads as
broken; the same clip stopped at the end of its run reads as finished. `StepsPerLoop` in
`LaserContentCatalog` is what one cycle costs — `FrameCount` forward, `(FrameCount - 1) * 2` ping-pong.
`ShapeHoldSeconds` and the geometry shuffle's hold range stay plain durations, because a static shape has
nothing to truncate.

This also gives `OnceAndHold` the "and then move on" it never had. Authored on its own, Pooh & Butterfly
plays, lands and parks forever; inside a shuffle it plays, lands, sits for the rest of its loop budget and
hands over.

**Playback style is never rolled.** Each clip brings its own authored `Recommended` style, which is what
makes a mixed pool safe: ping-ponging the dolphin would be a different clip, not a variation on it.

**Motion is never rolled either.** A geometry shuffle reads `Rotation`/`Zoom`/`Drift` straight off the
bank. A shuffle that also randomised *how* the shape moves would read as a malfunction rather than as
variety, and the room cannot tell a rolled rotation from a fixture losing its mind.

**Clip pools are derived; shape pools are authored.** The asymmetry is deliberate. "Clips that animate" is
a property the catalog can answer, so `LaserClipPool` names a rule rather than a list and cannot drift
from the catalog. No property distinguishes a geometry pattern that suits a room from one that does not,
so for the 25 curated shapes the picking *is* the artistic choice and the profile has to carry it. A
one-item `Shapes` list is consequently also the only way a profile pins one specific named shape.

**An empty pool is a real state, not a mistake.** No colours ticked means every clip plays in its native
palette. No shapes ticked means the bank is dark — the same graceful-degradation answer a bank gives for
any content it cannot render.

**The selection is the one piece of laser state not derived from the clock.** It is also the smallest such
piece: frame position *within* a selection is still pure elapsed-since-selection, so a dropped or long
tick cannot desynchronise an animation. Only a re-roll can be delayed, by one tick, which nobody sees.
Each bank rolls independently, and a burst rolls on a playhead of its own so that it never disturbs a
running baseline selection.

### One bank by default, two only when composed

Both banks project through **one scanner and one aperture**, so a second bank layers into the same
beam field — it does not cover more room. This is not Spider's bars A and B, which really do point at
opposite walls. A second bank therefore buys something in exactly two cases:

- **Scene composition** — a clip drawn to sit on another, named by the subject clip's
  `LaserClip.ComposesWith` hint: the running ostrich and the ground lines it stands on.
- **Interacting geometry** — two shapes the operator chose to read together.

Every other use is a cost: more points through a fixed scanner budget, dimmer and busier.

Banks are **authored independently and never derived**. An earlier model offered `LaserBankPairing`
(Single / Mirror / Contrast) plus a `UseCompanionBank` flag, generating bank B from bank A by mirroring
it or counter-drifting it into a "contrasting" shape. Through one aperture those twins read as clutter
rather than as coverage, and the vocabulary invited the false Spider analogy. Both are gone: bank B is
a `LaserBankBehavior` like bank A, with its own content, its own motion, and **its own colour**.

Nothing enforces that two animated clips are not stacked — the scanner point budget used to be
protected by construction, since bank B could only ever hold a static frame. It is now the operator's
business, and the catalog is where it is guarded: a clip named as someone's `ComposesWith` is a single
frame (`Aurora.Rig.Tests`). A bank that cannot render its content goes dark on its own without taking
the other bank with it.

Content is named, never numbered: `ClipName`, `LaserMotion` and `LaserColorTreatment` resolve through `LaserContentCatalog` in Aurora.Rig, which owns every fixture byte. An unknown `ClipName` is treated as no baseline laser rather than a crash or a guessed pattern.

`Color` is a `LaserColorTreatment`, never an `RgbColor`. The fixture has seven solid colours and two animated palettes and nothing else — the enum *is* the gamut. Laser colour is therefore independent of the Vibe's `ColorProfile`: a profile cannot ask a laser to match the wash palette, because the colour it wants usually does not exist. See `Specs/Rig/07-Laser.md`.

Baseline laser behavior runs continuously whenever `FrontLaser` or `BackLaser` is authored. When both are null, both lasers are dark until the operator triggers a burst.

---

## AtmosphereProfile — a catalog with no per-Vibe binding

*Ruled 2026-09-26, ownership refined 2026-09-27; implemented as `AtmosphereProfiles` in
`Aurora.Show/Catalog/Profiles/`. Design and rationale: `Specs/05-Rig.md`, "Atmosphere is a fifth fixture
family". **Every pump and fan number in the catalog is provisional and uncommissioned** — see the ladder
below.*

The haze level is authored as a named catalog entry, and **no Vibe binds one.** That is what sets this
entry apart from the other five in this file — not that it fails to be a profile (it shares this file's
whole shape: `DisplayName`/`Description`, authored-in-code, catalog-and-recompile tuning), but that no
`VibeDefinition` selects one and no engine *decides* which one is active. `EffectsEngine` holds the
operator's selection as a target and fades the room-facing Pump/Fan toward it every tick over a fixed
~1s, the same role and shape it plays for `UvProfile` — see `Specs/Show/03-Engines.md`, "EffectsEngine".
This replaces an earlier ruling that put the value directly on `ShowDirector`, outside every engine; the
value itself, and the fact that nothing *artistically* decides it, are unchanged — the fade (closed
2026-10-02) is arithmetic on the operator's own two numbers, not a decision about what they should be.

```csharp
public sealed record AtmosphereProfile
{
    public const float  FanFloor = 0.20f;           // the hardware's floor, not a choice
    public const string OffId    = "atmosphere.off"; // both sides of an OFF control need it

    public string Id          { get; init; }  // stable key, e.g. "atmosphere.medium"
    public string DisplayName { get; init; }  // operator-facing label
    public string Description { get; init; }  // what the room looks like at this setting

    public float  Pump { get; init; }  // [0..1] density output; 0 = pump closed
    public float  Fan  { get; init; }  // [FanFloor..1] dispersal
}
```

The field is `Id`, not `ProfileId` — `Aurora.Rig.FixtureProfileStore.AtmosphereProfileId` already names a
different concept (the DMX channel-config identifier, `"atmosphere.fazer.2ch"`); reusing that word here
for the catalog selection (`"atmosphere.medium"`) would collide in meaning across layers, even though the
two live in different namespaces and would not collide in the compiler.

The two consts are part of the contract rather than implementation detail. `OffId` exists so an operator
surface can reach for "closed pump" without spelling the string — Live's pill does, and the Rig page's
editor will. `FanFloor` is the default value of `Fan`, so a profile that omits it is authored at the floor
rather than at zero.

**A profile is a pump-and-fan pair, not a density scalar.** The same pump with the fan up reads as an even
medium across the room; with the fan down it gives a plume near the unit. Same fluid, same consumption,
different room. So "minimal, spread" and "minimal, local" are two profiles rather than one profile with a
modifier — which is why `Fan` is authored here and not derived from `Pump`.

**`Fan` has no value below 0.20.** The Z-350's fan cannot stop; `Specs/Dmx/05-Mappers.md` maps anything
at or below 20% to the same byte. Authoring `Fan = 0f` would be a lie about the hardware.

### Profile ladder

| Id | Role | Pump | Fan |
|---|---|---|---|
| `atmosphere.off` | Pump zero, fan at the hardware floor. **Not a power-down** | 0.00 | 0.20 |
| `atmosphere.minimal` | Lowest setting that reads as haze rather than nothing | 0.02 | 0.60 |
| `atmosphere.medium` | The working default for beam work | 0.06 | 0.60 |
| `atmosphere.high` | The ceiling — past this the room flattens to grey | 0.12 | 0.60 |

**Those four numbers are placeholders, not measurements.** Every value is *tbd* until the unit is
commissioned in the room (`BACKLOG.md`, "Commission the hazer"): the useful window here is expected well
below the machine's rating, around `Pump` 0.01–0.12, so they are placed inside that window rather than
guessed from the datasheet — which would be wrong in the direction that matters. They exist because the
catalog has to compile, and retuning means editing a field.

**Dispersal variants are not authored yet.** The ladder carries one `Fan` value for all three live rungs,
because dispersal is what would distinguish a "minimal, spread" from a "minimal, local" and whether this
room wants that distinction is a question only the room can answer. Add them when it does, not before.

**`Off` is a profile, not a power-down.** Pump zero, fan at floor, heat exchanger still hot — so resuming
takes seconds instead of the 4.5-minute warm-up. That reversibility is load-bearing rather than
incidental: the reason to reach for `Off` is a guest reacting to the haze, and a control that costs five
minutes to undo would not get used.

### Why there is no ceiling or rate-limit field here

Both were designed and dropped. A maximum-density field existed to stop an engine free-running to a bad
number, and there is nothing to guard against: `EffectsEngine` fades toward the operator's selection
over a fixed ~1s and settles there, with no artistic computation of what the target itself should be —
the profiles *are* the commissioned numbers, so `high` is the ceiling regardless of how the number gets
there. A rate-limit field existed to make beat-rate pump modulation unrepresentable, and a discrete
selector does that for free: there is nothing to rate-limit when the only writer is a person pressing a
pill, and the fixed cosmetic fade is an engine constant, not an authored per-profile field, so it is not
the rate-limit field this section already declined. Do not reintroduce either.

### What this shares with the rest of this file, and what it does not

Shares: authored in code, immutable record, the code is the configuration, tuning means editing a field
and recompiling. Held as a target and faded toward by `EffectsEngine` — the same mechanism `UvProfile`
already uses, not a special case built for this one catalog.

Does not share: no `VibeDefinition` binding, no `ProfileOverrides` field, no `Emit` overload, and no
engine *decision* — `EffectsEngine` holds this value without computing it, exactly as it already does for
`UvProfile` between triggers. `ProfileSource` does not serialise profiles — there is no Studio control
constructing one at runtime yet, so there is nothing to get *out* of a session. Profiles are tuned on the
Rig page in semantic pump and fan percentages, the same way every other fixture is tuned there, and
promoted by editing the catalog.

---

## Session Profile Overrides

Profiles are authored in code and are not modified at runtime. `AuroraSessionService` holds a `ProfileOverrides` record as session state. For each engine whose field in `ProfileOverrides` is non-null, ShowDirector uses that value instead of the Vibe-resolved profile. Engines whose field is null continue to use their Vibe-resolved profile.

**Pages that set overrides:**
- **Studio page** — constructs a modified profile from engine control parameter values and pushes it on every change.
- **Vibes page** — swaps one or more profile bindings from the picker selection and pushes on every change.
- Live page and Rig page never set profile overrides.

**No gating.** Studio and Vibes are always in edit mode; every change pushes immediately. There is no Manual toggle on either page — Manual is a Rig concept covering fixture intents, not profiles. See `Specs/08-UI.md`, "Editing on `Tuning` pages".

**Clearing rules:**
- Overrides survive Phase and Vibe changes — they are not cleared by navigation.
- Overrides are cleared by: the Reset button, or app restart.
- App restart always returns all engines to Vibe-resolved defaults — overrides are never persisted.

**Restore Defaults:**
- Restore one engine: update `ProfileOverrides` with that engine's field set to null. No separate API needed.
- Restore all engines: `ClearProfileOverrides()`.

**Immediate look regeneration:** `ShowDirector.SetProfileOverrides` compares each incoming override field by reference against the current stored value. When any field changes, `_nextLook` is nulled — causing the director to regenerate a look on the next tick using the new profiles. This ensures Stage reflects a profile change within one 33 ms tick rather than waiting for the natural transition timer.

**Override visibility and diff:**
- Studio reads `AuroraSessionService.CurrentProfileOverrides` to determine which engines are overridden.
- Studio reads `IShowService.GetVibeProfiles()` to obtain the current Vibe defaults as a `VibeProfiles` record.
- Comparing `VibeProfiles` against `CurrentProfileOverrides` field-by-field gives the full diff of what changed.

---

## Source Emission

The compiled catalog is the only persistence mechanism. Tuning discovered on Studio or Vibes is promoted by editing `Catalog/` and recompiling, so the operator needs to get values *out* of a running session and into source. `ProfileSource` does that translation.

```csharp
namespace Aurora.Show;

public static class ProfileSource
{
    public static string Emit(ColorProfile      profile);
    public static string Emit(StageProfile      profile);
    public static string Emit(MotionProfile     profile);
    public static string Emit(TransitionProfile profile);
    public static string Emit(EffectsProfile    profile);
    public static string Emit(VibeDefinition    vibe);
}
```

Each returns a compilable C# record literal in the house style of the catalog file it belongs in — the same field alignment and comment conventions, so a paste needs no reformatting. `Aurora.UI` calls it from the `TUNED` footer action; nothing else consumes it.

**Rules:**

- **A profile record's `Name` and `DisplayName` are emitted as `"TODO"`.** Naming a profile is an authoring decision. The emitter does not invent one, and carrying the source profile's name through would produce a duplicate catalog identity.
- **A vibe's `Id`, `Name` and `DisplayName` are carried through.** Unlike a tuned profile, a vibe edited on the Vibes page already exists — the paste replaces the vibe it came from, so replacing its identity with placeholders would break every reference to it.
- **`Description` is generated from the field values, never carried through.** A hand-typed description drifts from what it describes: Sunset's mid-saturation analogous profile claimed "Brightness 0.20" while setting `Brightness = 0.10f`, and that profile is bound by `SoftFlow`, the default Sunset vibe, so the wrong value was what a fresh launch rendered. Generating the prose makes that class of drift impossible. The generated sentence **opens with a `TODO: describe when to pick this.` marker and states the facts after it** — what the values *do* is derivable, when an author should reach for the profile is not, and the non-derivable half is the half that is scanned in the picker. Leading with it also means the marker cannot be overlooked in a pasted record.
  - A `StageProfile`'s generated description states each lit group's **intensity band**, not just which groups are lit. In this room the band is the profile's character (`Specs/05-Rig.md`), so a description that omitted it would leave out the part that matters most.
- **`Emit(VibeDefinition)` writes profile bindings by reference name**, not by inlining five records — `Color = ColorProfiles.SlowAnalogous`, matching how `Catalog/Vibes/{Phase}Vibes.cs` is written. A profile tuned in Studio has no catalog field holding it and therefore no name to reference; that binding emits `ColorProfiles.TODO` with a comment saying what to do. The placeholder is **deliberately uncompilable** — a vibe that silently bound `null!` would compile and then render nothing at the party.

- **A profile declaration is followed by a reminder to add it to the catalog's `All` list.** A profile that exists but is not in `All` compiles cleanly and never appears in a picker — a silent failure worth one line of generated comment.

**Placement.** `ProfileSource` lives in `Aurora.Show` beside the records it serialises, not in `Aurora.UI` with the button that calls it. Two reasons, and the first is the load-bearing one:

1. **No test project covers `Aurora.UI`.** An emitter there would silently omit any field added to a profile record later — the same drift pattern this spec exists to prevent. In `Aurora.Show` it is reachable from `Aurora.Show.Tests`, which asserts by reflection that **every settable property of every profile record appears in that record's emitted output**. Adding a field to `ColorProfile` fails the build until the emitter knows about it.
2. Generating `Description` prose requires knowing what the fields *mean* — that a `StageProfile` with three groups disabled "lights the backdrop only", that a `MotionProfile` with no chase, sweep or pulsation is "static". That is Show's knowledge, not the UI's.

This does not make Aurora.Show a UI layer: emitting text makes no artistic decision, touches no channel or byte, and is not part of the tick path.

---

## Non-Goals

Profiles are not a plugin system, a scripting layer, or a runtime configuration API. They are authored constraints — the creative envelope within which engines operate.

Source emission is not serialisation and not persistence. There is no reader — nothing loads a profile from text at runtime. It produces source for a human to paste and a compiler to check; a round-trippable format would be a second source of truth for the catalog, which this spec rules out.

Profile resolution is internal to Aurora.Show. Aurora.UI handles profile objects only on Studio and Vibes pages, exclusively via the session override mechanism described above.
