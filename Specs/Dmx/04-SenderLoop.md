# Aurora.Dmx — Sender Loop

Internal spec covering `DmxServiceWorker` and `DmxRenderer`. The public contract is in `Specs/06-Dmx.md`.

---

## DmxServiceWorker

`DmxServiceWorker` owns the background loop that drives DMX output at ~44 Hz. It:

1. Calls `DmxRenderer` to render the DMX universe each tick.
2. Attempts to open the transport if closed (with backoff).
3. Sends the rendered frame to hardware if the transport is open.
4. Sleeps until the next tick using drift-corrected timing.

The loop runs inside a single `Task.Run` and is designed to never crash the application.

**Namespace:** `Aurora.Dmx.Services`  
**Visibility:** `internal`

### Constructor

```csharp
internal DmxServiceWorker(
    IDmxTransport transport,
    DmxRenderer renderer,
    Func<RigFrame?> getLatestRigFrame,
    Func<DateTimeOffset>? clock = null,   // injectable time source for the reconnect backoff; defaults to UtcNow
    Action<string>? info = null,
    Action<string>? error = null)
```

`transport`, `renderer`, and `getLatestRigFrame` are required. Logging callbacks are optional; they accept any logging sink without introducing an ILogger dependency.

`DmxServiceWorker` owns the `Func<RigFrame?>` delegate — the runtime frame source. The session layer (Aurora.UI) controls what `RigFrame` is published; Aurora.Dmx renders whatever frame the delegate returns. There is no routing or mode switching in the worker.

---

## Service State Model

`DmxServiceState` describes the lifecycle and hardware connection state of the service loop.

```csharp
public enum DmxServiceState
{
    Stopped    = 0,  // Loop not running. No DMX frames produced.
    Starting   = 1,  // StartAsync called; loop task is launching.
    Preview    = 2,  // Loop running; no successful hardware connection has occurred this session.
    Connecting = 3,  // Transitional: retry interval elapsed, held for the duration of the TryOpen() retry. Only reached after at least one prior successful connection.
    Connected  = 4,  // Loop running; transport open; frames reaching hardware.
    Faulted    = 5,  // Hardware was previously connected; a later open/send failure occurred. Held until a retry succeeds (and during every wait between retries).
    Stopping   = 6,  // StopAsync called; shutdown safety frame in progress; loop draining.
}
```

### State Semantics

| State | DMX rendered | Frames to hardware | Meaning |
|---|---|---|---|
| `Stopped` | No | No | Loop not running |
| `Starting` | No | No | Worker task launching |
| `Preview` | Yes | No | No successful hardware connection this session — normal for dev machine, not an error |
| `Connecting` | Yes | No | The `TryOpen()` retry attempt itself — never the wait between attempts |
| `Connected` | Yes | Yes | Hardware open; frames reaching fixtures |
| `Faulted` | Yes | No | Hardware was connected; a later failure; held until recovery, including between retries |
| `Stopping` | All-zero clear | All-zero (best-effort) | Shutdown safety frame in progress |

**`Preview` vs `Faulted`:** Both states render without hardware output but mean different things.
- `Preview` — no successful hardware connection has occurred in this service session. Normal steady state on a development machine. Not an error.
- `Faulted` — hardware was previously connected and sending in this session; a subsequent failure occurred. Error/recovery state. It stays Faulted for as long as the hardware is unavailable — a retry that finds no device (`DeviceNotFound`) or fails (`OpenFailed`) returns to `Faulted`, never `Preview`. Retries once per second via `Connecting`.

**`Connecting`** is a short transitional state entered only after at least one prior successful connection. It is set immediately before `TryOpen()` is called and ends with that attempt (→ `Connected` on success, → `Faulted` on failure); `Faulted` is the state during the wait between attempts. Before the first connection the attempt is not announced: the state stays `Preview`.

### State Transitions

```
Stopped
  └─ StartAsync() ─────────────────────────────────────────────► Starting
                                                                      │
                                          ┌───────────────────────────┤
                                          │                           │
                                 no successful connect          TryOpen() → Success
                              (DllMissing / DeviceNotFound /         │
                               OpenFailed before any success)         │
                                          │                           ▼
                                          ▼                       Connected
                                       Preview                        │
                                          │                     TrySend fails
                          DeviceNotFound / OpenFailed                 │
                         → stay Preview, retry every 1 s               ▼
                                                                   Faulted
                                                                      │
                                                             1-second backoff elapses
                                                                      │
                                                                      ▼
                                                                  Connecting
                                                                      │
                                                        TryOpen() → Success
                                                                      │
                                                                  Connected
                                                                      │
                              StopAsync() called from any running state
                                                                      │
                                                                      ▼
                                                                   Stopping
                                                                      │
                                              all-zero frame sent, transport closed
                                                                      │
                                                                      ▼
                                                                   Stopped
```

---

## State Threading Contract

`DmxServiceWorker` stores service state in a private `int` field `_state`. All state transitions written by the worker loop use `Volatile.Write`; the public property uses `Volatile.Read`:

```csharp
// All state transitions inside the worker loop:
Volatile.Write(ref _state, (int)newState);

// DmxServiceWorker.State property:
public DmxServiceState State => (DmxServiceState)Volatile.Read(ref _state);
```

This provides a lightweight single-writer, multi-reader visibility guarantee without locks. `DmxService.State` forwards to `DmxServiceWorker.State`. No lock is needed — the worker is the sole writer.

---

## Session Tracking: `_hasEverConnected`

`DmxServiceWorker` tracks whether at least one successful hardware connection has occurred in this service session via an internal `_hasEverConnected` flag (initially `false`). Set to `true` the first time `TryOpen()` returns `Success`. Never reset during the session.

This flag governs how failures are classified:

| `_hasEverConnected` | Failure type | → State |
|---|---|---|
| `false` | `DeviceNotFound` / `OpenFailed` | `Preview`, next attempt in 1 s |
| `false` | `DllMissing` | `Preview`, never retried |
| `true` | `DeviceNotFound` / `OpenFailed` | `Faulted`, next attempt in 1 s (`Connecting` for the attempt) |
| `true` | `TrySend` failure | `Faulted`, transport closed, next attempt in 1 s |
| `true` | `DllMissing` | `Preview`, never retried (the DLL vanished) |

---

## Loop Steps (per tick)

```
1. frame = _getLatestRigFrame()
   renderer.Render(_universe, frame)
   _universe.CopyTo(_publishedSnapshot)
   — Always called, regardless of hardware state.
   — Worker is the exclusive writer to _universe.
   — _publishedSnapshot is what IDmxService.CopyUniverseSnapshot reads. It is filled only after the
     render pass completes, so a reader never sees the mid-render cleared buffer.

2. If transport is not open (and DllMissing has not been seen):
   a. If now < _nextOpenAttempt: skip this tick. (_nextOpenAttempt starts at MinValue, so the
      first attempt is immediate; every failure sets it to now + 1 s.)
   b. If _hasEverConnected: State = Connecting.
   c. result = transport.TryOpen()

      Success:
        _hasEverConnected = true
        State = Connected
        Log "connected" once.

      DllMissing:
        State = Preview
        Do not retry TryOpen() for the remainder of this session. (Session-terminal.)

      DeviceNotFound / OpenFailed:
        if !_hasEverConnected → State = Preview
        if  _hasEverConnected → State = Faulted
        _nextOpenAttempt = now + 1 s. Not terminal — retries until the device appears.
        Log once per distinct message (the transport de-duplicates).

3. If State == Connected:
   success = transport.TrySend(_universe.ReadOnlyChannels)
   — Failure: State = Faulted; _nextOpenAttempt = now + 1 s; transport.Close() (idempotent; the
     transport has already released its native handle, this guarantees it).

4. Drift-corrected sleep until nextTick.
```

### Timing

- **Target rate:** 44.0 Hz (period ≈ 22.73 ms)
- **Implementation:** Drift-corrected via `Stopwatch`. Each iteration computes `nextTick` in `Stopwatch.Frequency` units and sleeps `Task.Delay` for the remaining ticks.
- **Over-budget ticks:** If a tick runs long (slow transport I/O, etc.), the next tick fires immediately. The loop does not try to catch up by skipping ticks.
- **Cancellation:** the sleep is deliberately uncancellable (`Task.Delay(ms)` without the token); the loop condition ends the run at the next tick, costing at most one period of shutdown latency. Passing the token made every shutdown throw a `TaskCanceledException` that the debugger reported as a first-chance exception.

### Reconnect Interval

- Retry interval: **1 second**, measured on the worker's injectable clock from the previous failed attempt (or send failure). The first attempt after `StartAsync` is immediate.
- It applies to every way of being unconnected: never connected (`Preview`), and after a connection (`Faulted`). There is no per-tick retry in any state, so a dev machine with the FTDI driver but no adapter enumerates devices once a second, not at 44 Hz.
- After a connection has been made, any failure keeps the state `Faulted` until a retry succeeds; `DeviceNotFound` no longer drops it to `Preview`.
- `Connecting` is set for the retry attempt itself and ends with it; `Faulted` is the wait state.
- If `DllMissing`: no further `TryOpen()` attempts for the session (terminal).
- If `DeviceNotFound` / `OpenFailed`: retries indefinitely at the interval; state is `Preview` before the first connection and `Faulted` after it.
- Transition logging: "connected" logged only when entering `Connected`. "no hardware / preview" logged once per offline period. No log spam during backoff intervals.

---

## Shutdown Safety

When the loop exits (cancellation or unexpected exception):

1. `_universe.Clear()` — zero all 512 channels in the persistent buffer, and copy the cleared buffer to the published snapshot so a diagnostic read after stop sees dark rather than stale data.
2. `State = Stopping`.
3. If transport is open: `transport.TrySend(_universe.ReadOnlyChannels)` — send the cleared persistent buffer as a best-effort all-zero frame. No separate zero buffer is allocated; the same `DmxUniverse` is cleared and sent directly. This prevents DMX last-frame hold on the fixtures.
4. `transport.Close()`.
5. `State = Stopped`.

All shutdown steps are wrapped in try/catch. No shutdown error propagates out of the loop task.

### Exception Safety

```csharp
try { /* main loop */ }
catch (Exception ex)
{
    _error?.Invoke($"[DMX] Worker loop terminated unexpectedly: {ex.GetType().Name}: {ex.Message}");
    State = DmxServiceState.Faulted;
}
finally
{
    // all-zero frame + Close + State = Stopped
}
```

The outer catch is a last-resort safety net. If it fires, the application continues without DMX output; the error surfaces via the `_error` callback.

---

## DmxServiceWorker Lifecycle

```
[Not started]
    StartAsync():
        1. Set State = Starting synchronously on the caller thread (before returning).
        2. Create CancellationTokenSource and loop state.
        3. Start Task.Run(RunLoopAsync).
        4. Return — caller observes State == Starting or later; never Stopped.

[Running]
    RunLoopAsync() → iterates at ~44 Hz; State transitions per hardware availability.
    StopAsync()    → cancels CTS; awaits loop task. The loop's shutdown sequence (finally) sets State = Stopping.

[Stopped]
    State = Stopped.
    Transport closed. All-zero frame sent (best-effort shutdown safety).
    Loop task completed.

[Dispose]
    CTS.Cancel() then CTS.Dispose(); the field is cleared so a later
        StopAsync does not cancel a disposed source.
    transport.Dispose() (best-effort).
    Does NOT await the loop task.
    Does NOT guarantee the all-zero safety frame is sent.
    (Internal/best-effort only — DmxService.DisposeAsync is the public safe path.)
```

`StartAsync` is idempotent — if `State` is not `Stopped`, the call is a no-op.  
`StopAsync` is safe to call when not running.  
Public consumers must use `IDmxService.StopAsync()` or `IDmxService.DisposeAsync()` when a confirmed clean shutdown with all-zero safety frame is required.

---

## DmxRenderer

`DmxRenderer` is the per-tick translation layer inside `DmxServiceWorker`. It consumes a `RigFrame` and dispatches each fixture through `DmxMapperLibrary`.

**Namespace:** `Aurora.Dmx.Services`  
**Visibility:** `internal`

### Constructor

```csharp
internal sealed class DmxRenderer
{
    internal DmxRenderer(
        RigDefinition rig,
        DmxMapperLibrary mapperLibrary,
        Action<string>? error = null)
}
```

`rig` is the static rig definition — same instance for the lifetime of the service. `error` is the same optional logging callback pattern used by `DmxServiceWorker` and `EnttecUsbProTransport`.

### Render Method

```csharp
internal void Render(DmxUniverse universe, RigFrame? frame)
```

Called every tick by `DmxServiceWorker`, unconditionally. Transport sends are guarded by `State == Connected`, but rendering always runs.

### Render Algorithm

```
1. universe.Clear()
   — Full-universe clear before any mapper writes.
   — Ensures fixtures absent from the frame produce no output.
   — Ensures no stale channel values persist from a previous tick.

2. If frame is null → return. Universe stays black.
   Null is valid at startup and when the show is stopped.

3. count = Math.Min(rig.Fixtures.Count, frame.FixtureFrames.Count)
   For i in [0, count):
     fixture      = rig.Fixtures[i]
     fixtureFrame = frame.FixtureFrames[i]
     mapper       = mapperLibrary.TryGet(fixture.ProfileId)
     if mapper is null → continue  (unknown profile; fixture stays dark)
     try { mapper.Map(fixture, fixtureFrame, universe) }
     catch (Exception ex):
       if i not in _faultedFixtureIndices:
           _faultedFixtureIndices.Add(i)
           _error?.Invoke($"[DMX] Mapper exception for fixture '{fixture.Name}' ...")
       continue   (fixture stays dark; loop continues)
```

`RigFrame.FixtureFrames` is ordered to match `RigDefinition.Fixtures` — invariant guaranteed by Aurora.Rig. Index-aligned iteration avoids any per-tick dictionary allocation. If frame count differs from rig count (stale frame during rig reload), the shorter count is used safely.

### Per-Fixture Exception Isolation

Each `mapper.Map()` call is wrapped in try/catch. If a mapper throws:
- That fixture's channels remain zeroed (universe was cleared at tick start).
- All other fixtures continue mapping normally.
- `DmxRenderer.Render` returns normally.
- Worker state is not changed — mapper exceptions are not transport failures and do not trigger `Faulted`.

Only `TrySend` returning `false` or a catastrophic worker-level exception changes worker state.

### Mapper Exception Diagnostics

A mapper exception is always a programming error (wrong payload type, index out of bounds, etc.) — never a transient hardware or data condition. Without any signal, a fixture silently going dark at 44 Hz is indistinguishable from a correct blackout, making postmortem diagnosis difficult.

`DmxRenderer` maintains an internal `HashSet<int> _faultedFixtureIndices` (keyed by rig fixture index). When a mapper exception is caught:
- If this fixture index has not been seen before: add it to the set and invoke `_error` with the fixture name, profile ID, and exception type. Log once per fixture per session.
- If already in the set: silently continue. No repeated log entries at 44 Hz.

**This is not a public API.** `_faultedFixtureIndices` is private to `DmxRenderer`. The error surfaces only through the `Action<string>? error` callback — the same sink used by `DmxServiceWorker` and `EnttecUsbProTransport`. No new interfaces, no events, no public state. The hot path is unaffected on the non-exception code path — the check and set insertion only occur inside the catch block.

---

## Frame Rate Mismatch

Aurora.Show produces `RigFrame` at ~30 Hz; `DmxServiceWorker` runs at ~44 Hz. Approximately 1 in 3 DMX ticks re-renders the same `RigFrame`. This is intentional and correct — DMX protocol requires continuous output; fixtures hold their last value and need continuous frames even when nothing changes.

---

## DmxService

`DmxService` wraps `DmxServiceWorker` and implements `IDmxService`. It is the only public type in Aurora.Dmx aside from `IDmxService` and `DmxServiceState`.

```csharp
public sealed class DmxService : IDmxService
{
    internal DmxService(DmxServiceWorker worker);
    public static DmxService Create(RigDefinition rig, Func<RigFrame?> getFrame,
                                    Action<string>? info = null, Action<string>? error = null);
}
```

- `State` forwards `worker.State` — read via `Volatile.Read`, no lock required.
- `StartAsync(CancellationToken)` forwards to `worker.StartAsync`.
- `StopAsync(CancellationToken)` forwards to `worker.StopAsync`.
- `CopyUniverseSnapshot(Span<byte>)` forwards to the worker's published snapshot. It deliberately does not throw after disposal: the Rig page polls it from a UI timer, and shutdown disposes the service one dispatch before the window closes.

### `DisposeAsync()`

`DmxService` implements `IAsyncDisposable`. Safe to use with `await using`.

1. If not already stopped: calls `StopAsync()` — ensures all-zero shutdown safety frame is sent and transport closed.
2. Releases worker/transport resources.
3. Idempotent — repeated calls do not throw.

`DmxServiceWorker.Dispose` (internal) is best-effort only: cancels and disposes the CTS and disposes the transport, but does not await the loop task and does not guarantee the all-zero safety frame. Public consumers must use `StopAsync()` or `DisposeAsync()` when clean shutdown matters.

### Wiring Example

Production wiring is `DmxService.Create`, which builds the transport, the six-mapper library (Wash, Spot, Spider, Laser, Atmosphere, PixelBar), the renderer and the worker. The explicit form, as tests build it:

```csharp
var transport     = new EnttecUsbProTransport(info: LogInfo, error: LogError);
var mapperLibrary = new DmxMapperLibrary([
    new WashDmxMapper(),
    new SpotDmxMapper(),
    new SpiderDmxMapper(),
    new LaserDmxMapper(),
    new AtmosphereDmxMapper(),
    new PixelBarDmxMapper(),
]);
var renderer      = new DmxRenderer(rig, mapperLibrary, error: LogError);
var worker        = new DmxServiceWorker(transport, renderer, getLatestRigFrame,
                                          info: LogInfo, error: LogError);
var dmxService    = new DmxService(worker);   // internal constructor; applications use DmxService.Create

await dmxService.StartAsync();
// ... app runs ...
await dmxService.StopAsync();
```
