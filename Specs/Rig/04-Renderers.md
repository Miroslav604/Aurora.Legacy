# Aurora.Rig — Renderers

Covers `IRigRenderer`, `RigRenderContext`, and the five per-family renderer implementations. See `Specs/Rig/02-Models.md` for payload type definitions and `Specs/Rig/03-Coloring.md` for the color decomposition algorithm.

---

## IRigRenderer

```csharp
internal interface IRigRenderer
{
    FixtureFamily Family { get; }

    FixtureFrame Render(
        FixtureInstance  fixture,
        FixtureProfile   profile,
        FixtureIntent    intent,
        RigRenderContext context);
}
```

Renderer implementations are `internal sealed class` in the `Aurora.Rig.Renderers` namespace. They are dispatched by `RigService` based on `FixtureProfile.Family`. No renderer is exposed in the public API.

**Renderer contract:**
- Must return a valid `FixtureFrame` — never throw (exceptions are caught by `RigService` and produce dark frames).
- Must not mutate any input argument.
- Must not call `DateTimeOffset.UtcNow` — use `context.Now` instead.
- Must clamp all float output channels to [0, 1] before constructing a payload.
- When `!intent.IsActive`: return a dark frame immediately without performing any computation.

---

## Dark Frame

All renderers use a shared dark frame factory:

```csharp
private static FixtureFrame Dark(Guid id) =>
    new() { FixtureId = id, Dimmer = 0f, Strobe = 0f, Payload = null };
```

A dark frame has `Payload = null` and `Dimmer = 0`. This satisfies the dark-frame invariant (see `Specs/Rig/01-Architecture.md`).

**Atmosphere uses the same factory, unchanged.** "Dark" is the wrong word for a fixture that emits no
light, but the mechanism is right: a null payload is what Aurora.Dmx maps to a closed pump. No renderer
needs an atmosphere-specific fail-safe path. What the name hides is that a closed pump is not a silent
machine — the Z-350's fan has no off, so the unit keeps running at its 20% floor. That is hardware, not
a Rig-layer decision, and nothing in this layer can or should express it.

---

## WashRenderer

**File:** `Renderers/WashRenderer.cs`  
**Handles:** `FixtureFamily.Wash`

### Rendering Steps

1. If `!intent.IsActive` → return Dark.
2. Call `ColorMath.DecomposeToRgbla(intent.Color)` → `EmitterColor`.
3. Set `UV = Math.Clamp(intent.UV, 0f, 1f)`. UV is **never** sourced from decomposition.
4. Set `Dimmer = Math.Clamp(intent.Dimmer, 0f, 1f)`.
5. Set `Strobe = Math.Clamp(intent.Strobe, 0f, 1f)`.
6. Return `FixtureFrame` with `WashPayload { R, G, B, Lime, Amber, UV }`.

### Output Invariants

- `WashPayload.UV` is always from `intent.UV`, never from `ColorMath.DecomposeToRgbla`.
- All payload channels `[0, 1]`.
- `WashPayload` is never null when `intent.IsActive = true`.

---

## SpotRenderer

**File:** `Renderers/SpotRenderer.cs`  
**Handles:** `FixtureFamily.Spot`

### Rendering Steps

1. If `!intent.IsActive` → return Dark.
2. Decompose with `ColorMath.DecomposeToRgbl(intent.Color)` (see `Specs/Rig/03-Coloring.md` — Spot Color section):
   `extract = min(R, G) × SubstitutionDepth`; `Lime = extract × (1 − R / (R + G))`; `G' = G − Lime`; `R` and `B` unchanged.
3. Compute `SpotPayload { R, G', B, Lime }`, each clamped to [0, 1].
4. Set `Dimmer = Math.Clamp(intent.Dimmer, 0f, 1f)`.
5. Set `Strobe = 0f`. The 5-channel mode has no strobe channel, and the Spot targets the mirror ball — strobe is suppressed regardless of `intent.Strobe`. Wash fixtures handle strobe.
6. Return `FixtureFrame` with `SpotPayload { R, G, B, Lime }`.

### Lime derivation

Lime comes from the colour's yellow content, `min(R, G)`, not from a hue table: no HSV conversion and no hue or saturation branch, so there is no seam. (An earlier six-branch hue table with a hard rule at `S < 0.15` was replaced; see the history in `Specs/Rig/03-Coloring.md`.) The renderer holds no colour logic of its own — it calls `ColorMath.DecomposeToRgbl`, as the Wash calls `DecomposeToRgbla`.

### Output Invariants

- `Lime = 0` whenever `min(R, G) = 0` — pure red, green, blue, cyan and magenta. White and yellow get the most (`Lime = 0.25` at full drive).
- R and B channels are always the requested `intent.Color.R` / `.B` — never reduced.
- `G + Lime` equals the requested green: recruiting Lime can never brighten the fixture.
- All payload channels `[0, 1]`.
- `Strobe` is always `0f` — Spot does not strobe.
- `SpotPayload` is never null when `intent.IsActive = true`.

---

## SpiderRenderer

**File:** `Renderers/SpiderRenderer.cs`  
**Handles:** `FixtureFamily.Spider`

### Rendering Steps

1. If `!intent.IsActive` → return Dark.
2. **Tilt:** Extract tilt values from `intent.SpiderMotion`:
   - If `intent.SpiderMotion == null` → `TiltA = 0f`, `TiltB = 0f`.
   - Otherwise `TiltA = Math.Clamp(SpiderMotion.TiltA, -1f, 1f)`, `TiltB = Math.Clamp(SpiderMotion.TiltB, -1f, 1f)`.
   - **Tilt inversion assumption:** The Betopper LM80 has per-unit hardware menu settings "Tilt 1 inverse" / "Tilt 2 inverse". Aurora assumes both are **off** (factory default) on both Spider L and Spider R. If inversion is enabled on a deployed unit, that bar's physical direction is reversed relative to the DMX value — Aurora cannot detect or compensate for this in software.
3. **Lens colors:** Resolve per-lens `RgbColor`:
   - If `intent.SegmentColors != null`: use per-lens values (pad with `RgbColor.Black` if count < 8; truncate if count > 8).
   - Otherwise: use `intent.Color` for all 8 lenses.
4. **RGB → RGBW conversion:** For each of the 8 lenses, with plain neutral white extraction (emitters mix; there is no discrete mode):
   ```
   W  = min(R, G, B)
   R' = R − W,  G' = G − W,  B' = B − W
   ```
5. **Hardware calibration:** Apply per-bar multipliers to RGBW:
   - All lenses: R×1.00, G×1.00, B×1.00, W×1.00
   - Neutral, pending physical measurement.
6. **Ergonomic center-emitter attenuation:** Apply attenuation factor to all four RGBW channels:
   - Outer lenses (A1, A4, B1, B4): factor `1.0`
   - Center lenses (A2, A3, B2, B3): factor `0.7`
7. **Clamp** all 32 RGBW values to [0, 1].
8. Set `Dimmer = Math.Clamp(intent.Dimmer, 0f, 1f)`.
9. Set `Strobe = Math.Clamp(intent.Strobe, 0f, 1f)`.
10. Return `FixtureFrame` with `SpiderPayload { TiltA, TiltB, Lenses }`.

Processing order is strict: RGB→RGBW conversion → calibration → attenuation → clamp. No step may be reordered.

### Lens Ordering

Lenses are stored in `SpiderLenses` as named properties A1–A4, B1–B4. The DMX channel mapping is:

| Lens | DMX offset (0-based) |
|---|---|
| A1 | CH5–CH8 (offset 4–7) |
| A2 | CH9–CH12 (offset 8–11) |
| A3 | CH13–CH16 (offset 12–15) |
| A4 | CH17–CH20 (offset 16–19) |
| B1 | CH21–CH24 (offset 20–23) |
| B2 | CH25–CH28 (offset 24–27) |
| B3 | CH29–CH32 (offset 28–31) |
| B4 | CH33–CH36 (offset 32–35) |

Aurora.Dmx reads `SpiderLenses` properties directly and maps to the above channel offsets. The mapping is not done inside `SpiderRenderer`.

### Constants

```csharp
// Hardware calibration — all 1.0 pending physical measurement.
// Separate Bar_A / Bar_B constants will be restored once per-channel output is validated on hardware.
private const float Bar_R = 1.00f, Bar_G = 1.00f, Bar_B = 1.00f, Bar_W = 1.00f;

// Ergonomic attenuation — center emitters point near eye level in Aurora's vertical mounting
private const float OuterLens  = 1.0f;
private const float CenterLens = 0.7f;
```

### Output Invariants

- `SpiderPayload` is never null when `intent.IsActive = true`.
- `TiltA` and `TiltB` are `[−1, 1]`.
- All lens RGBW channels are `[0, 1]` after the full pipeline.
- `SpiderPayload` always has exactly 8 lens values (A1–A4, B1–B4).
- Emitters mix: yellow lights R and G together, cyan G and B, magenta R and B. A single-emitter lens is simply a pure Red, Green, Blue or White request. A colour with a zero channel has W = 0; grey and white have R = G = B = 0 and W alone.
- On every lens `min(R, G, B) = 0` (the neutral part went to White) and `R + W`, `G + W`, `B + W` reproduce the requested colour, before attenuation.
- Center lenses (A2, A3, B2, B3) always output ≤ outer lenses for the same input color (attenuation factor 0.7).
- Attenuation is applied after calibration — calibration values are never adjusted to compensate for attenuation.

---

## LaserRenderer

**File:** `Renderers/LaserRenderer.cs`  
**Handles:** `FixtureFamily.Laser`

### Rendering Steps

1. If `!intent.IsActive` → return Dark.
2. If `intent.Laser == null` → return Dark.
3. **Raw override:** If `intent.Laser.RawChannels != null` and `Count == 34` → copy verbatim into `LaserPayload.Channels`; return active frame.
4. If `intent.Laser.RawChannels != null` and `Count != 34` → return Dark (malformed raw override).
5. **Semantic path:** Translate `LaserIntent` → 34 bytes (see translation table below).
6. Return `FixtureFrame` with `Dimmer = 0f`, `Strobe = 0f`, `Payload = new LaserPayload { Channels = bytes }`.

### Enable Byte Derivation

CH1 controls both the master output gate and Bank A participation. CH18 controls Bank B participation. The two enable bytes must be derived from **both** `BankA.Enabled` and `BankB.Enabled` together — they cannot be written independently.

| BankA.Enabled | BankB.Enabled | bytes[0] (CH1) | bytes[17] (CH18) |
|---|---|---:|---:|
| true  | true  | 128 | 128 |
| true  | false | 128 | 0   |
| false | true  | 255 | 128 |
| false | false | 0   | 0   |

128 is the canonical active value. CH1=255 disables Bank A but allows Bank B. See `07-Laser.md` for the full enable semantics.

### Semantic Translation Table

For each bank, map `LaserProjectionBankIntent` fields to offsets 1–16 relative to the bank's base offset (Bank A: base 0, Bank B: base 17). Offset 0 is the enable byte, derived as described above.

| Offset within bank | Field | Notes |
|---|---|---|
| 0 | enable byte (see above) | derived from both banks combined |
| 1 | `Transform.BoundaryScale` | direct byte |
| 2 | `Pattern.Group` | direct byte; 0–239 = movie bank, 240–255 = geometry bank |
| 3 | `Pattern.Select` | direct byte; frame index within selected bank |
| 4 | `Transform.Zoom` | direct byte |
| 5 | `Transform.Rotation` | direct byte |
| 6 | `Transform.X` | direct byte |
| 7 | `Transform.Y` | direct byte |
| 8 | `Transform.XDistortion` | direct byte |
| 9 | `Transform.YDistortion` | direct byte |
| 10 | `Color.PaletteRemap` | direct byte; 0 = native palette; four 64-value groups — see 07-Laser.md |
| 11 | `Color.ColorAnimation` | direct byte; 0 = native; 8–63 = fixed colors; 64+ = animation |
| 12 | `LineStyle.SampleRendering` | direct byte |
| 13 | `Drawing.HoldDuration` | direct byte |
| 14 | `Drawing.AnimationMode` | direct byte |
| 15 | `Transform.ZoomDepthLimit` | direct byte |
| 16 | `Transform.CyclicGrating` | direct byte |

When a bank is disabled, offsets 1–16 for that bank are written as `0`. Offset 0 (enable bytes) is always written using the combined derivation table above.

### Dimmer Semantics

`FixtureFrame.Dimmer` is always `0f` for a laser — active or dark. The laser has no dimmer channel; all physical output is determined by the 34 payload bytes. Active state is indicated by `Payload != null`. Aurora.Dmx must not write `Dimmer` to a laser's DMX channels.

Aurora.Rig performs no transformation, scaling, or interpretation beyond the semantic-to-byte mapping above.

### Output Invariants

- `LaserPayload.Channels.Count` is always 34 when non-null.
- `LaserPayload` is null (dark) whenever `intent.Laser` is null, or raw channels are provided with wrong count.
- `Dimmer == 0` always (laser has no dimmer channel).
- When `RawChannels` is non-null and valid, semantic fields are ignored — raw bytes are copied verbatim.

---

## AtmosphereRenderer

**File:** `Renderers/AtmosphereRenderer.cs`
**Handles:** `FixtureFamily.Atmosphere`

The simplest renderer in the rig, and deliberately so. It clamps two fractions and returns them. There
is no decomposition, no calibration, no temporal behaviour, and no use of `context` at all.

### Rendering Steps

1. If `!intent.IsActive` → return Dark (pump closed).
2. If `intent.Atmosphere == null` → return Dark (pump closed).
3. Return `FixtureFrame` with `Dimmer = 0f`, `Strobe = 0f`,
   `Payload = new AtmospherePayload { Pump = Clamp01(intent.Atmosphere.Pump), Fan = Clamp01(intent.Atmosphere.Fan) }`.

### What this renderer deliberately does not do

- **No rate limiting or slew.** Renderers hold no state, so there is nothing to rate-limit against.
  A rate limit was designed and dropped: the operator selects from a small set of profiles, so a
  beat-rate pump sweep is not expressible in the first place. Do not reintroduce it here.
- **No ceiling.** `High` is the ceiling, and it is a commissioned profile value, not a clamp.
- **No smoothing between values.** Two consecutive ticks with different pump values produce two
  different payloads. The pump's own mechanical response is the only smoothing, and it is physical.
- **No reading of `Dimmer`, `Color`, `Strobe`, `UV`, `SegmentColors` or `SpiderMotion`.** `Pump` is not
  a dimmer (`Specs/Fixtures/Antari-Z-350-Extraction.md`, §4) and the fixture has no light source.

### Dimmer Semantics

`FixtureFrame.Dimmer` is always `0f` — like a laser, but for the stronger reason that there is nothing
to dim. Active state is indicated by `Payload != null`. Aurora.Dmx must not write `Dimmer` to an
Atmosphere fixture's channels.

### Output Invariants

- `AtmospherePayload.Pump` and `.Fan` are both in [0, 1].
- `Payload` is null whenever `intent.Atmosphere` is null or `IsActive` is false.
- `Dimmer == 0` and `Strobe == 0` always.
- Output is a pure function of `intent.Atmosphere` alone — the same intent always renders identically,
  regardless of `context.Now` or anything rendered on a previous tick.

---

## PixelBarRenderer

Renders `FixtureFamily.PixelBar` — the Betopper LW2418 linear pixel wash (`pixelbar.rgbwauv.50ch`): eight independently controlled pixels, each RGBWA+UV, behind one global master dimmer and strobe. See `Specs/Fixtures/Betopper-LW2418-Extraction.md`.

### Rendering Steps

1. `IsActive == false` → dark frame.
2. `RawChannels` non-null → exactly 50 bytes, else dark; the bytes pass through as `PixelBarPayload.RawChannels` with `Dimmer = 0`, `Strobe = 0`.
3. For each of the 8 pixels: colour = `SegmentColors[i]` (black when the list is shorter; extras truncated), or `Color` when `SegmentColors` is null.
4. `ColorMath.DecomposeToRgbwa(colour)` → R, G, B, White, Amber. White takes half of the colour's neutral content; Amber takes half of its warm content (red/green overlap that blue does not share), split by red dominance. Both are subtractions, so no channel can go negative or brighten. White and any cool colour recruit no Amber.
5. UV per pixel = `SegmentUv[i]` (the fixture-wide `UV` when the list is shorter), else `UV`; clamped to [0, 1].
6. `Dimmer` and `Strobe` are global, clamped to [0, 1], on `FixtureFrame`.

**Continuous mixing.** Like the Spider, the LW2418 mixes its emitters; unlike the Spider, its emitters sit together in one 6-in-1 source and White and Amber are extracted at half depth. The decomposition constants (`WhiteDepth`, `AmberDepth`) are unmeasured estimates, like the Wash's.

### Output Invariants

- `PixelBarPayload.Pixels` always has exactly 8 entries; every value is in [0, 1].
- `Payload` is null whenever `IsActive` is false or a raw override has the wrong length.
- Output is a pure function of the intent.

---

## Adding a New Renderer

When a new fixture family is added to the rig:

1. Add a value to `FixtureFamily`.
2. Define a new `XxxPayload : FixturePayload` in `Models/FixturePayload.cs`.
3. Add a `XxxProfileId` constant to `FixtureProfileStore` and define the profile channels.
4. Create `Renderers/XxxRenderer.cs` — `internal sealed class XxxRenderer : IRigRenderer`.
5. Register the renderer in `RigService.CreateDefault()`.
6. Add fixture instances to `RigDefinition.CreateDefaultRig()` if applicable.
7. Add test coverage in `Aurora.Rig.Tests/RendererTests.cs` and `RigServiceTests.cs`.

No changes to `RigService.Render` orchestration are needed — it dispatches by family automatically.
