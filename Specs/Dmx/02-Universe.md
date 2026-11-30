# Aurora.Dmx — DMX Universe Model

Internal spec. The public contract is in `Specs/06-Dmx.md`.

---

## What It Is

`DmxUniverse` holds one complete DMX512 universe: 512 byte-valued channels numbered 1–512.

It is the shared render target that all mappers write to, and the source that the transport reads from. It is not thread-safe; `DmxServiceWorker` owns the threading contract — the worker loop is the sole writer.

---

## DMX512 Background

DMX512 specifies:

- **512 data slots per universe**, numbered 1–512, each an unsigned 8-bit value (0–255).
- **Slot 0** is the Start Code (0x00 for standard dimmer data). The transport adds this; `DmxUniverse` does not carry it.
- **Frame rate**: A full 512-slot packet takes ~23 ms to transmit at 250 kbit/s, yielding a theoretical maximum of ~44 Hz. Aurora targets 44 Hz.
- **Last-frame hold**: Fixtures hold their last received value indefinitely if frames stop. There is no "DMX off" in the protocol — blackout requires sending a frame of all zeros. This is why `DmxServiceWorker` sends an all-zero frame on shutdown rather than simply stopping.

Physical layer timing (Break, MAB, inter-slot gap) is handled entirely by the ENTTEC USB Pro hardware. Aurora.Dmx does not configure or control these.

---

## Class: `DmxUniverse`

**Namespace:** `Aurora.Dmx.Model`  
**Visibility:** `internal`

### API

```csharp
internal sealed class DmxUniverse
{
    public const int ChannelCount = 512;

    // Fast bulk access — preferred in mapper hot paths
    public Span<byte>         Channels         { get; }
    public ReadOnlySpan<byte> ReadOnlyChannels { get; }

    // Per-channel access (1-based DMX numbering) — preferred for safety-channel forcing
    public void SetChannel(int channel, byte value);   // throws ArgumentOutOfRangeException if out of range
    public byte GetChannel(int channel);               // throws ArgumentOutOfRangeException if out of range

    // Universe-level operations
    public void Clear();                                // zero all 512 channels
    public void CopyTo(Span<byte> destination512);      // snapshot out; requires exactly 512 bytes
    public void CopyFrom(ReadOnlySpan<byte> source512); // snapshot in; requires exactly 512 bytes
}
```

### Invariants

- Channel numbers 1–512 are valid. Any value outside this range throws `ArgumentOutOfRangeException` from `SetChannel`/`GetChannel`.
- Internal storage is always exactly 512 bytes — one `byte[]` allocated at construction.
- `Clear()` sets all 512 channels to zero.
- `CopyTo` and `CopyFrom` both require exactly 512 bytes; wrong sizes throw `ArgumentException`.
- No GC allocations occur in `SetChannel`, `GetChannel`, `Clear`, `CopyTo`, `CopyFrom`, or on the `Channels` / `ReadOnlyChannels` span properties.

**Sending the full 512 is not a rounding-up convenience — it is load-bearing, and more so since 2026-09-26.** The highest channel any light-emitting fixture uses is 283, so it can look as though the tail of the universe is dead weight and a shorter packet would save transmission time. It would not: `Haze` is patched at 510–511 (`Specs/Rig/02-Models.md`), so a shortened universe would silence the fazer while every light kept working — a failure that reads as broken hardware rather than a truncated packet. Do not introduce a "highest used channel" optimisation here, in `IDmxTransport`, or in the sender loop.

---

## Span vs SetChannel: Access Guidelines

Two access patterns are available. Use the right one for the context.

### `SetChannel` / `GetChannel` — safe, named API

Performs 1-based range validation on every call. Use for:
- Safety-channel forcing (zeroing specific channels by DMX number — e.g., Wash CH9, Wash CH10)
- Occasional single-channel reads in non-hot-path code
- Any code where clarity and correctness matter more than throughput

### `Channels` span — hot-path mapper access

Preferred in mapper `Map()` implementations. Compute the base index once:

```csharp
int base = fixture.StartAddress - 1;
var ch = universe.Channels;
ch[base + 0] = dimmerByte;
ch[base + 1] = redByte;
// ...
```

This eliminates per-call range checks and 1-based index arithmetic. No allocations occur — `Channels` returns a `Span<byte>` referencing the backing array directly.

**Rule of thumb:** use `SetChannel`/`GetChannel` at low call frequency; use `Channels` span in tight render loops.

---

## Ownership and Usage

`DmxUniverse` is used as a persistent, shared render target:

1. `DmxServiceWorker` allocates one `DmxUniverse` at construction and reuses it every tick.
2. Each tick: `DmxRenderer.Render(universe, frame)` clears and rewrites all active fixture channels.
3. After render: `transport.TrySend(universe.ReadOnlyChannels)` sends the buffer to hardware.
4. On shutdown: `universe.Clear()` zeroes the buffer; then `TrySend` sends it as the all-zero safety frame.

`CopyTo` and `CopyFrom` exist for test helpers and internal snapshot use only. They are not used on the hot path. The universe itself is not accessible via `IDmxService`; the worker's per-tick `CopyTo` into its separate published snapshot array is what backs `IDmxService.CopyUniverseSnapshot` (diagnostics only).

---

## Thread Safety

`DmxUniverse` is **not** thread-safe. It is owned exclusively by `DmxServiceWorker`'s background loop thread. No other thread may read or write the raw buffer — including the UI thread. Aurora.UI observes DMX service status through `IDmxService.State` only.

---

## Physical Layer Reference

These parameters are handled by the ENTTEC hardware and are not configurable in Aurora.Dmx:

| Parameter | Value |
|---|---|
| Baud rate | 250 kbit/s |
| Frame format | 8N2 (8 data bits, no parity, 2 stop bits) |
| Break minimum | 92 µs |
| MAB minimum | 12 µs |
| Slot time | ~44 µs per channel |
| Full-512 packet duration | ~23 ms |
| Max refresh rate | ~44 Hz |
| Last-frame hold | Indefinite (fixture-dependent; typically 2–5 s before fixture enters safe state) |
| Start code | 0x00 for standard dimmer data — added by transport, not `DmxUniverse` |
