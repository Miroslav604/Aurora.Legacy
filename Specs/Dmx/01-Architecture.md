# Aurora.Dmx — Architecture

Internal architecture spec. The public contract is in `Specs/06-Dmx.md`. This spec tells implementors how the project is structured, what each component owns, and how data flows through the sender loop.

---

## Project Structure

```
Aurora.Dmx/
    IDmxService.cs                  ← public interface (see 06-Dmx.md)
    DmxService.cs                   ← public implementation; wraps DmxServiceWorker
    AssemblyInfo.cs                 ← InternalsVisibleTo("Aurora.Dmx.Tests")

    Model/
        DmxUniverse.cs              ← internal; 512-byte render target (see 02-Universe.md)

    Transport/
        IDmxTransport.cs            ← internal interface (see 03-Transport.md)
        DmxOpenResult.cs            ← internal enum; distinguishes open failure cases
        EnttecUsbProTransport.cs    ← internal; FTDI D2XX production transport

    Mapping/
        IDmxMapper.cs               ← internal interface (see 05-Mappers.md)
        DmxMapperLibrary.cs         ← internal; ProfileId → IDmxMapper lookup
        WashDmxMapper.cs            ← internal sealed class
        SpotDmxMapper.cs            ← internal sealed class
        SpiderDmxMapper.cs          ← internal sealed class
        LaserDmxMapper.cs           ← internal sealed class
        AtmosphereDmxMapper.cs      ← internal sealed class
        PixelBarDmxMapper.cs        ← internal sealed class

    Services/
        DmxServiceWorker.cs         ← internal; owns the 44 Hz background loop (see 04-SenderLoop.md)
        DmxRenderer.cs              ← internal; RigFrame → DmxUniverse dispatch (see 04-SenderLoop.md)

Aurora.Dmx.Tests/
    GlobalUsings.cs
    DmxUniverseTests.cs
    DmxRendererTests.cs
    WashDmxMapperTests.cs
    SpotDmxMapperTests.cs
    SpiderDmxMapperTests.cs
    LaserDmxMapperTests.cs
    AtmosphereDmxMapperTests.cs
    PixelBarDmxMapperTests.cs
    DmxServiceWorkerTests.cs
    DmxServiceTests.cs
    EnttecUsbProTransportTests.cs   ← hardware-dependent; [Skip] when DLL absent
    IntegrationTests.cs
    RigToDmxPipelineTests.cs        ← Aurora.Rig → Aurora.Dmx end to end (references Aurora.Rig)
    Helpers/
        FakeDmxTransport.cs         ← IDmxTransport impl; captures sent bytes in memory
        RigFrameBuilder.cs          ← fluent builder for RigFrame test fixtures
        UniverseAssert.cs           ← assertion helpers for DmxUniverse byte inspection
```

**Visibility rule:** Only `IDmxService`, `DmxService`, and `DmxServiceState` are public. Every other type — `IDmxTransport`, `DmxOpenResult`, `EnttecUsbProTransport`, `DmxServiceWorker`, `DmxRenderer`, `DmxUniverse`, `IDmxMapper`, `DmxMapperLibrary`, all mapper types — is `internal`. `InternalsVisibleTo("Aurora.Dmx.Tests")` is the only test seam.

---

## Component Responsibilities

Each component owns exactly one concern.

| Component | Owns | Inputs | Outputs |
|---|---|---|---|
| `DmxService` | Public lifecycle forwarding, `IAsyncDisposable`, the `Create` factory | `IDmxService` calls from Aurora.UI | Forwards to `DmxServiceWorker`; exposes `State` and `CopyUniverseSnapshot` |
| `DmxServiceWorker` | 44 Hz loop, hardware state machine, reconnect backoff, shutdown safety, the published diagnostic snapshot | `Func<RigFrame?>`, `IDmxTransport`, `DmxRenderer` | `DmxServiceState` (via `Volatile.Write`); rendered + sent frames |
| `DmxRenderer` | Per-tick `RigFrame` → `DmxUniverse` dispatch | `RigFrame?`, `RigDefinition`, `DmxMapperLibrary` | Mutated `DmxUniverse` |
| `DmxUniverse` | 512-byte buffer with 1-based channel API and span access | Mapper writes | `ReadOnlySpan<byte>` for transport send |
| `IDmxTransport` / `EnttecUsbProTransport` | USB open/close/send; FTDI D2XX P/Invoke | `ReadOnlySpan<byte>` (512 bytes) | `DmxOpenResult`, `bool TrySend` |
| `DmxMapperLibrary` | ProfileId → `IDmxMapper` lookup | `string profileId` | `IDmxMapper?` |
| `WashDmxMapper` | `WashPayload` → 10 DMX bytes | `FixtureInstance`, `FixtureFrame`, `DmxUniverse` | Bytes written at fixture start address |
| `SpotDmxMapper` | `SpotPayload` → 5 DMX bytes | same | same |
| `SpiderDmxMapper` | `SpiderPayload` → 36 DMX bytes + threshold compensation | same | same |
| `LaserDmxMapper` | `LaserPayload.Channels` verbatim → 34 DMX bytes | same | same |
| `AtmosphereDmxMapper` | `AtmospherePayload` → 2 DMX bytes with deadband offsets | same | same |
| `PixelBarDmxMapper` | `PixelBarPayload` → 50 DMX bytes (master, strobe with a 5–255 floor, 8 × R/G/B/W/Amber/UV) | same | same |

---

## Data Flow

```
Aurora.UI composition root
    │
    │  wires: Func<RigFrame?> getLatestRigFrame
    │         (published via Volatile.Write by the session layer)
    │
    ▼
DmxServiceWorker  (background loop, ~44 Hz)
    │
    ├─ 1. frame = getLatestRigFrame()           ← reads latest RigFrame via Volatile.Read
    │
    ├─ 2. DmxRenderer.Render(_universe, frame)   then _universe.CopyTo(_publishedSnapshot)  ← diagnostic copy, see below
    │       universe.Clear()
    │       if frame is null → return (universe stays black)
    │       for i in [0, min(rig.Fixtures.Count, frame.FixtureFrames.Count)):
    │           mapper = mapperLibrary.TryGet(rig.Fixtures[i].ProfileId)
    │           if mapper is null → continue (fixture stays dark)
    │           try { mapper.Map(fixture, frame.FixtureFrames[i], universe) }
    │           catch { continue }   (fixture stays dark; loop continues)
    │
    ├─ 3. Transport open?
    │       No  → attempt TryOpen() with backoff (see 04-SenderLoop.md)
    │       Yes → transport.TrySend(universe.ReadOnlyChannels)
    │
    └─ 4. Drift-corrected sleep until next tick
```

`DmxRenderer` is a translation layer only. It takes `RigFrame` as-is and routes bytes to the universe. All creative and behavioral decisions are made upstream in Aurora.Rig and Aurora.Show.

`DmxServiceWorker` has no knowledge of how the returned `RigFrame` was produced. Frame sourcing — session routing, output mode switching, manual overrides — is Aurora.UI's responsibility. Aurora.Dmx renders whatever frame the delegate returns.

---

## Threading

```
Aurora.UI thread                    DmxServiceWorker loop thread
      │                                       │
      ├─ StartAsync()  ─────────────────────► │  begins RunLoopAsync
      │                                       │  ~44 Hz: render + send
      │                                       │  Volatile.Write(ref _state, newState)
      │
      ├─ reads IDmxService.State
      │   DmxService.State
      │   → DmxServiceWorker.State
      │   → (DmxServiceState)Volatile.Read(ref _state)
      │
      └─ StopAsync() ──────────────────────► │  CTS.Cancel() → loop exits
                                              │  all-zero frame + Close + State = Stopped
```

**Three strict rules:**
1. `DmxUniverse` is owned exclusively by the worker loop thread. No other thread writes to it.
2. `DmxServiceState` is written only by the worker loop via `Volatile.Write`. All public reads use `Volatile.Read`. No lock is needed — single writer, multiple readers.
3. Aurora.UI never holds a direct reference to `DmxUniverse`. The only byte read-back is `IDmxService.CopyUniverseSnapshot`, which copies from a separate `_publishedSnapshot` array the worker fills once per tick after rendering (never from the live universe, which is cleared and rewritten each tick). It is for diagnostics and commissioning only. The stage preview canvas reads `FixtureFrame` directly from `RigFrame` via `IRigService` — not from DMX byte state.

---

## Accepted Constraints

| Constraint | Why it is acceptable |
|---|---|
| Single universe (512 channels) | The rig fits within one universe |
| ENTTEC USB Pro only | It is the rig's hardware; no network DMX is used |
| No fade or crossfade engine | Crossfades happen at show intent level in Aurora.Show |
| Fixture profiles hard-coded in Aurora.Rig | Six known families (Wash, Spot, Spider, Laser, Atmosphere, PixelBar); no dynamic import needed |
| Frame source decisions in Aurora.UI | Aurora.Dmx is a pure translator; it does not know how `RigFrame` was produced |
| Read-back is diagnostic only | `CopyUniverseSnapshot` serves the Rig page read-out; preview reads `RigFrame` directly; no byte-level feedback loop |

---

## Validation Ownership

Aurora.Dmx assumes the `RigDefinition` passed to `DmxRenderer` has already been validated by `RigValidator` (Aurora.Rig) before the session starts. Specifically:

- **Address overlap** — no two fixtures occupy the same DMX channels. `RigValidator` catches this.
- **Out-of-range start address** — no fixture's channel range exceeds DMX 512. `RigValidator` catches this.

Aurora.Dmx does not re-check these conditions on the hot path. Mappers rely on the guarantee that each fixture's assigned range `[startAddress, startAddress + channelCount - 1]` is valid and non-overlapping. Starting a session with an unvalidated rig is undefined behavior.

---

## Invariants

- `DmxUniverse` is cleared before every mapper dispatch — no stale channel values persist across ticks
- `RigFrame.FixtureFrames` is index-aligned with `RigDefinition.Fixtures` — guaranteed by Aurora.Rig
- Each mapper writes only within its fixture's assigned DMX range — `RigValidator` guarantees no overlaps before the session starts
- A mapper exception zeroes that fixture's channels (universe was already cleared) and does not affect other fixtures
- Transport failures never change `DmxRenderer` state — only worker state changes on `TrySend` failure
- The all-zero shutdown safety frame is sent via the same persistent `DmxUniverse` buffer (cleared then sent); no separate zero buffer is allocated
- `DmxServiceState` transitions are always written by the worker loop via `Volatile.Write` — never directly assigned from outside the loop
