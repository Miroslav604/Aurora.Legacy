# Aurora.Dmx — Transport Layer

Internal spec. The public contract is in `Specs/06-Dmx.md`.

---

## Purpose

The transport layer handles physical delivery of DMX frames to hardware. It isolates `DmxServiceWorker` from USB open/send operations so the worker loop runs cleanly regardless of whether hardware is present.

This allows Aurora to run in **preview mode** — full DMX rendering without a physical ENTTEC device — on development machines that lack the hardware or the FTDI D2XX driver.

---

## Interface: `IDmxTransport`

**Namespace:** `Aurora.Dmx.Transport`  
**Visibility:** `internal`

```csharp
internal enum DmxOpenResult
{
    Success,        // transport opened and ready; IsOpen = true
    DllMissing,     // FTD2XX.dll absent; no further open attempts this session
    DeviceNotFound, // DLL present but no matching ENTTEC device found
    OpenFailed,     // device found but FT_Open, purge, or mode-set failed
}

internal interface IDmxTransport : IDisposable
{
    bool IsOpen { get; }
    DmxOpenResult TryOpen();
    void Close();
    bool TrySend(ReadOnlySpan<byte> universe512);
}
```

### Contract

| Member | Contract |
|---|---|
| `IsOpen` | True if the transport believes it is open and ready. Advisory — the device may have been disconnected since the last send. |
| `TryOpen()` | Attempts to open the device. Returns `DmxOpenResult` describing the outcome. **Must never throw** — callers use the return value to drive state transitions. |
| `Close()` | Closes the native handle if one is held, and sets `IsOpen = false`. Safe to call multiple times and from any state. **Must never throw.** |
| `TrySend(...)` | Sends 512 channel bytes. Returns `true` on success, `false` on failure (does not throw). Returns `false` immediately when not open (no native call is made with a null handle). **A failed send closes the transport** (releases the native handle), so `IsOpen == false` and no handle survives into a reconnect. Throws `ArgumentException` for non-512 input — this is a programming error, not a transient failure. |
| `Dispose()` | Calls `Close()` and releases native resources. |

### Why `TryOpen()` returns an enum, not a bool

`DmxServiceWorker` needs to distinguish three failure cases to route `DmxServiceState` correctly:

| Result | Worker state | Retry? |
|---|---|---|
| `DllMissing` | `Preview` | Never — terminal for this session |
| `DeviceNotFound` (before any prior success) | `Preview` | Yes — every 1 s |
| `DeviceNotFound` (after prior success) | `Faulted` | Yes — every 1 s, via `Connecting` |
| `OpenFailed` (before any prior success) | `Preview` | Yes — every 1 s |
| `OpenFailed` (after prior success) | `Faulted` | Yes — every 1 s, via `Connecting` |

A `bool` cannot express this routing. `DmxOpenResult` keeps the distinction internal — it is never surfaced on `IDmxService`.

---

## Implementation: `EnttecUsbProTransport`

**Namespace:** `Aurora.Dmx.Transport`  
**Visibility:** `internal`

The only production transport. Targets the ENTTEC DMX USB Pro via FTDI D2XX P/Invoke.

### Enttec Pro Packet Format

All communication uses Enttec Pro framing:

```
[0x7E] [Label] [LengthLSB] [LengthMSB] [Payload...] [0xE7]
```

For a DMX TX packet (Label = 6):

```
Byte 0:       0x7E  — Start of message
Byte 1:       0x06  — Label: Send DMX Packet
Byte 2:       0x01  — Payload length LSB (513 = 0x0201)
Byte 3:       0x02  — Payload length MSB
Byte 4:       0x00  — DMX Start Code
Bytes 5–516:  512 channel bytes
Byte 517:     0xE7  — End of message
```

Total packet size: **518 bytes** per DMX frame.

For the `Set DMX Mode` command (Label = 3, sent once on open):

```
[0x7E][0x03][0x01][0x00][0x00][0xE7]
```

### FTDI D2XX Native API

The transport uses P/Invoke against `FTD2XX.dll`:

| Function | Purpose |
|---|---|
| `FT_CreateDeviceInfoList` | Enumerate all FTDI USB devices |
| `FT_GetDeviceInfoDetail` | Read device description for each entry |
| `FT_Open` | Open device by index |
| `FT_Close` | Close device |
| `FT_Write` | Write bytes to device |
| `FT_Purge` | Flush TX/RX buffers |

(`FT_SetBaudRate` is also declared in the transport but never called.)

`FT_STATUS`: `Ok = 0` is the only success value.

### Zero-Allocation Send Path

A **pinned 518-byte TX packet buffer** is allocated once at construction:

```
_txPacket  = new byte[518]                     ← allocated once
_pinnedPacket = GCHandle.Alloc(_txPacket, GCHandleType.Pinned)
_pinnedPtr = _pinnedPacket.AddrOfPinnedObject()
```

`TrySend` copies the 512 channel bytes into `_txPacket[5..516]` (after the start code), then calls `FT_Write` via the pre-pinned pointer. No per-call allocation or re-pinning.

### DLL Availability Check

On machines without FTDI drivers, P/Invoking `FTD2XX.dll` throws `DllNotFoundException`. The transport detects this proactively:

1. Checks for `FTD2XX.dll` in System32, application directory, and current directory.
2. If absent, caches `_isDllAvailable = false` and returns a human-readable reason.
3. `TryOpen()` checks this flag first and returns `DllMissing` without invoking native code. A `DllNotFoundException`, `BadImageFormatException` or `EntryPointNotFoundException` thrown by a later call also clears the flag and returns `DllMissing`.

Once `DllMissing` is determined, no further P/Invoke attempts are made for the session.

### Transport State Machine

```
[Initial]
  TryOpen() called:
  ├── (first) Close()      → release any handle left from an earlier session; never hold two
  ├── DLL missing?         → return DllMissing   (session-terminal; no further P/Invoke)
  ├── Device not found?    → return DeviceNotFound
  ├── FT_Open fails?       → return OpenFailed
  ├── Purge fails?         → Close(), return OpenFailed
  ├── SetDmxMode fails?    → Close(), return OpenFailed
  └── Success              → IsOpen = true, return Success

[Open]
  TrySend() called:
  ├── Not open?            → return false
  ├── Write succeeds?      → return true
  └── Write fails/throws?  → Close() (FT_Close, handle cleared, IsOpen = false), return false
      (DmxServiceWorker detects this, calls Close() again (idempotent) and transitions to Faulted)

[Closed / error]
  Close() is idempotent; safe to call in any state.
  DmxServiceWorker calls TryOpen() again once the 1-second retry interval has elapsed.
```

### Error Handling

- `TryOpen()` catches and suppresses: `DllNotFoundException`, `BadImageFormatException`, `EntryPointNotFoundException`, and `Exception`. Returns the appropriate `DmxOpenResult` rather than throwing.
- `TrySend()` catches `Exception`, closes the handle and returns `false`.
- Errors are reported via optional `Action<string>` callbacks (`_info`, `_error`) — no ILogger dependency.
- Repeated identical error messages are suppressed (`_lastOpenError` comparison) to prevent log spam during the reconnect polling interval.

---

## Preview Mode

When `FTD2XX.dll` is absent or no ENTTEC device is found, `DmxServiceWorker` continues running its loop and calling `DmxRenderer.Render` every tick. The service reports `DmxServiceState.Preview` so Aurora.UI can display an appropriate indicator.

- Aurora can be fully developed and tested without a physical ENTTEC device.
- `RigFrame` rendering is continuous — the full pipeline runs in preview mode.
- `IDmxService.State` reflects `Preview` while no hardware is reachable; this is not an error state.

---

## Supported Transports

| Transport | Status |
|---|---|
| `EnttecUsbProTransport` | **Production** — FTDI D2XX over USB |
| `FakeDmxTransport` (tests only) | Captures sent bytes in memory; controllable `TryOpen`/`TrySend` results |

`IDmxTransport` is `internal` and not an extension point. It exists solely to allow `FakeDmxTransport` in tests. Do not implement Art-Net, OpenDMX, sACN, or other transports unless the hardware target changes.
