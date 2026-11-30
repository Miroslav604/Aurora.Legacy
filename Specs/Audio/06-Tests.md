# Aurora.Audio — Test Project

Role, structure, and philosophy of `Aurora.Audio.Tests`. This file complements `04-Verification.md` — it does not duplicate it. `04-Verification.md` owns the named test cases and acceptance criteria. This file owns the project structure, testing philosophy, and non-goals.

---

## Purpose

`Aurora.Audio.Tests` verifies the correctness, invariants, deterministic behaviour, and regression protection of the Aurora.Audio DSP pipeline. It is the primary automated quality gate before any downstream layer (Show, Rig, DMX, UI) can rely on Aurora.Audio's outputs.

---

## Stage 0 tooling (replay, benchmark, characterisation)

`Aurora.Audio.Bench` (a console tool, not shipped) replays synthetic signals and WAV files through the production
`AudioPipeline` with simulated capture packets and a virtual clock, scores the result against ground truth, simulates
30/44 Hz consumers, and probes WASAPI loopback. `Aurora.Audio.Tests/Stage0/` holds its tests, including the
*characterisation* tests (trait `Stage0=Characterization`) that pin the currently defective behaviour found in the
audit so that a fix flips them deliberately. These supplement, and do not replace, the deterministic unit tests below.
Method, commands, results and findings: `Specs/Audio/08-Stage0-Baseline.md`.

---

## Test Project Role

`Aurora.Audio.Tests` is a **deterministic automated test suite**, not a live tuning environment. Tuning and live observation belong in `Aurora.Audio.App` (see `07-App.md`).

The test suite verifies:

- **Model invariants** — all public snapshot types honour their documented contracts (clamping, monotonicity, non-null guarantees)
- **Component behaviour** — each Processing component produces correct outputs for known synthetic inputs
- **Detector behaviour** — Detector A/B/C confidence, BPM estimates, warmup gating, and silence gating
- **Fusion behaviour** — `RhythmFusionEngine` agreement/disagreement handling, BPM thrash prevention, phase continuity, maturity ramp-in
- **Integration pipeline behaviour** — all components wired together produce coherent snapshots
- **Restart and session behaviour** — `FrameId` resets, `SessionId` changes, `BeatCount` resets on new session
- **Event bus safety** — events fire on expected frames, dropped-event counter increments under back-pressure, handlers do not block
- **Allocation hot-path** — where practical, assert that the per-frame path does not allocate beyond the documented bounded allocations (`AudioSnapshot` reference + value-type payloads)

---

## Project Structure

```
Aurora.Audio.Tests/
    GlobalUsings.cs                     ← global using Xunit; FluentAssertions;
                                           Aurora.Audio; Aurora.Audio.Processing;

    Helpers/
        SignalFactory.cs                ← Silence(), Sine(), Impulse(), PeriodicKickFrames()
        FrameBuilder.cs                 ← builds BeatFrame sequences from synthetic signals
        SnapshotAssertions.cs           ← custom FluentAssertions extensions for tolerances

    TestData/
        README.md                       ← naming convention, duration limit, source docs
        (WAV fixtures added here later — see Test Data section)

    EnergyAnalyserTests.cs
    LevelMeterTests.cs
    QuietTrackerTests.cs
    EnergyEstimatorTests.cs
    OnsetDetectorTests.cs
    BeatTrackerTests.cs
    OnsetEnvelopeAutocorrelatorTests.cs
    EnergyPeriodicityDetectorTests.cs
    RhythmFusionEngineTests.cs
    PercussionDetectorTests.cs
    AudioSnapshotStoreTests.cs
    AudioEventBusTests.cs
    IntegrationTests.cs
```

One test file per Processing component. Helper types live in `Helpers/` — not copied across test files.

---

## Test Principles

**Time is always simulated.**
No test uses `Thread.Sleep`. All timing is driven by `DateTimeOffset` parameters and `deltaSeconds` arguments. Components must accept externally provided timestamps — they must not call `DateTimeOffset.UtcNow` internally.

*Stage 1 exception.* `Stage1/ServiceLifecycleTests` drive the real `AudioService` threads with a fake packet source in real time (short, bounded waits) because thread lifecycle, recovery and watchdog behaviour cannot be simulated; everything else in `Stage1/` runs on a virtual `ManualClock`. Stage 1 tests: `AudioClockTests`, `IngestTests`, `EventJournalTests`, `TimelineTests`, `ReplayConsumerTests`, `CompatibilityTests`, `ServiceLifecycleTests`; benchmark tooling in `Aurora.Audio.Bench` (`stage1`, `s1compat`, `s1grid`, `live`). Known-limitation characterization tests are named `KnownLimitation_*` and must be flipped, not deleted, when the rhythm algorithms are replaced.

**Inputs are deterministic.**
Tests use synthetic signals (`Silence`, `Sine`, `Impulse`, `PeriodicKickFrames`) or short documented WAV fixtures. Random inputs are not used — if a failure is observed under random input, reproduce it with a fixed seed and add a named regression test.

**Assertions use tolerances for DSP values.**
BPM assertions use ±5 BPM or wider. Phase assertions use ±0.05. Confidence assertions use ±0.05 when checking a range, exact equality only when checking `0` or `1`. FluentAssertions `BeApproximately()` is preferred over `==` for all floats.

**Test public outputs, not private state.**
No test reaches into a Processing component's private fields via reflection or `InternalsVisibleTo`. Correctness is verified through the component's public (or internal-but-accessible) API outputs. Internal state that produces the right output is the implementation's concern.

**Failure of detector confidence is valid behaviour.**
If `BeatTracker` returns `RhythmReliability.None` on a sparse-onset input, that is correct behaviour, not a test failure. Tests for detectors assert what the output *should be* for a given input — including expected low-confidence or inactive states.

**Synthetic signals are primary; WAV fixtures are for regression.**
Invariant tests and behavioural tests use fully synthetic inputs so failures are immediately reproducible without audio hardware. WAV fixtures are reserved for regression tests that protect against real-world edge cases discovered during live tuning.

**Prefer narrow, single-assertion tests.**
Each `[Fact]` tests one claim. Multi-assertion tests are acceptable for pipeline integration tests where setting up the state is expensive, but energy path and rhythm path component tests should be narrow.

---

## Test Data

### Synthetic signals (primary)

Defined in `Helpers/SignalFactory.cs`. Available everywhere:

```csharp
static float[] Silence(int length = 2048)
static float[] Sine(float freq, int length, int sampleRate = 44100)
static float[] Impulse(int position, int length = 2048)
static IEnumerable<float[]> PeriodicKickFrames(float bpm, int frameCount,
    int sampleRate = 44100, int frameSize = 512)
static DateTimeOffset FrameTime(int frameIndex, int hopSize = 512, int sampleRate = 44100)
```

### WAV fixtures (future, regression only)

When a real-world failure is observed and reproduced:

1. Extract the shortest possible clip (≤ 30 s) that demonstrates the failure
2. Store under `TestData/<descriptor>_<bpm>bpm_<duration>s.wav`
3. Add a `README.md` entry: file name, source (e.g. "loopback recording, track genre"), what failure it reproduces, date added
4. Write a regression test that asserts the **failure no longer occurs** — not exact output values
5. Do not commit copyrighted audio. Synthetic recreations of the problematic signal shape are preferred.

Fixture files are kept short to avoid bloating the repo. No full tracks.

---

## AudioSnapshotStore Tests

`AudioSnapshotStore` wraps `Volatile.Write` / `Volatile.Read`. Tests verify:

```csharp
[Fact] Store_InitialState_ReturnsNull()
// Before any write, Latest == null

[Fact] Store_AfterWrite_ReturnsSnapshot()
// Write snapshot → Latest is same reference

[Fact] Store_SecondWrite_ReturnsLatest()
// Write A, write B → Latest == B (not A)

[Fact] Store_WriteFromOneThread_ReadFromAnother_NeverTears()
// Stress test: writer thread publishes incrementing FrameId at high rate
// Reader thread reads Latest repeatedly
// → FrameId values read are always monotonically increasing (no tearing)
// → Run for 500 ms, assert no assertion failures
```

The tearing test is the only test that uses real threads; all other tests are single-threaded.

---

## AudioEventBus Tests

```csharp
[Fact] EventBus_Subscribe_ReceivesPublishedEvent()
// Subscribe handler → publish event → handler called with correct payload

[Fact] EventBus_Unsubscribe_NoLongerReceivesEvents()
// Subscribe → unsubscribe → publish → handler NOT called

[Fact] EventBus_MultipleSubscribers_AllReceive()
// Two handlers subscribed → publish one event → both called

[Fact] EventBus_SlowSubscriber_DroppedEventCountIncrements()
// Fill dispatch channel capacity → DroppedEventCount > 0
// → does not throw, does not block publisher

[Fact] EventBus_PublishAfterDispose_DoesNotThrow()
// Dispose the bus → publish → no exception (silent drop)

[Fact] EventBus_HandlerException_DoesNotPropagateToPublisher()
// Handler throws → publisher thread continues unaffected
// → subsequent events still delivered to other subscribers
```

---

## Acceptance Criteria

See `04-Verification.md` for the full named test list and per-component acceptance criteria. The project-level criteria are:

- [ ] `dotnet test Aurora.Audio.Tests` passes with 0 failures
- [ ] All invariant tests pass for all 10 Processing components
- [ ] The four named pipeline acceptance tests pass (see `04-Verification.md`)
- [ ] `dotnet build Aurora.Audio.Tests` produces 0 errors, 0 warnings
- [ ] No test uses `Thread.Sleep` (except the `AudioSnapshotStore` tearing stress test, which uses real threads but not sleep)
- [ ] No test asserts on internal component state — only public/internal-API outputs
- [ ] WAV fixtures in `TestData/` each have a `README.md` entry

---

## Non-Goals

`Aurora.Audio.Tests` is not:

- A realtime visualiser or live signal monitor
- A tuning console — use `Aurora.Audio.App` for threshold tuning
- A replacement for `Aurora.Audio.App` — human observation is a different activity from automated assertion
- An offline music analysis suite — no genre classification, no batch BPM analysis
- A subjective lighting quality validator — "the lights looked good" is not a test assertion
- A test for NAudio, FluentAssertions, or .NET internals
