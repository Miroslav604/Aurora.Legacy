# Aurora.Dmx — Fixture DMX Mappers

Internal spec. The public contract is in `Specs/06-Dmx.md`.

> The whole `Atmosphere` family below `Aurora.Show` is **implemented**: this mapper (19 tests),
> `FixtureFamily.Atmosphere`, the `Pump`/`Fan` channel roles, `SupportsAtmosphere`,
> `AtmosphereIntent`, `AtmosphereRenderer`, the `atmosphere.fazer.2ch` profile and the `Haze`
> fixture in `CreateDefaultRig()`. Aurora.Show now restates an `AtmosphereIntent` on `Haze` every
> tick from the operator's profile selection, so this mapper receives a real payload on every frame;
> a null payload is the exception (an inactive intent — Blackout) rather than the rule. The
> commissioned pump and fan values are still outstanding. See `Specs/05-Rig.md`, "Atmosphere is a fifth fixture family".

---

## Purpose

Each mapper translates one fixture family's normalized payload into raw DMX channel bytes written into a `DmxUniverse`. Mappers are the boundary between the float world of Aurora.Rig (values in [0..1], typed payloads) and the byte world of DMX (values in [0..255], numeric offsets from start address).

Mappers are stateless, allocation-free, and called at ~44 Hz. They do not decide colors, intensities, or timing — all creative and behavioral decisions are already encoded in the `FixtureFrame` delivered by Aurora.Rig.

**Mappers do not:**
- choose colors or intensities
- normalize or rebalance emitter values
- decide when to strobe
- decide which Spider lenses should be dimmer (that is `SpiderRenderer`'s job)

**Mappers do:**
- translate normalized floats to bytes
- apply hardware-specific channel layouts
- force safety channels (Wash CH9/CH10)
- apply hardware threshold compensation (Spider lens activation)
- apply hardware deadband offsets (Atmosphere pump/fan)
- copy `LaserPayload.Channels` verbatim

---

## IDmxMapper Interface

```csharp
internal interface IDmxMapper
{
    string ProfileId { get; }
    void Map(FixtureInstance fixture, FixtureFrame frame, DmxUniverse universe);
}
```

- `ProfileId` identifies which fixture profile this mapper handles. Must match the corresponding `FixtureProfile.ProfileId` in `IFixtureProfileStore`.
- `Map` writes channel bytes into `universe`. Payload extraction is done inside `Map` — the caller does not cast.
- If `frame.Payload` is null or the wrong type, the mapper writes safe "off" values rather than throwing. Black/off is always a safe fallback.

The interface is non-generic by design. `DmxMapperLibrary` holds mapper references by `ProfileId`. `DmxRenderer` uses `DmxMapperLibrary` to resolve the correct mapper. The mapper owns the type knowledge internally.

---

## DmxMapperLibrary

Static lookup table populated once at startup. One mapper per `ProfileId`. No reflection, no attribute discovery, no plugin loading.

```csharp
internal sealed class DmxMapperLibrary
{
    private readonly Dictionary<string, IDmxMapper> _mappers;

    public DmxMapperLibrary(IReadOnlyList<IDmxMapper> mappers)
    {
        _mappers = new Dictionary<string, IDmxMapper>(mappers.Count, StringComparer.Ordinal);
        foreach (var m in mappers)
            _mappers[m.ProfileId] = m;
    }

    // Returns null for unknown profiles. Caller leaves unknown fixtures dark.
    public IDmxMapper? TryGet(string profileId)
        => _mappers.TryGetValue(profileId, out var m) ? m : null;
}
```

### Registration at Startup

```csharp
var mapperLibrary = new DmxMapperLibrary([
    new WashDmxMapper(),
    new SpotDmxMapper(),
    new SpiderDmxMapper(),
    new LaserDmxMapper(),
    new AtmosphereDmxMapper(),
    new PixelBarDmxMapper(),
]);
```

All mappers are registered explicitly. Adding a family requires one line here and nothing else in the routing model — the Atmosphere family is the first test of that claim, and it holds: routing is by `ProfileId` and knows nothing about optics.

---

## Mapper Design Rules

1. **ProfileId check.** `Map` verifies `fixture.ProfileId == ProfileId` before writing anything. Mismatch → no write. Defensive guard for isolated unit tests and any misuse outside the normal dispatch path.
2. **Payload null safety.** If the typed payload is absent or wrong type, write safe "off" values rather than throwing.
3. **No allocations.** Mappers use only value-type operations and constants. No heap allocations, no LINQ, no boxing.
4. **Prefer direct `Span<byte>` writes on the hot path.** Compute `base = fixture.StartAddress - 1` once, then write `channels[base + offset]`. `SetChannel` is appropriate only for safety-channel forcing where clarity matters over throughput.
5. **Start address relative.** All writes use `fixture.StartAddress - 1 + offset` as the 0-based span index.
6. **Safety channels forced.** Channels that drive fixture macros or internal programs are written as 0 unconditionally.
7. **Write-bound invariant.** A mapper must only write within the fixture's assigned DMX range: 0-based indices `[fixture.StartAddress - 1, fixture.StartAddress - 1 + profile.ChannelCount - 1]`. Writing outside this range corrupts neighboring fixture channels in the shared `DmxUniverse`. Aurora.Dmx assumes the `RigDefinition` has been validated by `RigValidator` before the session starts — address overlap and out-of-range start addresses are ruled out at authoring time, not checked on the hot path.

### Float-to-Byte Conversion

All normalized float values converted via:
```
byte = (byte)Math.Round(Math.Clamp(v, 0f, 1f) * 255f)
```
No truncation — round-half-to-even prevents systematic bias at mid-range values.

**This formula does not apply to the Atmosphere channels.** Both Z-350 channels have a 000–004
hardware deadband, so `0.01f × 255 = 3` would land inside it and produce nothing. `AtmosphereDmxMapper`
uses an explicit piecewise map instead — see below. It is the only mapper in the rig whose byte
conversion is not the shared formula, and the reason is hardware, not preference.

---

## `WashDmxMapper`

**Profile:** `"wash.limeamber"`  
**Target hardware:** Betopper LPC1218 12×18W RGBLAW 6-in-1 LED PAR  
**DMX mode:** 10-channel (A001)  
**Payload type:** `WashPayload`

### Channel Layout

| Offset | DMX CH | Role | Source |
|---|---|---|---|
| 0 | CH1 | Master dimmer | `frame.Dimmer` [0..1] → 0–255 |
| 1 | CH2 | Red | `payload.R` [0..1] → 0–255 |
| 2 | CH3 | Green | `payload.G` [0..1] → 0–255 |
| 3 | CH4 | Blue | `payload.B` [0..1] → 0–255 |
| 4 | CH5 | Lime | `payload.Lime` [0..1] → 0–255 |
| 5 | CH6 | Amber | `payload.Amber` [0..1] → 0–255 |
| 6 | CH7 | UV (Purple emitter) | `payload.UV` [0..1] → 0–255 |
| 7 | CH8 | Strobe | `frame.Strobe` [0..1] → 0–255 |
| 8 | CH9 | **Forced to 0** | Function/Macro — see note |
| 9 | CH10 | **Forced to 0** | Function Speed — see note |

### CH9/CH10 — Why Forced to 0

CH9 must be held at 0 to keep the fixture in OPEN DMX mode (direct control). Values ≥ 20 activate the fixture's internal program, which bypasses direct channel control:

| CH9 range | Mode activated |
|---|---|
| 000–019 | OPEN DMX — direct control (required by Aurora) |
| 020–035 | Color temperature output |
| 036–149 | Built-in color selection program |
| 150–200 | Jump program |
| 201–249 | Pulse-change program |
| 250–255 | Music mode 2 |

CH10 is context-dependent on CH9. With CH9 = 0 it has no effect; it is also forced to 0.

### RawChannels override

When the payload carries `RawChannels` of exactly 10 bytes, all 10 are copied verbatim, including the master dimmer (CH1), strobe (CH8) and CH9/CH10. `frame.Dimmer` and `frame.Strobe` are ignored and CH9/CH10 are **not** forced to 0: the point of this path is direct per-channel commissioning access (Rig page Channels editor). The forced-zero rule above applies to every semantic payload. `WashRenderer` turns a wrong-length raw array into a dark fixture, so it never reaches the mapper.

### CH7 — UV Channel

The hardware manual labels this "P dimming" (Purple). The emitter is a deep-violet/purple LED that functions as UV in the Aurora model. Lime + Amber + UV combinations can produce near-white or warm-white without R+G+B mixing.

---

## `SpotDmxMapper`

**Profile:** `"spot.rgbl.5ch"`  
**Target hardware:** ADJ Saber Spot RGBL (1×20W RGBL LED, 5.7° beam)  
**DMX mode:** 5-channel RGBL  
**Payload type:** `SpotPayload`

### Channel Layout

| Offset | DMX CH | Role | Source |
|---|---|---|---|
| 0 | CH1 | Red | `payload.R` [0..1] → 0–255 |
| 1 | CH2 | Green | `payload.G` [0..1] → 0–255 |
| 2 | CH3 | Blue | `payload.B` [0..1] → 0–255 |
| 3 | CH4 | Lime | `payload.Lime` [0..1] → 0–255 |
| 4 | CH5 | Master dimmer | `frame.Dimmer` [0..1] → 0–255 |

Note: Master dimmer is **CH5** (last channel), not CH1 — this is the physical 5-channel RGBL layout for this fixture.

### RawChannels override

A 5-byte `RawChannels` is copied verbatim, including CH5 (master); `frame.Dimmer` is ignored.

### No Strobe Channel

The 5-channel mode has no strobe slot. `SpotRenderer` populates `FixtureFrame.Strobe`, but `SpotDmxMapper` does not write it — there is no channel for it in 5-channel mode. If strobe is ever required, the fixture must be re-patched to a 6-channel+ mode and the profile and mapper updated.

No safety channels needed — 5-channel mode has no macro, program, or CCT channels.

---

## `SpiderDmxMapper`

**Profile:** `"spider.rgbw.36ch"`  
**Target hardware:** Betopper LM80 8×8W RGBW LED moving bar  
**DMX mode:** 36-channel  
**Payload type:** `SpiderPayload`

### Channel Layout

| Offset | DMX CH | Role | Source |
|---|---|---|---|
| 0 | CH1 | Tilt A (bar tilt) | `payload.TiltA` [-1..1] → tilt encoding |
| 1 | CH2 | Tilt B (bar tilt) | `payload.TiltB` [-1..1] → tilt encoding |
| 2 | CH3 | Master dimmer | `frame.Dimmer` [0..1] → 0–255 |
| 3 | CH4 | Strobe | `frame.Strobe` [0..1] → strobe encoding |
| 4–7 | CH5–8 | Lens A1 R/G/B/W | `payload.Lenses.A1` |
| 8–11 | CH9–12 | Lens A2 R/G/B/W | `payload.Lenses.A2` |
| 12–15 | CH13–16 | Lens A3 R/G/B/W | `payload.Lenses.A3` |
| 16–19 | CH17–20 | Lens A4 R/G/B/W | `payload.Lenses.A4` |
| 20–23 | CH21–24 | Lens B1 R/G/B/W | `payload.Lenses.B1` |
| 24–27 | CH25–28 | Lens B2 R/G/B/W | `payload.Lenses.B2` |
| 28–31 | CH29–32 | Lens B3 R/G/B/W | `payload.Lenses.B3` |
| 32–35 | CH33–36 | Lens B4 R/G/B/W | `payload.Lenses.B4` |

Lens values are `SpiderLensValue { R, G, B, White }`. `SpiderLenses` uses named properties `A1`–`A4`, `B1`–`B4` — not an indexer.

### Tilt Encoding

Tilt values are in [-1..1]. Conversion:

```
normalized = (tilt + 1.0f) * 0.5f   // maps [-1..1] → [0..1]
byte = (byte)Math.Round(normalized * 255f)
```

At `tilt = 0.0`, DMX byte = 128 (midpoint). The full 0–255 range maps to the fixture's physical tilt span (hardware: 60° at DMX 0 to 150° at DMX 255, per manual).

**Tilt inversion assumption:** Aurora assumes the Betopper LM80 hardware menu settings "Tilt 1 inverse" / "Tilt 2 inverse" are **off** (factory default) on both Spider L and Spider R. If either setting is enabled on a deployed unit, the physical tilt direction for that bar is reversed relative to the DMX value. There is no DMX-level compensation for this — the fix is to disable the hardware menu setting.

### Strobe Encoding (CH4)

`frame.Strobe = 0` → byte 0 (open, no strobe). `frame.Strobe > 0` → linear mapping into 8–131 range:

```csharp
if (strobe == 0f) return 0;
return (byte)(8 + (int)(Math.Clamp(strobe, 0f, 1f) * 123f + 0.5f));
```

Full CH4 value table per manual:

| CH4 value | Behaviour |
|---|---|
| 000–007 | Open (no strobe) |
| 008–131 | Strobe, slow → fast |
| 132–139 | Open |
| 140–181 | Slow open, fast close |
| 182–189 | Open |
| 190–231 | Fast open, slow close |
| 232–239 | Open |
| 240–247 | Strobe |
| 248–255 | Open |

Aurora uses the 0–131 range only. Pulse effect ranges (140–231) are not exposed.

### RawChannels override

A 36-byte `RawChannels` is copied verbatim, including tilt, master and strobe. `EncodeTilt`, `EncodeStrobe` and `ToActivationByte` do not run, so a raw lens byte reaches the wire exactly as entered, with no activation lift.

### Lens Activation Threshold Compensation

The Betopper LM80 has a hardware activation threshold: a lens produces no visible output unless:

```
masterByte × colorByte ≥ 256
```

When a color channel is non-zero but the product falls below the threshold, the mapper lifts the color byte to `ceil(256 / masterByte)`. This ensures visible output at low intensities.

```csharp
if (value <= 0f || masterByte == 0) return 0;
int colorByte = ToByte(value);
if (masterByte * colorByte >= 256) return (byte)colorByte;
return (byte)Math.Min(Math.Ceiling(256.0 / masterByte), 255);   // capped at 255
```

Any strictly positive `value` reaches the lift, including one so small that its colour byte would round to 0 (`masterByte × 0 < 256`), so such a lens is lit at the floor rather than dark. A `value <= 0` or a zero master writes 0.

A null payload parks both tilts at 128, writes master and strobe, and zeroes every lens.

This is **hardware compensation**, not artistic intent:
- Does not change hue, saturation, or relative emitter balance.
- Does not boost brightness — only ensures the fixture responds at all at low intensities.
- Distinct from `SpiderRenderer` calibration (Aurora.Rig): `SpiderRenderer` applies perceptual per-bar brightness corrections and ergonomic center-lens attenuation before the payload reaches Aurora.Dmx. Threshold compensation here is a lower-level concern operating on raw bytes after all Rig-level rendering is complete.

---

## `LaserDmxMapper`

**Profile:** `"laser.34ch"`  
**Target hardware:** Ehaho L2600 RGB animation laser, 34-channel DMX mode  
**Payload type:** `LaserPayload`

`LaserDmxMapper` copies `LaserPayload.Channels` directly into the fixture's 34-channel DMX range. No interpretation, no transformation, no safety forcing.

`LaserRenderer` in Aurora.Rig is responsible for translating `LaserIntent` (semantic dual-bank content) into all 34 bytes. By the time `LaserDmxMapper` runs, the bytes are already fully computed and correct. The mapper is a verbatim copy.

`FixtureFrame.Dimmer` is ignored — the laser has no semantic master dimmer channel in Aurora. Physical output (brightness, blanking, color, pattern, enable) is fully determined by the 34 bytes in `LaserPayload.Channels`.

### Map Logic

```csharp
if (payload is null || payload.Channels.Count != 34)
{
    // leave all 34 channels as 0 (universe was cleared before mappers ran)
    return;
}

int @base = fixture.StartAddress - 1;
for (int i = 0; i < 34; i++)
    universe.Channels[@base + i] = payload.Channels[i];
```

No channel is overridden. No value is interpreted. What the payload contains is exactly what reaches the hardware.

---

## `AtmosphereDmxMapper`

**Profile:** `"atmosphere.fazer.2ch"`
**Target hardware:** Antari Z-350 Fazer, 2-channel DMX mode (its only mode)
**Payload type:** `AtmospherePayload`

Two channels, and the only non-linear byte conversion in Aurora. Full hardware derivation is in
`Specs/Fixtures/Antari-Z-350-Extraction.md`, §1 — that document is authoritative if this one disagrees.

### Channel Layout

| Offset | CH | Role | Source |
|---:|---:|---|---|
| 0 | 1 | Pump / faze output | `AtmospherePayload.Pump` |
| 1 | 2 | Fan / dispersal | `AtmospherePayload.Fan` |

Pump is CH1, fan is CH2. Earlier Aurora drafts had these reversed; they were corrected on 2026-09-26.

### Deadband Mapping

Both channels ignore 000–004, so `005` is the first live value — and it does not mean "just above
zero": on CH1 it means 1% output, on CH2 it means 21% fan. The two channels therefore need different
maps, and neither is a scale.

```csharp
const byte FirstLiveValue = 5;   // 000–004 is a hardware deadband on both channels

// CH1 — pump. Has a real off.
static byte MapPump(float v)
{
    v = Math.Clamp(v, 0f, 1f);
    if (v <= 0f) return 0;                                  // pump closed
    int raw = FirstLiveValue + (int)MathF.Round((v * 100f - 1f) * 250f / 99f);
    return (byte)Math.Clamp(raw, FirstLiveValue, 255);      // 1%..100% → 5..255
}

// CH2 — fan. Has no off; 0 and 0.20 are the same physical state.
static byte MapFan(float v)
{
    v = Math.Clamp(v, 0f, 1f);
    if (v <= 0.20f) return 0;                               // hardware floor, fan at 20%
    int raw = FirstLiveValue + (int)MathF.Round((v * 100f - 21f) * 250f / 79f);
    return (byte)Math.Clamp(raw, FirstLiveValue, 255);      // 21%..100% → 5..255
}
```

**The clamp to `FirstLiveValue` is not redundant, and an earlier draft of this spec was wrong to
omit it.** Targets between 0 and 1% pump, or between 20% and 21% fan, make the offset expression
*negative*: `MapPump(0.005f)` evaluates to `5 + round(-1.26) = 4` and `MapFan(0.205f)` to
`5 + round(-1.58) = 3`. Both land inside the deadband the whole function exists to avoid, so the
fixture silently does nothing while Aurora reports a running pump — the one failure mode worse than
either extreme. Any non-zero target must therefore command at least `5`. Implemented in
`AtmosphereDmxMapper` and guarded by `PumpNeverLandsInDeadband` / `FanNeverLandsInDeadband`, both of
which fail against the unclamped form.

**The fan's floor is not a clamp Aurora chose.** `MapFan(0f)` and `MapFan(0.20f)` both emit `0` because
the hardware cannot go below 20%. Aurora must not pretend otherwise anywhere — operator-facing displays
of fan level start at 20%, not 0%.

Resolution is roughly 2.5 DMX units per 1% of pump output. This room's useful window is expected around
CH1 = 5–30 (`Specs/05-Rig.md`), which is about 25 discrete steps — enough to commission against, and the
reason the level is authored in percent rather than bytes.

### Map Logic

```csharp
if (payload is null)
{
    // leave both channels 0 (universe was cleared before mappers ran)
    // → pump closed. The fan stays at its 20% hardware floor; nothing can change that.
    return;
}

int @base = fixture.StartAddress - 1;          // 509 for StartAddress 510
universe.Channels[@base + 0] = MapPump(payload.Pump);
universe.Channels[@base + 1] = MapFan(payload.Fan);
```

`FixtureFrame.Dimmer` and `.Strobe` are ignored — the fixture has neither channel. `Dimmer` must never
be routed to CH1: the pump drives fluid against a heat exchanger and is not a dimmer
(`Specs/Fixtures/Antari-Z-350-Extraction.md`, §4).

### No safety channel to force

Unlike the Wash (CH9/CH10 macro gate) and the Laser (CH1/CH18 bank enables), the Z-350 has no
function-selection channel, no macro ranges, and no internal programs — so there is nothing to hold at
a fixed value to keep it under direct control. Both channels are always safe to write.

**A cleared universe is a safe state for this fixture, which is worth stating because it does not look
like one.** `DmxRenderer` clears the universe each render and the transport always sends all 512 bytes,
so an unpatched or mis-addressed unit in DMX mode sits at CH1 = 0, CH2 = 0 — pump off, fan audibly
running at 20%. Correct behaviour; misleading symptom.

**A high start address costs nothing and must stay that way.** `Haze` at 510 writes indices 509–510 of
a universe whose length is a hard `const 512`, transmitted in full at ~44 Hz regardless of the highest
channel in use (`Specs/Dmx/02-Universe.md`, `03-Transport.md`). Any future optimisation that shortened
the transmitted frame to the highest active channel would silence this fixture. That makes "always send
512" load-bearing rather than merely simple.

**"Always send, every frame" is load-bearing for a second and separate reason.** Antari's datasheet
states that the Z-350 powers up and heats when DMX arrives, and that when the signal goes off it
self-cleans and sleeps (`Specs/Fixtures/Antari-Z-350-Extraction.md`, §2). So an idle-suppression
optimisation — skipping transmission while no channel has changed — would be worse than a silenced
fixture: the machine would read the gap as a shutdown request, clean itself, sleep, and then need
minutes of reheat when frames resumed. Both prohibitions point the same way, but they forbid different
optimisations, and neither implies the other.

---

## `PixelBarDmxMapper`

Profile `pixelbar.rgbwauv.50ch` — Betopper LW2418, 50-channel mode.

### Channel Layout

| Offset | Channel | Function |
|---:|---|---|
| 0 | CH1 | Master dimmer — `FixtureFrame.Dimmer` |
| 1 | CH2 | Strobe — `FixtureFrame.Strobe`: 0 = off, any value above 0 maps into 5–255 (slow→fast) |
| 2 + 6p … 7 + 6p | CH3–CH50 | Pixel *p* (0–7, left to right): R, G, B, White, Amber, UV |

Red of 1-based pixel *p* is CH `3 + 6(p − 1)`.

### Strobe Encoding

The manual documents CH2 as 005–255 and says nothing about 000–004. The mapper writes 0 for "no strobe" and `5 + round(strobe × 250)` otherwise, so a running strobe can never land in the undocumented gap. Whether 0 is a true strobe-off is a commissioning check.

### No Activation-Threshold Compensation

The LM80 needs `ToActivationByte`; the LW2418 manual documents no PWM threshold, so colour bytes are written as they are. Revisit if commissioning shows low-level flicker.

### Map Logic

- `RawChannels` of exactly 50 bytes → copied verbatim (master and strobe included; `frame.Dimmer`/`Strobe` ignored). A wrong-length array falls through to the semantic path in the mapper (Aurora.Rig never emits one).
- Otherwise a `PixelBarPayload` writes CH1–CH50 as above; a null payload writes master and strobe and zeroes every pixel; any other payload type writes nothing.

---

## Channel Policy Summary

| Mapper | Forced channels | Hardware compensation | Passthrough |
|---|---|---|---|
| Wash | CH9=0 (macro gate), CH10=0 (speed) on every semantic payload; not on `RawChannels` | None | All other channels; `RawChannels` verbatim |
| Spot | None | None | All 5 channels; `RawChannels` verbatim |
| Spider | None | Lens activation threshold lift (`masterByte × colorByte ≥ 256`), skipped for `RawChannels` | All other channels; `RawChannels` verbatim |
| Laser | None | None | All 34 channels verbatim |
| Atmosphere | None (no macro channel exists) | 000–004 deadband offset on both channels; fan floor at 20% | Neither — both channels are remapped |
| PixelBar | None | None (the LW2418 documents no activation threshold) | Raw 50 bytes verbatim; strobe 0 → 0, else 5–255 |

The rule: Aurora.Dmx applies hardware-level byte corrections only. Artistic, perceptual, and behavioral corrections are upstream in Aurora.Rig.
