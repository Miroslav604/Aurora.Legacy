# Aurora.Rig — Data Models

> **Source of truth.** All public C# type contracts for Aurora.Rig live here. Other spec files reference these definitions; they do not redefine them. Conflicts between other files and this file are resolved in favour of this file.

> **Every Atmosphere member below is now in code.** The family was ruled on 2026-09-26 and built in
> Aurora.Rig immediately after; what remains unbuilt is upstream of here — Aurora.Show does not yet
> produce an `AtmosphereIntent`, so `Haze` renders dark (pump closed) on every tick. The design and
> the rulings behind it are in `Specs/05-Rig.md`, "Atmosphere is a fifth fixture family"; the build
> order is in `BACKLOG.md`, "Commission the hazer".

---

## Design Rules

- `RigFrame` and `FixtureFrame` are `sealed record` reference types — immutable after construction.
- All payload types (`WashPayload`, `SpotPayload`, `SpiderPayload`, `LaserPayload`, `AtmospherePayload`) are `sealed record` reference types.
- `RgbColor`, `SpiderLensValue`, and `SpiderMotionIntent` are `readonly record struct` — value types, no heap allocation per instance.
- `EmitterColor` is an `internal readonly record struct` — it does not cross the Show→Rig boundary and is not part of the public API.
- All float channels in payload types are `[0, 1]` after clamping. Renderers clamp before construction; no consumer needs to re-clamp.
- `FixtureIntent.Color` is non-nullable. Aurora.Show always provides a color; `RgbColor.Black` is the off-color.
- Fixtures absent from `RigIntent.Fixtures` are treated as dark — not an error.

---

## Enumerations

### FixtureFamily

```csharp
public enum FixtureFamily
{
    Unknown = 0,
    Wash,    // RGBLAW wash fixture (10ch) — Betopper LPC1218
    Spot,    // RGBL spot fixture (5ch) — ADJ Saber Spot
    Spider,  // RGBW×8 moving-head bar (36ch) — Betopper LM80
    Laser,   // Dual-bank semantic content renderer — 34ch pattern laser (Ehaho L2600)

    Atmosphere,  // Pump + fan fazer (2ch) — Antari Z-350. Emits no light.
    PixelBar,    // Eight RGBWA+UV pixels, global dimmer + strobe (50ch) — Betopper LW2418
}
```

`Atmosphere` is the only family that produces no light. It renders two non-optical channels — pump
(density) and fan (dispersal) — and is therefore the one family for which every colour, dimmer,
strobe and motion field of `FixtureIntent` is meaningless. See `Specs/05-Rig.md`.

### FixtureChannelRole

```csharp
public enum FixtureChannelRole
{
    Unknown = 0,
    MasterDimmer,
    Red,
    Green,
    Blue,
    White,
    Lime,
    Amber,
    UV,
    Strobe,
    Macro,   // Built-in macro / effect selection
    Speed,   // Built-in macro effect speed
    Pan,     // Reserved — not rendered in current rig
    Tilt,    // Reserved — not rendered in current rig

    Pump,    // Atmosphere — fluid/density output
    Fan,     // Atmosphere — dispersal; no off, hardware floor is 20%
}
```

`Pump` and `Fan` are the enum's first non-optical members. Every other role names something about
light; these name a fazer's two mechanisms. They are declared last rather than grouped with
`MasterDimmer` deliberately — `Pump` resembles a dimmer structurally and must not be mistaken for
one (`Specs/Fixtures/Antari-Z-350-Extraction.md`, §4).

### FixtureMountZone

```csharp
public enum FixtureMountZone
{
    Unknown = 0,
    LeftTBar,
    RightTBar,
    Backdrop,
    OppositeWall,
    RoomCenter,
    RoomAmbient,
}
```

### FixtureSide

```csharp
public enum FixtureSide { Unknown = 0, Left, Center, Right }
```

### FixtureMountType

```csharp
public enum FixtureMountType
{
    Unknown = 0,
    TBarClamp,
    CeilingMount,
    FloorStand,
    WallBracket,
}
```

---

## RgbColor

The canonical color representation crossing the Show→Rig boundary. All channels `float [0, 1]`.

```csharp
public readonly record struct RgbColor(float R, float G, float B)
{
    public static RgbColor Black => new(0f, 0f, 0f);
    public static RgbColor White => new(1f, 1f, 1f);

    public static RgbColor FromBytes(byte r, byte g, byte b);
    // Divides by 255f; clamps each channel to [0, 1].

    public static RgbColor Lerp(RgbColor a, RgbColor b, float t);
    // Linear interpolation; t clamped to [0, 1].

    public RgbColor Scale(float intensity);
    // Multiplies each channel by intensity; clamps result to [0, 1].

    public RgbColor Clamp();
    // Clamps each channel to [0, 1].
}
```

`Windows.UI.Color` is never used in Aurora.Rig. Aurora.UI converts `RgbColor` to `Windows.UI.Color` at the UI layer boundary.

---

## FixtureChannelDefinition

One DMX channel within a fixture profile. Immutable.

```csharp
public sealed record FixtureChannelDefinition
{
    public int               Offset       { get; init; }  // 0-based within fixture's channel block
    public string            Label        { get; init; }  // e.g. "Red", "Master Dimmer"
    public FixtureChannelRole Role        { get; init; }
    public byte              DefaultValue { get; init; }  // default: 0
    public byte              MinValue     { get; init; }  // default: 0
    public byte              MaxValue     { get; init; }  // default: 255
}
```

---

## FixtureCapabilities

What a fixture can express semantically. Aurora.Show consults this before populating `FixtureIntent`.

```csharp
public sealed record FixtureCapabilities
{
    public bool SupportsDimmer   { get; init; }
    public bool SupportsStrobe   { get; init; }
    public bool SupportsColor    { get; init; }
    public bool SupportsMotion   { get; init; }   // Spider tilt bars
    public bool SupportsSegments { get; init; }   // Per-lens colors (Spider)
    public bool SupportsUv       { get; init; }

    public bool SupportsAtmosphere { get; init; } // Pump + fan (Atmosphere)
}
```

**Why a seventh flag.** The Atmosphere profile answers `false` to all six original flags — no dimmer,
no strobe, no colour, no motion, no segments, no UV. An all-false capability set is indistinguishable
from a misconfigured profile, and `SupportsAtmosphere` is what makes the Atmosphere profile's "no"
answers deliberate. It is a capability flag, not a family test: code that needs the family should read
`FixtureProfile.Family`.

---

## FixturePlacement

Physical position in the venue. No WinUI types.

```csharp
public sealed record FixturePlacement
{
    public FixtureMountZone Zone       { get; init; }
    public FixtureSide      Side       { get; init; }
    public FixtureMountType MountType  { get; init; }
    public int              GroupIndex { get; init; }  // ordinal within zone (0 = first)

    // Optional spatial hints for preview (future use):
    public float? NormalizedX { get; init; }  // [0, 1] left to right
    public float? NormalizedY { get; init; }  // [0, 1] back to front
}
```

---

## FixtureProfile

Complete DMX channel layout and capabilities for one fixture model. Static data held by `IFixtureProfileStore`.

```csharp
public sealed record FixtureProfile
{
    public string                             ProfileId    { get; init; }  // e.g. "wash.limeamber"
    public string                             DisplayName  { get; init; }  // e.g. "Wash RGBLA 10ch"
    public FixtureFamily                      Family       { get; init; }
    public int                                ChannelCount { get; init; }
    public FixtureCapabilities                Capabilities { get; init; }
    public IReadOnlyList<FixtureChannelDefinition> Channels { get; init; }
}
```

**Validation invariants (enforced at construction):**
- Channels are contiguous offsets 0 through `ChannelCount − 1`.
- `ChannelCount` equals `Channels.Count`.
- At least one channel.

### Default Profile Inventory

| ProfileId | Family | Channels | Channel layout |
|---|---|---|---|
| `wash.limeamber` | Wash | 10 | 0=MasterDimmer, 1=Red, 2=Green, 3=Blue, 4=Lime, 5=Amber, 6=UV, 7=Strobe, 8=Macro, 9=Speed |
| `spot.rgbl.5ch` | Spot | 5 | 0=Red, 1=Green, 2=Blue, 3=Lime, 4=MasterDimmer |
| `spider.rgbw.36ch` | Spider | 36 | 0=TiltA, 1=TiltB, 2=MasterDimmer, 3=Strobe; 4–35 = 8 lenses × 4ch (RGBW): A1(4–7), A2(8–11), A3(12–15), A4(16–19), B1(20–23), B2(24–27), B3(28–31), B4(32–35) |
| `laser.34ch` | Laser | 34 | All 34 channels are raw passthrough; `SupportsDimmer = false` |
| `atmosphere.fazer.2ch` | Atmosphere | 2 | 0=Pump, 1=Fan; `SupportsAtmosphere = true`, all six other capabilities `false` |
| `pixelbar.rgbwauv.50ch` | PixelBar | 50 | 0=MasterDimmer, 1=Strobe; 2–49 = 8 pixels × 6ch (R,G,B,White,Amber,UV): P1(2–7), P2(8–13), P3(14–19), P4(20–25), P5(26–31), P6(32–37), P7(38–43), P8(44–49); `SupportsDimmer`, `SupportsStrobe`, `SupportsColor`, `SupportsSegments`, `SupportsUv` |

**Atmosphere channel note:** both channels have a 000–004 hardware deadband and the fan has no off
(`005` is the first live value; CH2 = 0 means fan 20%). `MinValue`/`MaxValue` cannot express that —
the mapping is a piecewise off-case-plus-offset-span defined in `Specs/Dmx/05-Mappers.md` and derived
in `Specs/Fixtures/Antari-Z-350-Extraction.md`, §1.

**Spot channel note:** Physical ADJ Saber Spot hardware is wired R=CH1, G=CH2, B=CH3, L=CH4, Master=CH5 (0-based: R=0, G=1, B=2, L=3, Master=4). This layout is preserved in the profile.

---

## IFixtureProfileStore

```csharp
public interface IFixtureProfileStore
{
    FixtureProfile GetProfile(string profileId);
    // Throws InvalidOperationException if not found. Use at startup validation.

    bool TryGetProfile(string profileId, out FixtureProfile profile);
    // Returns false if not found. Use in the render path to avoid exceptions.

    IReadOnlyList<FixtureProfile> AllProfiles { get; }
}
```

Populated at startup from a static catalog. No I/O during `Render`.

---

## FixtureInstance

One physical fixture connected to the rig. Immutable after rig construction.

```csharp
public sealed record FixtureInstance
{
    public Guid                   Id           { get; init; }  // stable identity across sessions
    public string                 Name         { get; init; }  // e.g. "WL", "Spider L"
    public string                 ProfileId    { get; init; }  // resolves via IFixtureProfileStore
    public int                    Universe     { get; init; }  // always 1
    public int                    StartAddress { get; init; }  // 1-based, 1–512
    public FixturePlacement       Placement    { get; init; }
    public IReadOnlyList<string>  GroupIds     { get; init; }  // group membership by GroupId

    public const int MinAddress = 1;
    public const int MaxAddress = 512;
}
```

**Universe:** Only `Universe = 1` is supported. Any other value is a validation error — the session will not start.

**Identity:** `FixtureInstance.Id` is a stable `Guid` assigned at rig creation. Aurora.Show keys `RigIntent.Fixtures` by this `Guid`. Aurora.Dmx maps `FixtureFrame.FixtureId` back to `StartAddress` via `RigDefinition`.

**Stable GUIDs:** `CreateDefaultRig()` uses hardcoded GUIDs of the form `a100000N-0000-0000-0000-000000000000`. They are never regenerated.

---

## FixtureGroup

A named group of fixtures. Used by Aurora.Show (stage activation) and Aurora.UI (spatial display).

```csharp
public sealed record FixtureGroup
{
    public string                GroupId        { get; init; }  // stable PascalCase, e.g. "TBarLeft"
    public string                DisplayName    { get; init; }  // e.g. "Left T-Bar"
    public IReadOnlyList<Guid>   FixtureIds     { get; init; }
    public IReadOnlyList<string> CapabilityTags { get; init; }  // e.g. "wash", "motion", "laser"
}
```

---

## RigDefinition

Complete fixture inventory and group structure for one venue rig. Immutable after construction.

```csharp
public sealed record RigDefinition
{
    public string                       Id       { get; init; }  // e.g. "AuroraHomeRigV1"
    public string                       Name     { get; init; }  // e.g. "Aurora Home Rig"
    public int                          Version  { get; init; }  // default: 1
    public IReadOnlyList<FixtureInstance> Fixtures { get; init; }
    public IReadOnlyList<FixtureGroup>   Groups   { get; init; }

    public static RigDefinition CreateDefaultRig();
}
```

### Default Rig Fixture Layout

| Name | ProfileId | Zone | Side | GroupIndex |
|---|---|---|---|---|
| `WL` | `wash.limeamber` | Backdrop | Left | 0 |
| `WR` | `wash.limeamber` | Backdrop | Right | 1 |
| `Spot` | `spot.rgbl.5ch` | RoomCenter | Center | 0 |
| `L1` | `wash.limeamber` | LeftTBar | Left | 0 |
| `L2` | `wash.limeamber` | LeftTBar | Left | 1 |
| `R1` | `wash.limeamber` | RightTBar | Right | 0 |
| `R2` | `wash.limeamber` | RightTBar | Right | 1 |
| `Spider L` | `spider.rgbw.36ch` | LeftTBar | Left | 0 |
| `Spider R` | `spider.rgbw.36ch` | RightTBar | Right | 0 |
| `Laser F` | `laser.34ch` | RoomCenter | Center | 0 |
| `Laser B` | `laser.34ch` | Backdrop | Center | 0 |
| `Haze` | `atmosphere.fazer.2ch` | RoomAmbient | Center | 0 |
| `Pixel Bar` | `pixelbar.rgbwauv.50ch` | CurtainBase | Center | 0 |

`Haze` is the only fixture whose `Side` carries no rendering meaning — it shapes the whole room rather
than pointing anywhere, which is what `RoomAmbient` records. Its `MountType` is `FloorStand`: it is the
only fixture not on a clamp, and the only one whose siting is constrained by clearance and a hot nozzle
rather than by sightlines (`Specs/05-Rig.md`). Its physical position is not yet fixed.

DMX start addresses are hardcoded in `CreateDefaultRig()`, grouped by family so a
channel number tells you what kind of fixture you are looking at:

| Name | Family | Channels | StartAddress | Range |
|---|---|---|---|---|
| `WL` | Wash | 10 | 10 | 10–19 |
| `WR` | Wash | 10 | 20 | 20–29 |
| `L1` | Wash | 10 | 30 | 30–39 |
| `L2` | Wash | 10 | 40 | 40–49 |
| `R1` | Wash | 10 | 50 | 50–59 |
| `R2` | Wash | 10 | 60 | 60–69 |
| `Spot` | Spot | 5 | 70 | 70–74 |
| `Spider L` | Spider | 36 | 100 | 100–135 |
| `Spider R` | Spider | 36 | 150 | 150–185 |
| `Laser F` | Laser | 34 | 200 | 200–233 |
| `Laser B` | Laser | 34 | 250 | 250–283 |
| `Pixel Bar` | PixelBar | 50 | 300 | 300–349 |
| `Haze` | Atmosphere | 2 | 510 | 510–511 |

There are two strides, chosen by fixture size:

- **Small fixtures take one decade each.** A ten-channel wash owns exactly one — `WL`
  is the 10s, `WR` the 20s — and the five-channel `Spot` owns half of the 70s. Packing
  from address 1 instead would save nine channels and straddle every wash across a
  decade boundary. Channels 1–9 are deliberately unused.
- **Large fixtures take a 50-channel slot each:** 100, 150, 200, 250. That leaves 14
  spare channels behind each 36-channel spider and 16 behind each 34-channel laser, so
  a fixture can change mode without renumbering the one after it.

Every start address is therefore a round number that can be dialled from memory rather
than read off carefully — which is what a re-patch actually costs, since it happens at
eleven fixture menus and not in code.

`Haze` breaks both strides on purpose and is not part of the light block. It is parked at the top of
the universe — 510–511, DIP switches 2–9 up and switch 1 down — so that nothing lands on it by
accident, and so that the whole tail from 284 stays contiguous for light fixtures added later. A high
address costs nothing because Aurora always transmits all 512 channels; the reasoning is in
`Specs/05-Rig.md`, "Atmosphere is a fifth fixture family". Highest light channel is 349 (the Pixel Bar, 300–349 — the slot Spider C held until it was retired
on 2026-10-25); with `Haze` patched, 284–299, 350–509 and 512 remain free.

These numbers must match what is set on the physical fixtures. A disagreement is not
a graceful failure — a wash reading spider data goes berserk rather than dark.
`RigValidator` checks range and non-overlap, which is all it can check from software.

### Default Group Layout

| GroupId | DisplayName | Members |
|---|---|---|
| `BackdropWashes` | Backdrop Washes | WL, WR |
| `TBarLeft` | Left T-Bar | L1, L2, Spider L |
| `TBarRight` | Right T-Bar | R1, R2, Spider R |
| `SpotCenter` | Center Spot | Spot |
| `Lasers` | Lasers | Laser F, Laser B |
| `Spiders` | Spiders | Spider L, Spider R |
| `AllWashes` | All Washes | WL, WR, L1, L2, R1, R2 |

---

## FixtureIntent

What one fixture should express this tick. All fields are interpreted per fixture family.

```csharp
public sealed record FixtureIntent
{
    public bool   IsActive { get; init; }
    // False = fixture produces nothing, regardless of other fields.
    // Light families: renderer produces a dark frame.
    // Atmosphere: renderer closes the pump. (The fan floor is hardware — see below.)

    public float  Dimmer   { get; init; }  // [0..1] master intensity
    public float  Strobe   { get; init; }  // [0..1] strobe rate; 0 = no strobe
    public float  UV       { get; init; }  // [0..1] UV intensity (Wash; PixelBar fixture-wide fallback; independent of color)
    public RgbColor Color  { get; init; }  // semantic color; Rig decomposes per family

    public IReadOnlyList<RgbColor>? SegmentColors { get; init; }
    // Per-lens (Spider) or per-pixel (PixelBar) override. When non-null, overrides Color per lens/pixel.
    // Expected count: 8. Mismatched count → renderer pads with Black or truncates.

    public IReadOnlyList<float>? SegmentUv { get; init; }
    // PixelBar only: independent per-pixel UV, 8 entries in [0..1]. Null → every pixel takes UV.
    // A shorter list pads with UV; a longer one truncates. Show does not author it yet.

    public SpiderMotionIntent? SpiderMotion { get; init; }
    // Tilt positions for Spider. Null = hold current position (TiltA = 0, TiltB = 0 in payload).

    public LaserIntent? Laser { get; init; }
    // Semantic laser intent. Null → laser dark.
    // LaserRenderer translates LaserIntent to a 34-byte LaserPayload.

    public AtmosphereIntent? Atmosphere { get; init; }
    // Pump and fan targets for an Atmosphere fixture. Null → pump closed.
    // Re-emitted unchanged every tick for as long as the operator's selection stands.
}
```

**`IsActive` is kept functional for Atmosphere rather than special-cased.** `false` closes the pump,
which is the correct and only sensible reading of "produces nothing" for a fixture that emits no
light. What does not survive the translation is the *word* dark, and the implication that the fixture
falls silent: the Z-350's fan has no off, so a closed pump leaves an audible fan at its 20% hardware
floor. That is a hardware fact, not a fail-safe Aurora chose, and no Rig-layer field can express it.

**Atmosphere ignores `Dimmer`, `Strobe`, `UV`, `Color`, `SegmentColors` and `SpiderMotion` entirely.**
It is not that they are unused defaults — there is no pump or fan meaning to assign them. `Dimmer` in
particular must not be routed to the pump: see `Specs/Fixtures/Antari-Z-350-Extraction.md`, §4.

---

## SpiderMotionIntent

```csharp
public readonly record struct SpiderMotionIntent
{
    public float TiltA { get; init; }  // [-1..1] bar A tilt; -1 = DMX 0, +1 = DMX 255
    public float TiltB { get; init; }  // [-1..1] bar B tilt
}
```

---

## LaserIntent

Semantic input for one laser fixture per tick. Produced by Aurora.Show. `LaserRenderer` translates this to a `LaserPayload` (34 DMX bytes).

```csharp
public sealed record LaserIntent
{
    public LaserProjectionBankIntent BankA { get; init; }
    public LaserProjectionBankIntent BankB { get; init; }

    public IReadOnlyList<byte>? RawChannels { get; init; }
    // Raw 34-byte override. When non-null and exactly 34 bytes, LaserRenderer bypasses all
    // semantic translation and copies these bytes verbatim. For diagnostics and experimentation.
}
```

### LaserProjectionBankIntent

```csharp
public sealed record LaserProjectionBankIntent
{
    public bool Enabled { get; init; }
    // false → renderer writes 0 to CH1/CH18 and default-off values to remaining channels.

    public LaserPatternIntent Pattern { get; init; }
    public LaserTransformIntent Transform { get; init; }
    public LaserColorIntent Color { get; init; }
    public LaserLineStyleIntent LineStyle { get; init; }
    public LaserDrawingIntent Drawing { get; init; }

    public LaserContentComplexity Complexity { get; init; }
    // Caller's hint for scanner budget management. Does not affect byte translation.
    // Aurora.Show uses this to avoid scheduling MovieFrameAnimation + MovieFrameAnimation.

    public LaserSceneRole SceneRole { get; init; }
    // Compositional role of this bank. Does not affect byte translation.
    // Aurora.Show uses this for two-bank scene scheduling decisions.
}
```

### LaserPatternIntent

```csharp
public sealed record LaserPatternIntent
{
    public byte Group  { get; init; }  // CH3/CH20 — content bank selector: 0–239 = movie/animation bank; 240–255 = static geometry bank
    public byte Select { get; init; }  // CH4/CH21 — frame/pattern within selected bank; see 07-Laser.md for catalog
}
```

### LaserTransformIntent

```csharp
public sealed record LaserTransformIntent
{
    public byte BoundaryScale  { get; init; }  // CH2/CH19
    public byte Zoom           { get; init; }  // CH5/CH22 — static scale or autonomous animation
    public byte Rotation       { get; init; }  // CH6/CH23
    public byte X              { get; init; }  // CH7/CH24
    public byte Y              { get; init; }  // CH8/CH25
    public byte XDistortion    { get; init; }  // CH9/CH26
    public byte YDistortion    { get; init; }  // CH10/CH27
    public byte ZoomDepthLimit { get; init; }  // CH16/CH33 — 0 = shrink to dot, 255 = no shrink
    public byte CyclicGrating  { get; init; }  // CH17/CH34
}
```

### LaserColorIntent

```csharp
public sealed record LaserColorIntent
{
    public byte PaletteRemap   { get; init; }  // CH11/CH28 — four 64-value palette groups; 0 = native; see 07-Laser.md
    public byte ColorAnimation { get; init; }  // CH12/CH29 — 0 = native; 8–63 = fixed color; 64+ = animation/cycle
}
```

### LaserLineStyleIntent

```csharp
public sealed record LaserLineStyleIntent
{
    public byte SampleRendering { get; init; }  // CH13/CH30 — dot/point sampling mode
}
```

### LaserDrawingIntent

```csharp
public sealed record LaserDrawingIntent
{
    public byte HoldDuration { get; init; }  // CH14/CH31 — 0 = immediate erase, 255 = long hold
    public byte AnimationMode { get; init; } // CH15/CH32 — draw/erase/ping-pong mode and speed
}
```

### LaserContentComplexity

```csharp
public enum LaserContentComplexity
{
    None,
    StaticGeometry,               // static projected shape — lowest scanner load
    StaticSymbol,                 // authored static icon (butterfly, flower) — safe to pair with anything
    ProceduralGeometryAnimation,  // animated geometry — moderate scanner load
    SupportSceneGeometry,         // simple scene support layer — safe to pair with MovieFrameAnimation
    MovieFrameAnimation,          // movie-frame sequence — high scanner load
    ComplexMovieFrameAnimation,   // heavy movie-frame sequence (breakdancer, dissolve) — do not pair with MovieFrameAnimation or ComplexMovieFrameAnimation
}
```

### LaserSceneRole

The compositional role of this bank in the two-bank scene. Used by Aurora.Show to make scheduling decisions (e.g. avoid PrimarySubject + PrimarySubject with high complexity). Does not affect byte translation in `LaserRenderer`.

```csharp
public enum LaserSceneRole
{
    None,            // no specific role assigned
    PrimarySubject,  // the main visual subject for this tick (e.g. dancer, dolphin)
    SupportLayer,    // a layer that supports or grounds the primary subject (e.g. ground lines)
    Environment,     // ambient fill — background geometry or slow motion
    Accent,          // brief or high-energy punctuation overlay
    TransitionEffect // one-shot or dissolve effect during scene changes
}
```

---

## AtmosphereIntent

What the fazer should be doing this tick. Produced by Aurora.Show's `EffectsEngine` by restating the
operator's current profile selection; `AtmosphereRenderer` translates it to an `AtmospherePayload`.

```csharp
public readonly record struct AtmosphereIntent
{
    public float Pump { get; init; }  // [0..1] density output; 0 = pump closed
    public float Fan  { get; init; }  // [0..1] dispersal; 0 = the hardware's 20% floor, not stopped
}
```

Two fields, both semantic fractions, both current-tick values. There is no rate limit, no ceiling and
no ramp here — the Rig layer holds no state and does not schedule transitions, so there is nothing for
such a field to act on.

**`Pump` and `Fan` are a pair, not a magnitude and a modifier.** The same `Pump` with the fan up reads
as an even medium across the room; with the fan down it reads as a plume near the unit. Show sends
both together because they only mean something together.

**Both are sustained targets, re-emitted every tick.** This is the same contract `Color` already has:
Aurora.Show restates the current value on every tick to maintain a look, and the renderer maps it
statelessly. The room's minutes-long integration of haze is a property of the room and is never
modelled in software. The consequence is that `Pump` must never be driven at musical rates — it is a
Party Phase-timescale value. `Fan` is the only atmosphere parameter physically free to move faster,
and nothing currently does so.

**Neither value is authored by a Vibe or a Party Phase.** The operator selects a named pump-and-fan
profile and it holds until they select another; `EffectsEngine` carries the selection and does not
decide it. There is no atmosphere engine — holding the value is a storage role, not a computation. See
`Specs/05-Rig.md`, "The hazer is an operator instrument, held by EffectsEngine rather than decided by
any engine".

---

## RigIntent

Per-tick input to `IRigService.Render`. Produced by Aurora.Show.

```csharp
public sealed record RigIntent
{
    public long           Sequence   { get; init; }
    // Monotonic counter from Aurora.Show. Propagated verbatim to RigFrame.Sequence.

    public DateTimeOffset ProducedAt { get; init; }
    // When Show produced this intent. Propagated to RigFrame.ProducedAt.

    public IReadOnlyDictionary<Guid, FixtureIntent> Fixtures { get; init; }
    // Keyed by FixtureInstance.Id. Fixtures absent from this map are rendered dark.
}
```

---

## RigFrame

Per-tick output of `IRigService.Render`. One `FixtureFrame` per physical fixture, in rig order.

```csharp
public sealed record RigFrame
{
    public long           Sequence      { get; init; }  // echoes RigIntent.Sequence
    public DateTimeOffset ProducedAt    { get; init; }  // echoes RigIntent.ProducedAt
    public IReadOnlyList<FixtureFrame> FixtureFrames { get; init; }
    // Count always equals CurrentRig.Fixtures.Count.
    // FixtureFrames[i] always corresponds to CurrentRig.Fixtures[i].
}
```

---

## FixtureFrame

Per-fixture rendered output.

```csharp
public sealed record FixtureFrame
{
    public Guid            FixtureId { get; init; }  // matches FixtureInstance.Id
    public float           Dimmer    { get; init; }  // [0..1]
    public float           Strobe    { get; init; }  // [0..1]
    public FixturePayload? Payload   { get; init; }
    // Null = fixture is dark. Invariant: Payload == null requires Dimmer == 0.
}
```

**Atmosphere reads a null payload as "pump closed."** `Dimmer` and `Strobe` are always `0f` for an
Atmosphere fixture, active or not — exactly as they are for a laser — so the null-payload invariant
holds trivially and active state is indicated by `Payload != null`. Preview must not infer "this
fixture is off and therefore invisible" from a null Atmosphere payload: the haze already in the room
does not disappear when the pump closes.

---

## Payload Hierarchy

```csharp
public abstract record FixturePayload;
```

All concrete payloads derive from `FixturePayload`. The set of subtypes is closed — one per fixture family. Aurora.Dmx and preview use pattern matching on the concrete type.

### WashPayload

```csharp
public sealed record WashPayload : FixturePayload
{
    public float R     { get; init; }  // [0..1]
    public float G     { get; init; }  // [0..1]
    public float B     { get; init; }  // [0..1]
    public float Lime  { get; init; }  // [0..1]
    public float Amber { get; init; }  // [0..1]
    public float UV    { get; init; }  // [0..1] — from FixtureIntent.UV, not decomposition
}
```

### SpotPayload

```csharp
public sealed record SpotPayload : FixturePayload
{
    public float R    { get; init; }  // [0..1]
    public float G    { get; init; }  // [0..1]
    public float B    { get; init; }  // [0..1]
    public float Lime { get; init; }  // [0..1]
}
```

### SpiderPayload

```csharp
public sealed record SpiderPayload : FixturePayload
{
    public float       TiltA  { get; init; }  // [-1..1]
    public float       TiltB  { get; init; }  // [-1..1]
    public SpiderLenses Lenses { get; init; }
}

public sealed record SpiderLenses
{
    // Bar A — hardware LEDs 1–4, DMX CH5–20
    public SpiderLensValue A1 { get; init; }
    public SpiderLensValue A2 { get; init; }
    public SpiderLensValue A3 { get; init; }
    public SpiderLensValue A4 { get; init; }
    // Bar B — hardware LEDs 5–8, DMX CH21–36
    public SpiderLensValue B1 { get; init; }
    public SpiderLensValue B2 { get; init; }
    public SpiderLensValue B3 { get; init; }
    public SpiderLensValue B4 { get; init; }
}

public readonly record struct SpiderLensValue(float R, float G, float B, float White);
// All channels [0..1].
```

### LaserPayload

```csharp
public sealed record LaserPayload : FixturePayload
{
    public IReadOnlyList<byte> Channels { get; init; }
    // Always exactly 34 entries. Index 0 = DMX CH1, index 33 = DMX CH34.
    // Aurora.Dmx maps these directly to universe bytes.
    // Produced by LaserRenderer — never constructed directly by Aurora.Show.
}
```

`FixtureFrame.Dimmer` is always `0f` for a laser — active or dark. The laser has no dimmer channel; all output is determined by the 34 channel bytes. Active state is indicated by `Payload != null`.

### PixelBarPayload

```csharp
public readonly record struct PixelBarPixel(float R, float G, float B, float White, float Amber, float UV);  // all [0..1]

public sealed record PixelBarPayload : FixturePayload
{
    public const int PixelCount = 8;
    public IReadOnlyList<PixelBarPixel> Pixels { get; init; }  // exactly 8, index 0 = left-most (CH3–8)
    public IReadOnlyList<byte>? RawChannels { get; init; }     // exactly 50 bytes; verbatim, bypasses everything else
}
```

Every emitter of every pixel is independent, UV included. `FixtureFrame.Dimmer` maps to CH1 and `FixtureFrame.Strobe` to CH2. A raw override leaves `Pixels` at defaults and carries master and strobe in `RawChannels`, so previews decode CH1/CH2 from the raw bytes instead (`EmitterPreview.PixelBarDimmer`/`PixelBarStrobe`).

### AtmospherePayload

```csharp
public sealed record AtmospherePayload : FixturePayload
{
    public float Pump { get; init; }  // [0..1] pump / density output
    public float Fan  { get; init; }  // [0..1] fan / dispersal
}
```

Semantic fractions, not bytes. The 000–004 deadband on both hardware channels and the fan's 20% floor
are Aurora.Dmx's problem, not Rig's — `Specs/Dmx/05-Mappers.md` owns the piecewise mapping, and
`Specs/Fixtures/Antari-Z-350-Extraction.md`, §1 derives it. This is the same division of labour the
other payload types use, and the reason `AtmospherePayload` does not follow `LaserPayload`'s raw-byte
shape: the laser is a raw passthrough because its 34 channels have no semantic decomposition, whereas
two named mechanisms do.

`FixtureFrame.Dimmer` and `.Strobe` are always `0f` for an Atmosphere fixture. It has neither channel,
and `Pump` is not a dimmer.

---

## RigRenderWarning

Produced when a fixture cannot be rendered normally and falls back to dark.

```csharp
public sealed record RigRenderWarning
{
    public Guid   FixtureId { get; init; }
    public string ProfileId { get; init; }
    public string Message   { get; init; }
}
```

---

## RigValidationResult

See `Specs/Rig/05-Validation.md` for the full validation rule set.

```csharp
public sealed record RigValidationResult
{
    public bool                       IsValid { get; init; }
    public IReadOnlyList<RigValidationError> Errors { get; init; }
}

public sealed record RigValidationError
{
    public string Message    { get; init; }
    public Guid?  FixtureId  { get; init; }  // null for rig-level errors
}
```
