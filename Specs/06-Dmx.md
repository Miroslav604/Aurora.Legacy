# Aurora — DMX

## Purpose

Aurora.Dmx owns DMX byte translation and hardware transmission. It is the final stage of the data pipeline.

It consumes the latest published `RigFrame`, maps each fixture payload to raw DMX channel bytes, and transmits continuously to the ENTTEC USB Pro hardware at ~44 Hz.

Aurora.Dmx:
- maps `RigFrame` fixture payloads to raw DMX channel bytes,
- applies hardware safety channel forcing (Wash CH9/CH10),
- applies hardware threshold compensation (Spider lens activation),
- applies hardware byte-range corrections (Atmosphere deadband, Spider and Pixel Bar strobe floors),
- passes `RawChannels` commissioning overrides through verbatim (see "Raw-channel passthrough"),
- manages the ENTTEC USB Pro transport over FTDI D2XX,
- runs the sender loop at ~44 Hz with drift-corrected timing,
- retries the hardware connection once per second (Preview before the first connection, Faulted after it), releasing the native handle when a send fails,
- and sends an all-zero frame on shutdown.

Aurora.Dmx does not:
- make artistic or lighting decisions,
- generate looks, colors, or transitions,
- analyze audio,
- know Party Phases or Vibes,
- interpret fixture semantics beyond byte mapping,
- route between output modes (that is Aurora.UI's responsibility).

Aurora.Dmx runs independently from the UI thread on a dedicated background loop.

---

## Runtime Position

Aurora.Dmx is the final stage of the data pipeline.

```text
RigFrame  (published by App Host via Volatile.Write at ~30 Hz)
    │
    ▼
DmxRenderer
    │  clears universe; dispatches each fixture through DmxMapperLibrary
    ├──→ WashDmxMapper   → DmxUniverse bytes
    ├──→ SpotDmxMapper   → DmxUniverse bytes
    ├──→ SpiderDmxMapper → DmxUniverse bytes
    ├──→ LaserDmxMapper  → DmxUniverse bytes
    ├──→ AtmosphereDmxMapper → DmxUniverse bytes
    └──→ PixelBarDmxMapper   → DmxUniverse bytes
    │
    ▼
DmxUniverse  (512-byte render target)
    │
    ▼
IDmxTransport  (EnttecUsbProTransport / FakeDmxTransport in tests)
    │
    ▼
ENTTEC USB Pro → DMX512 → fixtures at ~44 Hz
```

The sender loop runs at ~44 Hz — faster than the ~30 Hz show rate. When no new `RigFrame` has been published, the loop re-renders and retransmits the same universe. This is intentional: DMX protocol requires continuous output to prevent fixtures from entering hold or blackout state.

`Aurora.Dmx` has no dependency on `Aurora.Show`, `Aurora.Audio`, or `Aurora.UI`. Its only upstream dependency is `Aurora.Rig` contracts: `RigDefinition`, `FixtureInstance`, `RigFrame`, `FixtureFrame`, `FixturePayload`, and concrete payloads.

---

## DmxUniverse

`DmxUniverse` is a 512-byte mutable buffer representing one DMX512 universe. It is owned exclusively by the DMX sender loop and never shared outside Aurora.Dmx.

Channel addressing is 1-based externally (DMX convention), 0-based internally in the buffer. Aurora supports one universe only. All fixtures are on Universe 1.

Full API and physical layer notes: `Specs/Dmx/02-Universe.md`.

---

## Mapping Model

Each fixture family has a dedicated mapper that converts a `FixtureFrame` into DMX channel bytes. Mappers are resolved by `ProfileId` via `DmxMapperLibrary`. Each mapper reads `fixture.StartAddress` from `RigDefinition` to determine which universe slots to write.

**Mapping rules:**
- `universe.Clear()` is called before any mapper runs — no stale bytes from a previous tick.
- `Payload == null` → write safe off-values (dimmer only; colors zeroed); never leave stale bytes.
- All float values converted: `byte = round(clamp(v, 0, 1) × 255)` (round-half-to-even, `MathF.Round`). The exceptions are the encodings with a hardware-defined range: Spider tilt and strobe, Pixel Bar strobe, and both Atmosphere channels.
- No GC allocations on the mapping hot path.

### Wash Mapper

10-channel Betopper LPC1218 (profile `"wash.limeamber"`):

| Offset | DMX CH | Source |
|---|---|---|
| 0 | CH1 Master Dimmer | `frame.Dimmer` |
| 1 | CH2 Red | `payload.R` |
| 2 | CH3 Green | `payload.G` |
| 3 | CH4 Blue | `payload.B` |
| 4 | CH5 Lime | `payload.Lime` |
| 5 | CH6 Amber | `payload.Amber` |
| 6 | CH7 UV (Purple emitter) | `payload.UV` |
| 7 | CH8 Strobe | `frame.Strobe` |
| 8 | CH9 **Forced to 0** | Function/Macro — values ≥ 20 activate internal program |
| 9 | CH10 **Forced to 0** | Function Speed — context-dependent on CH9 |

CH9 and CH10 are forced to 0 on the semantic path (a populated `WashPayload` or a null payload). Values ≥ 20 on CH9 activate the fixture's internal program mode, which bypasses direct DMX control. The one exception is the `RawChannels` commissioning override, which copies all 10 bytes verbatim, CH9/CH10 included (see "Raw-channel passthrough").

### Spot Mapper

5-channel ADJ Saber Spot RGBL (profile `"spot.rgbl.5ch"`):

| Offset | DMX CH | Source |
|---|---|---|
| 0 | CH1 Red | `payload.R` |
| 1 | CH2 Green | `payload.G` |
| 2 | CH3 Blue | `payload.B` |
| 3 | CH4 Lime | `payload.Lime` |
| 4 | CH5 Master Dimmer | `frame.Dimmer` |

Master dimmer is CH5 (last), not CH1 — this is the physical 5-channel RGBL layout. No strobe channel exists in 5-channel mode. No safety channels required.

### Spider Mapper

36-channel Betopper LM80 (profile `"spider.rgbw.36ch"`):

| Offset | DMX CH | Source |
|---|---|---|
| 0 | CH1 Tilt A | `payload.TiltA` [-1..1] → tilt encoding |
| 1 | CH2 Tilt B | `payload.TiltB` [-1..1] → tilt encoding |
| 2 | CH3 Master Dimmer | `frame.Dimmer` |
| 3 | CH4 Strobe | `frame.Strobe` → strobe encoding |
| 4–7 | CH5–8 Lens A1 RGBW | `payload.Lenses.A1` |
| 8–11 | CH9–12 Lens A2 RGBW | `payload.Lenses.A2` |
| 12–15 | CH13–16 Lens A3 RGBW | `payload.Lenses.A3` |
| 16–19 | CH17–20 Lens A4 RGBW | `payload.Lenses.A4` |
| 20–23 | CH21–24 Lens B1 RGBW | `payload.Lenses.B1` |
| 24–27 | CH25–28 Lens B2 RGBW | `payload.Lenses.B2` |
| 28–31 | CH29–32 Lens B3 RGBW | `payload.Lenses.B3` |
| 32–35 | CH33–36 Lens B4 RGBW | `payload.Lenses.B4` |

**Tilt encoding:** `[-1..1]` → `round((tilt + 1) × 0.5 × 255)`. Midpoint 0.0 → byte 128.

**Strobe encoding:** 0 → byte 0 (no strobe). Non-zero → `8 + round(clamp(strobe) × 123)` (range 8–131).

**Lens activation threshold compensation:** The LM80 produces no visible output unless `masterByte × colorByte ≥ 256`. When a lens has a non-zero color channel and the product would fall below the threshold, the color byte is lifted to `ceil(256 / masterByte)` (capped at 255). Any strictly positive lens value takes this path, even one that would round to a color byte of 0. A zero value, or a zero master, writes 0. This is hardware compensation, not artistic intent — it does not alter hue or emitter balance.

### Laser Mapper

34-channel verbatim passthrough (profile `"laser.34ch"`):

`LaserRenderer` in Aurora.Rig translates `LaserIntent` (semantic dual-bank content + transform) into all 34 channel bytes. `LaserDmxMapper` copies `LaserPayload.Channels` directly into the fixture's 34 DMX channels — no interpretation, no transformation, no safety forcing.

`FixtureFrame.Dimmer` is ignored — laser output (brightness, blanking, color, pattern, enable) is fully encoded in the 34 bytes.

`Payload == null` or wrong byte count → all 34 channels remain 0.

### Atmosphere Mapper

Two channels with a hardware deadband (profile `"atmosphere.fazer.2ch"`). Aurora.Show's `EffectsEngine`
restates the operator's selected `AtmosphereProfile` as an `AtmosphereIntent` every tick (`Specs/03-Show.md`,
"Atmosphere"), so in normal running this mapper receives a populated payload on every frame. A null
payload is the exception rather than the rule - the four ways it happens are listed in the fail-safe
paragraph below.

CH1 is the pump, CH2 the fan. Both hardware channels ignore values 000–004, so this is the one mapper in
Aurora that does not use the shared `round(v × 255)` conversion: it writes an explicit off case plus an
offset span. On CH1, `005` means 1% output; on CH2, `005` means 21% fan — **the fan has no off**, so
CH2 = 0 leaves it running at its 20% floor.

`FixtureFrame.Dimmer` and `.Strobe` are ignored — the fixture has neither channel, and the pump is not a
dimmer.

`Payload == null` → both channels remain 0, which closes the pump. That is the correct fail-safe for
this family, and it is what Blackout, an inactive intent, a missing profile and a renderer exception all
resolve to.

### Pixel Bar Mapper

50-channel Betopper LW2418 (profile `"pixelbar.rgbwauv.50ch"`):

| Offset | DMX CH | Source |
|---|---|---|
| 0 | CH1 Master Dimmer | `frame.Dimmer` |
| 1 | CH2 Strobe | `frame.Strobe`: 0 → 0; any value above 0 → `5 + round(min(strobe,1) × 250)` (5–255) |
| 2 + 6p … 7 + 6p | CH3–CH50 | Pixel p (0–7, left to right): R, G, B, White, Amber, UV |

The manual documents CH2 as 005–255 and is silent on 000–004, so a running strobe is never allowed to land below 5. No activation-threshold compensation: the LW2418 manual documents none, so colour bytes are written as they are. A null payload writes master and strobe and zeroes every pixel; a payload of any other type writes nothing.

### Raw-channel passthrough

Wash, Spot, Spider and Pixel Bar payloads may carry `RawChannels` (exactly 10, 5, 36 and 50 bytes). When present with the right count the mapper copies the bytes verbatim into the fixture's range and nothing else runs: `frame.Dimmer` and `frame.Strobe` are ignored (the dimmer and strobe are whatever the raw bytes say), the Wash does **not** force CH9/CH10, and the Spider does **not** apply activation-threshold compensation. This is the commissioning path (Rig page Channels editor); a semantic payload is never affected. Aurora.Rig sends a wrong-length raw array as a dark fixture rather than passing it on. The Laser has no separate raw path: `LaserRenderer` already puts all 34 bytes in `LaserPayload.Channels`.

### Full-universe transmission

All 512 channels are transmitted on every frame at ~44 Hz, whatever the highest channel in use. This is load-bearing: `Haze` (Atmosphere) is patched at 510–511, far above the highest light-emitting fixture (283), and the fazer also treats a loss of signal as a shutdown request. Do not introduce a "highest used channel" or "send on change" optimisation. See `Specs/Dmx/02-Universe.md` and `Specs/Dmx/05-Mappers.md`.

Full mapper details and encoding tables: `Specs/Dmx/05-Mappers.md`.

---

## Transport

Aurora.Dmx targets the ENTTEC USB Pro over FTDI D2XX. The transport is internal to Aurora.Dmx; `IDmxService` does not expose transport details.

**Packet format:**

```text
[0x7E] [0x06] [0x01] [0x02] [0x00] [512 DMX bytes] [0xE7]
```

Total: 518 bytes per send. The TX buffer is pre-pinned — no per-send allocation.

**Preview mode:** When `FTD2XX.dll` is absent or the ENTTEC device is not found, Aurora.Dmx continues rendering in preview mode. Frames are rendered but not transmitted. This is the normal state on a development machine without hardware.

**Reconnect:** Open attempts are made at most once per second (the first is immediate). Before any successful connection the state stays `Preview`. After one, any failure — a failed send, `DeviceNotFound` or `OpenFailed` on a retry — leaves the state `Faulted` until a retry succeeds; `Connecting` is reported only for the retry attempt itself. A missing `FTD2XX.dll` is terminal for the session and never retried. A failed send closes the native handle before the next attempt.

Full transport spec: `Specs/Dmx/03-Transport.md`.

---

## Shutdown Safety

On shutdown, Aurora.Dmx:
1. Clears the universe to all zeros using the persistent `DmxUniverse` buffer.
2. Sends the all-zero frame to hardware if the transport is open.
3. Closes the transport.

This prevents fixtures from remaining in DMX last-frame hold after Aurora exits. Shutdown safety belongs to Aurora.Dmx — not Aurora.Show or Aurora.Rig.

---

## IDmxService

`IDmxService` is the only public surface of Aurora.Dmx. Aurora.UI interacts with DMX exclusively through this interface.

```csharp
public interface IDmxService : IAsyncDisposable
{
    DmxServiceState State { get; }
    // Operator-facing lifecycle and hardware connection state.
    // Read via Volatile.Read semantics — no lock required.

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);

    void CopyUniverseSnapshot(Span<byte> destination512);
    // Diagnostics/commissioning read-back only (Rig page DMX read-out). Copies the last fully
    // rendered 512 bytes; destination must be exactly 512 bytes. Not a control path.
}
```

`DmxService.Create(rig, getFrame, info, error)` is the production entry point: it builds the six-mapper library, the ENTTEC transport, the renderer and the worker. The `DmxService` constructor itself is `internal`.

```csharp
public enum DmxServiceState
{
    Stopped    = 0,  // Loop not running. No frames produced.
    Starting   = 1,  // StartAsync called; loop task launching.
    Preview    = 2,  // Loop running; no successful hardware connection this session. Normal for dev machine — not an error.
    Connecting = 3,  // The TryOpen() retry attempt itself. Only reached after at least one prior successful connection.
    Connected  = 4,  // Transport open; frames reaching hardware.
    Faulted    = 5,  // Hardware was previously connected; subsequent failure; held until a retry succeeds (retries every 1 second).
    Stopping   = 6,  // StopAsync called; shutdown safety frame in progress.
}
```

`Preview` and `Connected` are both healthy operating states. `Faulted` means hardware was previously connected and is now unavailable — Aurora.Dmx keeps retrying once per second via `Connecting` and stays `Faulted` until one succeeds.

All other Aurora.Dmx types — `IDmxTransport`, `DmxOpenResult`, `EnttecUsbProTransport`, `DmxServiceWorker`, `DmxRenderer`, `DmxUniverse`, `IDmxMapper`, `DmxMapperLibrary`, all mapper classes — are `internal`.

---

## Non-Goals

Aurora.Dmx is not an Art-Net node, an sACN transmitter, a multi-universe engine, a fade engine, or a fixture library. It does not route between output modes or hold manual state. Its only read-back is the diagnostic `CopyUniverseSnapshot`; the preview canvas reads `RigFrame`, not DMX bytes.

It translates what Aurora.Rig rendered into bytes and sends them to the wire.

---

## Detail Specs

- `Specs/Dmx/01-Architecture.md` — project structure, component map, data flow, threading contract, invariants
- `Specs/Dmx/02-Universe.md` — DmxUniverse API, span vs SetChannel guidance, physical layer notes
- `Specs/Dmx/03-Transport.md` — IDmxTransport, DmxOpenResult, EnttecUsbProTransport, packet format, DLL check
- `Specs/Dmx/04-SenderLoop.md` — DmxServiceWorker state machine, DmxRenderer dispatch, timing, reconnect backoff, shutdown safety
- `Specs/Dmx/05-Mappers.md` — IDmxMapper interface, DmxMapperLibrary, every mapper spec with full channel tables and encoding details
- `Specs/Dmx/06-Tests.md` — test project structure, test helpers, named test cases per layer
