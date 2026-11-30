# Aurora.Audio — Diagnostic App

Role, structure, and scope of `Aurora.Audio.App`. This file is the authority for everything that belongs in the diagnostic console application.

---

## Purpose

`Aurora.Audio.App` is a standalone .NET console application that runs `Aurora.Audio` in isolation — without `Aurora.Show`, `Aurora.Rig`, `Aurora.Dmx`, or `Aurora.UI`. It exists to support two distinct activities that the test suite cannot cover:

1. **Live tuning** — observe the pipeline's output against real audio in real time. Tune thresholds, warmup windows, confidence weights, and BPM anti-thrash parameters and see the effects immediately, without deploying the full Aurora stack.

2. **Signal inspection** — watch raw detector outputs, fusion intermediates, and event bus traffic. Answer questions like "why is Detector A not locking at 128 BPM on this track?" or "is the pulsation gate killing Detector C during this breakdown?"

`Aurora.Audio.App` is a developer and operator tool. It is not a production component, not a visualiser, and not a replacement for `Aurora.Audio.Tests`.

---

## Project Structure

```
Aurora.Audio.App/
    Program.cs                  ← entry point; argument parsing, DI setup, mode dispatch
    AppOptions.cs               ← parsed CLI options (mode, verbosity, device, output path)

    Modes/
        LiveMode.cs             ← WASAPI loopback capture + console rendering loop
        SnapshotMonitorMode.cs  ← polls Latest snapshot and renders it at ~5–10 Hz
        EventMonitorMode.cs     ← subscribes to IAudioEventBus, prints events as they arrive
        WavReplayMode.cs        ← (optional, phase 2) feeds WAV frames into the pipeline

    Rendering/
        SummaryRenderer.cs      ← 1-line summary row: FrameId, BPM, reliability, beat, levels
        DetailRenderer.cs       ← multi-line per-snapshot dump of all fields
        TraceRenderer.cs        ← event log + per-detector diagnostic lines

    Diagnostics/
        DetectorDiagnostics.cs  ← reads internal detector state via InternalsVisibleTo (if enabled)
```

All console output goes to `stdout`. Errors and warnings go to `stderr`. Structured JSON output (if added) goes to a file, never to `stdout`.

---

## Application Modes

### Live Mode (default)

Starts `IAudioService` against the default WASAPI loopback device (or a named device via `--device`). Runs the full capture loop — preprocessing, energy path, rhythm path, fusion. Renders the current snapshot to the console at the configured verbosity level until Ctrl+C.

```
Aurora.Audio.App [--verbosity summary|detail|trace] [--device <name>]
```

This is the primary mode for live tuning.

### Snapshot Monitor Mode

Polls `IAudioService.Latest` at a fixed rate (default 10 Hz) and renders each snapshot. The pipeline runs at its normal ~86 Hz — the monitor renders a sampled subset. Useful for watching slow-moving signals (BPM stability, section state, energy delta) without terminal flood.

```
Aurora.Audio.App --mode snapshot [--rate <hz>] [--verbosity summary|detail]
```

### Event Monitor Mode

Subscribes to all `IAudioEventBus` event types and prints each event as it fires. No polling — events are printed from the dispatch thread via a thread-safe queue drained on a display timer.

```
Aurora.Audio.App --mode events [--filter beat|bpm|kick|snare|hat|impact|energy|silence|all]
```

Default filter: `beat,kick,snare,hat,silence`. Use `--filter all` for full event stream.

> **Stage 0 note.** Deterministic WAV and synthetic replay through the production pipeline now exists as
> `Aurora.Audio.Bench` (`bench`, `inspect`, `real`), including annotation-based benchmarking of locally supplied tracks.
> It is a separate tool from this live dashboard; see `Specs/Audio/08-Stage0-Baseline.md`.

### WAV Replay Mode (phase 2)

Feeds a WAV file through the pipeline frame by frame at the configured frame size, using synthetic timestamps derived from file position. Useful for regression testing real-world edge cases discovered during live tuning.

```
Aurora.Audio.App --mode wav --file <path.wav> [--verbosity detail|trace]
```

WAV replay does not use WASAPI. It drives the pipeline directly with float32 frames at 44 100 Hz / 512 samples per frame. This mode is intentionally limited — it runs the analysis pipeline, not the full `AudioService` WASAPI plumbing.

**Determinism:** Identical WAV input with identical configuration must produce identical `AudioSnapshot` sequences. Replay mode relies on this property for reproducible debugging and as a regression validation tool. Any non-determinism in a processing component (e.g., relying on wall-clock time internally) is a bug to be fixed, not a property of replay mode to work around.

---

## Console Output Fields

### Summary Line (one line, ~5 Hz)

```
[FrameId]  BPM:128.3(0.82)  Stable  Beat:47  Phase:0.72  RMS:-14.2dB  Quiet:no  Q:0.91
```

Fields in order:

| Field | Source |
|-------|--------|
| `FrameId` | `AudioSnapshot.FrameId` |
| `BPM` | `RhythmState.Bpm.Bpm` |
| `(conf)` | `RhythmState.Bpm.Confidence` |
| Reliability | `RhythmState.Reliability` |
| `Beat` | `RhythmState.Beat.BeatCount` |
| `Phase` | `RhythmState.Beat.Phase` |
| `RMS` | `LevelState.RmsDb` |
| `Quiet` | `QuietState.IsQuiet` / `IsSilent` |
| `Q` | `QualityState.SignalQuality` |

### Detail Block (~5–10 Hz, multi-line)

Printed per snapshot. Overwrites previous block using ANSI cursor movement (if terminal supports it). Falls back to plain sequential printing if `--no-ansi`.

```
━━━ Frame 4821  [2026-05-24T21:14:03.412Z]  Session: 7f3a...  Flags: [none] ━━━
Level    RMS: -14.2 dB   Peak: -11.8 dB   Clipping: no
Energy   Overall: 0.42   Sub: 0.08  Bass: 0.34  LowMid: 0.28  Mid: 0.41  Hi: 0.19  Air: 0.07
Ratios   Bass: 0.38   Mid: 0.49   High: 0.13   Delta: +0.12
Section  Groove (conf: 0.74)
Transient IsHit: yes  Strength: 0.61
Perc     Kick: 0.88 [HIT]  Snare: 0.21  Hat: 0.43  Impact: 0.09
         KickDensity: 2.1/s  SnareDensity: 1.0/s  HatDensity: 4.2/s  Conf: 0.79
Quiet    Silent: no  Quiet: no  Intensity: 0.42  Duration: 0.0s
─── Rhythm ──────────────────────────────────────────────────────────────────────
BPM      128.3  Conf: 0.82  Stability: 0.91  Source: AudioAnalysis
Beat     Count: 47  IsBeat: no  Conf: 0.82  Phase: 0.724  Bar: 3/4  Boundary: no
Reliability  Stable
─── Detectors ───────────────────────────────────────────────────────────────────
Det A    BPM: 128.1  Conf: 0.83  Active: yes  State: Locked
Det B    BPM: 128.5  Conf: 0.61  Active: yes
Det C    BPM: 127.8  Conf: 0.44  Active: yes
Fusion   WeightedBPM: 128.3  AgreementBonus: +0.15  Penalty: none
─── Bus ─────────────────────────────────────────────────────────────────────────
Dropped events: 0   Frame drops: 0
```

### Trace Output (continuous log, not overwritten)

Each line is timestamped. Printed as events and detector state changes occur. Used alongside Detail mode or alone.

```
[21:14:03.412]  BEAT     BPM=128.3 conf=0.82 phase=0.00 bar=3 boundary=no
[21:14:03.882]  KICK     strength=0.91
[21:14:04.341]  BEAT     BPM=128.3 conf=0.83 phase=0.00 bar=4 boundary=no
[21:14:04.810]  BEAT     BPM=128.3 conf=0.82 phase=0.00 bar=1 boundary=yes
[21:14:04.810]  BAR      index=12
[21:14:05.012]  DET_A    state=Locked bpm=128.1 conf=0.83
[21:14:05.280]  BEAT     BPM=128.3 conf=0.82 phase=0.00 bar=2 boundary=no
```

Trace output scrolls. Pipe to `tee`, `less`, or a file for longer captures.

---

## Verbosity Levels

| Level | Output | Refresh |
|-------|--------|---------|
| `summary` | 1-line summary row (default) | ~5 Hz |
| `detail` | Full per-snapshot block + detector diagnostics | ~5–10 Hz |
| `trace` | Event log + detector state changes (continuous append) | on-event |

`detail` and `trace` can be combined: `--verbosity detail --trace` prints the detail block and also appends event lines below it. The detail block is overwritten; trace lines accumulate beneath.

---

## Detector Diagnostics

When `--verbosity detail` or `--trace` is active, `Aurora.Audio.App` shows per-detector internals:

- **Detector A** — BPM estimate, confidence, lock state (`Unlocked` / `Candidate` / `Locked`), time in current state
- **Detector B** — BPM estimate, confidence, IsActive flag, time active since last activation
- **Detector C** — BPM estimate, confidence, IsActive flag, pulsation gate status (`open` / `gated`)
- **Fusion** — weighted BPM before and after rate-limiting, agreement/disagreement status, confidence before/after bonus/penalty

`Aurora.Audio.App` reads detector internals via `InternalsVisibleTo("Aurora.Audio.App")` if the processing components expose diagnostic properties internally. If components do not expose internals, the app falls back to public `IAudioService` outputs only — it must not use reflection to reach private fields.

All diagnostic lines are clearly marked with a `[INTERNAL]` prefix when sourced via `InternalsVisibleTo`, so it is obvious in the output that this data is not part of the public contract.

---

## Startup and Shutdown

**Startup:**

1. Parse CLI arguments
2. Enumerate WASAPI loopback devices; print list if `--list-devices`
3. Resolve target device (default or named)
4. Call `IAudioService.StartAsync(deviceName)`
5. Print device name, sample rate, frame size, session ID
6. Enter selected mode's render loop

**Shutdown (Ctrl+C / SIGINT):**

1. Cancel the render loop
2. Call `IAudioService.StopAsync()`
3. Print final summary:
   - Total frames processed
   - Total elapsed time
   - Final BPM and reliability
   - `DroppedEventCount` from `IAudioEventBus`
   - `DroppedBufferCount` from `IAudioStatus`
4. Exit with code 0

**Error handling:**

- Device not found or WASAPI init failure → print to `stderr`, exit code 1
- `StopAsync()` failure → print to `stderr`, still exit cleanly
- Handler exceptions on the event bus → caught and logged to `stderr`, do not crash the app

---

## Runtime Safety

- The console render loop runs on the main thread, not the audio thread.
- All reads of `IAudioService.Latest` are `Volatile.Read` semantics — already guaranteed by `IAudioService`; the app does not need additional locks.
- Event handlers must be short — enqueue to a `Channel<IAudioEvent>` and drain on the display timer. Never do console I/O from the event handler directly.
- The render loop must not block `StopAsync()`. On Ctrl+C, cancel the render loop first, then call `StopAsync()`.
- No `Thread.Sleep` in the render loop — use `PeriodicTimer` or `Task.Delay` with cancellation.

---

## Relationship to Aurora.Audio.Tests

`Aurora.Audio.App` and `Aurora.Audio.Tests` serve different purposes and must not substitute for each other:

| Concern | Tests | App |
|---------|-------|-----|
| Automated correctness | ✓ | ✗ |
| Regression protection | ✓ | ✗ |
| CI gate | ✓ | ✗ |
| Live signal observation | ✗ | ✓ |
| Threshold tuning | ✗ | ✓ |
| Real WASAPI capture | ✗ | ✓ |
| Detector diagnostics | ✗ | ✓ |
| Human judgment | ✗ | ✓ |

A parameter change that passes all tests but looks wrong in `Aurora.Audio.App` (e.g. phase jitter visible on a real track) is a signal to add a new regression test, not a reason to distrust the tests.

---

## Dependency Boundaries

`Aurora.Audio.App` depends on:

- `Aurora.Audio` (public API + optionally internal diagnostics via `InternalsVisibleTo`)

`Aurora.Audio.App` must not depend on:

- `Aurora.Show`
- `Aurora.Rig`
- `Aurora.Dmx`
- `Aurora.UI`
- NAudio directly for live capture (use `IAudioService` — the app is not an audio pipeline, it is a consumer)

**WAV replay exception:** `WavReplayMode` may use NAudio for WAV file decoding only, if `Aurora.Audio` does not expose a file-decode interface. Alternatively, WAV replay drives the pipeline through an internal `Aurora.Audio` replay adapter that accepts raw `float[]` frames. Either approach is acceptable; the goal is that `Aurora.Audio.App` never takes a WASAPI dependency and never reimplements audio analysis logic.

`Aurora.Audio.App` is not added to the Aurora solution's startup project list. It is a side tool, built and run independently.

---

## Non-Goals

`Aurora.Audio.App` is not:

- A production component — it is not deployed, not loaded by `Aurora.UI`, not part of the show runtime
- A visualiser — no graphical spectrum analyser, no waveform display, no WPF/WinUI window
- A DJ tool — no BPM tap tempo, no manual beat grid, no track library
- A lighting runtime — no DMX output, no fixture control, no RigIntent generation
- A fixture or rig configuration tool
- A permanent dependency — if it were deleted, Aurora would still build and run correctly
- A replacement for `Aurora.Audio.Tests` — it does not verify correctness; it supports human observation
- A benchmark or load test harness — use dedicated profiling tools for that

---

## Stage 1 note

Live hardware validation of capture, packet-timestamp semantics, availability and Start/Stop cycles is done by `Aurora.Audio.Bench live` (`semantics`, `service`, `cycles`, `tail`), not by this app. It plays quiet synthetic audio through the default output.
