# Aurora — Audio

## Purpose

Aurora.Audio owns audio capture and real-time signal analysis. It publishes `AudioSnapshot` at the audio frame rate (nominally ~86 Hz) for consumption by Aurora.Show via `ShowContext`.

Aurora.Audio does not:
- control fixtures
- know Party Phases or Vibes
- generate looks
- make show decisions
- guarantee musical structure

---

## Audio Role

Aurora.Audio provides real-time audio-derived signals for show modulation. It does not provide authoritative musical structure.

The Audio layer reliably extracts:
- overall and per-band energy levels with band ratios and energy trend
- transient and percussion hits (kick, snare, hi-hat, impact)
- silence and quiet state with duration
- beat pulse candidates with confidence and phase
- approximate BPM estimate with confidence and stability

The Audio layer does not guarantee:
- exact BPM
- downbeat detection
- bar or phrase boundaries
- song identity
- track position
- cue points

---

## Processing Model

Audio analysis runs in two independent paths on the audio thread (~86 Hz):

```text
Raw PCM (WASAPI loopback callback)
    │
    ├── Preprocessing
    │       float32 conversion, stereo → mono, resample, DC removal, HP filter
    │       → AudioFrame (windowed, mono, float32)
    │
    ├── Energy Path (FFT-based, per-frame)
    │       2048-bin FFT + magnitudes[]
    │       → SpectrumBands[64]   log-scaled visualization bins
    │       → EnergyState         named band summaries, band ratios, energy trend
    │       → LevelState          dBFS metering, clipping detection
    │       → TransientState      spectral flux vs previous frame
    │       → PercussionState?    kick/snare/hi-hat/impact classification (stateful)
    │       → QuietState          silence/quiet detection with duration
    │       → MusicEnergyState    section estimation (Silent/LowEnergy/Groove)
    │
    └── Rhythm Path (temporal, stateful, confidence-scored)
            OnsetDetector (shared onset signal for all detectors)
            │
            ├── Detector A: Bass-weighted onset IOI + PLL phase lock
            │       Primary beat pulse source. Strongest on clear kick/bass.
            │
            ├── Detector B: Onset envelope autocorrelation
            │       Finds periodicity in full-spectrum onset strength.
            │       Strongest during bass-light breakdowns and weak kick.
            │
            ├── Detector C: Energy envelope periodicity
            │       Finds periodicity in overall RMS energy.
            │       Strongest when no reliable onset events, only energy modulation.
            │
            └── RhythmFusionEngine
                    Confidence-weighted BPM average across A/B/C.
                    Agreement bonus, disagreement penalty, BPM anti-thrash gate.
                    Phase continuity preserved across detector transitions.
                    → BeatState    (IsBeat, BeatCount, Phase, BeatInBar)
                    → BpmState     (Bpm, Confidence, Stability, Source)
                    → RhythmReliability
```

### Energy Path

FFT is computed once per frame. All energy signals are derived from that single computation — no redundant processing. The Energy Path is always fully populated and always reliable.

`PercussionState` is part of the Energy Path but is stateful — kick/snare/hi-hat/impact classification requires adaptive thresholds built from recent history. It returns `null` during a short warmup window and when `IsSilent` is true.

### Rhythm Path

Rhythm detection requires a rolling window of past frames to find periodic patterns. It is inherently uncertain on live DJ mixes where:
- two tracks play simultaneously during transitions
- tempo drifts on live recordings
- effects and filters obscure the rhythmic signal

**OnsetDetector** runs first and is shared — it computes spectral flux, bass flux, and onset events from the FFT magnitudes once per frame. All rhythm detectors consume these signals; none has independent access to raw audio.

**Rhythm detectors** each produce a `(bpm, confidence)` estimate independently. Detector algorithms are internal implementation decisions — the spec does not prescribe them. What matters is the contract: each detector receives the shared onset signals and returns a confidence-weighted BPM candidate.

The **Fusion Layer** combines detector outputs using weighted averaging, promoting confidence when detectors agree and demoting when they disagree. It favours **stability over precision** — a slightly imprecise but stable estimate is more useful for lighting than a jittery accurate one.

Current detector inventory:
- **Detector A** — bass-weighted onset IOI + PLL. Primary beat pulse source. Strongest on clear kick/bass EDM. Unlocked→Candidate→Locked state machine.
- **Detector B** — onset envelope autocorrelation. Finds periodicity in the full-spectrum onset strength signal. Strongest during bass-light sections where Detector A has no bass onsets to work with.
- **Detector C** — energy envelope periodicity. Finds periodicity in overall RMS energy. Useful during synth-only breakdowns with no onset events at all.

All three run in parallel on every frame. `RhythmFusionEngine` combines their outputs. Maximum 5–7 detectors total — proliferation is an anti-pattern.

The parallel detector architecture is an internal implementation detail of `IAudioService`. The number of detectors, their algorithms, and fusion weights are tunable without changing the public contract.

**Detail specs** (for implementors):
- `Specs/Audio/01-Architecture.md` — component map, data flow, threading model
- `Specs/Audio/02-EnergyPath.md` — EnergyAnalyser, QuietTracker, PercussionDetector, EnergyEstimator
- `Specs/Audio/03-RhythmPath.md` — OnsetDetector, BeatTracker, and RhythmFusionEngine
- `Specs/Audio/04-Verification.md` — test strategy, invariants, acceptance criteria
- `Specs/Audio/05-Models.md` — authoritative C# type definitions for all public types
- `Specs/Audio/08-Stage0-Baseline.md` — Stage 0 measurement tooling and the measured baseline of this pipeline (supersedes assumptions in the other specs where they differ)

---

## Quiet Model

Silence and quiet are first-class signals, not edge cases.

`QuietState` is derived from the Energy Path and is always populated. Aurora.Show must check `QuietState` before evaluating any transition trigger — quiet suppresses transitions and drives lights toward dark or held state.

```text
QuietState.IsSilent    near-zero signal — no music present
QuietState.IsQuiet     music present but very low energy — breakdown, intro, outro
QuietState.Duration    seconds in current quiet/silent state
```

`Duration` prevents Aurora from reacting to brief dips between beats. Show profiles define how long a quiet period must last before Aurora responds.

---

## AudioSnapshot

`AudioSnapshot` is an immutable record published by `IAudioService` each audio frame via `Volatile.Write`. Consumers read via `Volatile.Read` — no lock required.

`AudioSnapshot` is a **reference type** (`sealed record`). `Volatile.Write` stores a single pointer — no struct copy, no tearing risk.

```csharp
public sealed record AudioSnapshot
{
    public DateTimeOffset CapturedAt { get; init; }
    public long           FrameId   { get; init; }
    // Monotonic counter, resets to 0 on StartAsync().

    public Guid       SessionId { get; init; }
    // New Guid on each StartAsync(). Consumers reset derived state when SessionId changes.

    public FrameFlags Flags { get; init; }
    // Silence / Clipped / Warmup — check before acting on spectral or beat data.

    public LevelState   Level   { get; init; }
    public EnergyState  Energy  { get; init; }
    public QuietState   Quiet   { get; init; }
    public RhythmState  Rhythm  { get; init; }
    public QualityState Quality { get; init; }
}
```

Full C# type definitions: `Specs/Audio/05-Models.md`.

### EnergyState (summary)

```csharp
public readonly record struct EnergyState
{
    public SpectrumBands    Spectrum  { get; init; }  // 64 log-scaled [0..1], 20 Hz – 20 kHz
    public float Overall  { get; init; }
    public float SubBass  { get; init; }   // 20–60 Hz
    public float Bass     { get; init; }   // 60–250 Hz
    public float LowMid   { get; init; }   // 250–500 Hz
    public float Mid      { get; init; }   // 500–2 kHz
    public float HighMid  { get; init; }   // 2–4 kHz
    public float High     { get; init; }   // 4–8 kHz
    public float Air      { get; init; }   // 8–16 kHz
    public float BassRatio   { get; init; }   // fraction of total energy in bass region
    public float MidRatio    { get; init; }   // fraction of total energy in mid region
    public float HighRatio   { get; init; }   // fraction of total energy in high region
    public float EnergyDelta { get; init; }   // short-term vs long-term energy [-1..1]
    public MusicEnergyState Section           { get; init; }
    public float            SectionConfidence { get; init; }
    public TransientState   Transient         { get; init; }
    public PercussionState? Percussion        { get; init; }
}
```

### QuietState (summary)

```csharp
public readonly record struct QuietState
{
    public bool  IsSilent  { get; init; }
    public bool  IsQuiet   { get; init; }
    public float Intensity { get; init; }  // [0..1] overall loudness
    public float Duration  { get; init; }  // seconds in current quiet/silent state
}
```

### RhythmState (summary)

```csharp
public readonly record struct RhythmState
{
    public BeatState         Beat        { get; init; }
    public BpmState          Bpm         { get; init; }
    public RhythmReliability Reliability { get; init; }
}
```

### BeatState (summary)

```csharp
public readonly record struct BeatState
{
    public bool  IsBeat       { get; init; }
    public long  BeatCount    { get; init; }  // monotonic counter
    public float Confidence   { get; init; }
    public float Stability    { get; init; }
    public float Phase        { get; init; }  // [0..1) smooth position within beat interval
    public int   BeatInBar    { get; init; }  // 1–4
    public bool  IsBarBoundary { get; init; }
}
```

### BpmState (summary)

```csharp
public readonly record struct BpmState
{
    public float     Bpm        { get; init; }
    public float     Confidence { get; init; }
    public float     Stability  { get; init; }
    public BpmSource Source     { get; init; }
}
```

### RhythmReliability

```csharp
public enum RhythmReliability
{
    None,           // no usable rhythm signal — use energy fallback
    TransientOnly,  // energy hits detectable, no reliable beat timing
    Approximate,    // beat detected, low confidence — short effects only
    Stable          // beat and BPM consistent — safe for transition triggering
}
```

---

## IAudioService

`IAudioService` is the public surface of Aurora.Audio.

```csharp
public interface IAudioService
{
    AudioSnapshot? Latest { get; }
    // Latest published snapshot. Null until first frame is produced.
    // Read via Volatile.Read semantics — no lock required.

    AudioStatus Status { get; }
    // Operator-facing health summary.

    IAudioEventBus Events { get; }
    // Push-based typed events: BeatEvent, KickEvent, SilenceStartedEvent, etc.
    // Dispatched from a background thread — never blocks audio analysis.

    Task StartAsync();
    Task StopAsync();
}
```

Aurora.UI reads `Latest` on the UI thread each tick to assemble `ShowContext`. The audio thread writes via `Volatile.Write` at ~86 Hz independently. The event bus provides push delivery for consumers that prefer events over polling.

**Aurora.Show must not depend on `IAudioEventBus` for correctness.** Show consumes `AudioSnapshot` exclusively via `ShowContext`. The event bus is for diagnostics, UI display, and convenience — it is not a second control path. A Show implementation that would break if events were delayed, dropped, or disabled is incorrect.

---

## Design Consequences for Aurora.Show

Aurora.Show must treat all rhythm signals as advisory:

- Check `QuietState` first — quiet suppresses all transition triggers
- Check `FrameFlags` — `Silence` and `Warmup` frames have unreliable spectral data
- Read `RhythmState.Reliability` before using beat or BPM signals
- Use `BeatState.BeatCount` delta to detect beats — never poll `IsBeat` directly
- Use `BeatState.Phase` for continuous animation between beats
- Use `BeatState.IsBarBoundary` for bar-level transitions
- `RhythmReliability.None` or `TransientOnly` → fall back to energy signals
- Energy signals weak → fall back to timer
- Timer is the last resort, not the first fallback

```text
Quiet / Silent
    → suppress transitions, fade toward dark

RhythmReliability.Stable
    → TransitionEngine uses beat/BPM/phase signals

RhythmReliability.Approximate or TransientOnly
    → TransitionEngine uses Energy signals
      (transients, bass hits, energy rises)

Energy signals weak
    → TransitionEngine uses Timer
```

Aurora.Show must remain fully functional when `ShowContext.Audio` is null or when `RhythmReliability` is `None`. Timer-driven show evolution is always the baseline.

---

## Non-Goals

Aurora.Audio is not a music information retrieval system, a song recognition service, a BPM tap tempo handler, or a Rekordbox integration layer.

External BPM sources (MIDI Clock, Rekordbox XML, external link tools) are not part of the V1 architecture. If added in future, they feed into `IAudioService` as additional `BpmSource` values — Aurora.Show never knows the source.
