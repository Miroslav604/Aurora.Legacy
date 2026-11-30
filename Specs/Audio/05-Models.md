# Aurora.Audio — Data Models

> **Source of truth.** All public C# type contracts for Aurora.Audio live here. Other spec files reference these definitions; they do not redefine them. Conflicts between other files and this file are resolved in favour of this file.

---

## Design Rules

- `AudioSnapshot` is a **reference type** (`sealed record`). Published via `Volatile.Write(ref _latest, snapshot)`, read via `Volatile.Read(ref _latest)`. A reference type makes the write/read a single atomic pointer swap — no struct copy, no tearing risk regardless of struct size.
- All payload types nested inside `AudioSnapshot` are `readonly record struct` — value types, no heap allocation.
- `SpectrumBands` uses a C# 12 `InlineArray[64]` — stack-allocated, zero heap allocation per snapshot.
- Mutable `float[]` arrays are never exposed in public types. Internal analysis modules use pre-allocated `float[]` buffers; values are copied into the inline array at publish time.
- Energy signals use linear `[0..1]` scale throughout. `LevelState` uses dBFS for metering — these are different concerns.
- All processing components use bounded rolling windows. No component accumulates unbounded history. Internal buffer sizes are fixed at construction time and do not grow at runtime.

---

## AudioSnapshot

```csharp
public sealed record AudioSnapshot
{
    public DateTimeOffset CapturedAt { get; init; }
    // Stage 1: wall-clock projection of AudioTime (the hop end on the device timeline). Compatibility only —
    // musical consumers should use AudioTime (monotonic). See 09-Stage1-Foundation.md.

    public long FrameId { get; init; }
    // Monotonic counter. Increments by 1 each frame. Resets to 0 on StartAsync().

    public Guid SessionId { get; init; }
    // New Guid on each StartAsync(). Consumers must reset derived state when SessionId changes.

    public FrameFlags Flags { get; init; }
    // Check before acting: Silence frames have noise-floor spectral shape;
    // Clipped frames have distorted spectral shape; Warmup frames have unreliable beat data.

    public LevelState   Level   { get; init; }
    public EnergyState  Energy  { get; init; }
    public QuietState   Quiet   { get; init; }
    public RhythmState  Rhythm  { get; init; }
    public QualityState Quality { get; init; }
}
```

---

## FrameFlags

```csharp
[Flags]
public enum FrameFlags
{
    None    = 0,
    Silence = 1,   // Level below silence threshold. Spectral shape is noise floor.
    Clipped = 2,   // |sample| > 1.0 detected. Spectral shape is distorted.
    Warmup  = 4    // First 16 frames after StartAsync(). Beat and spectral data unreliable.
}
```

---

## LevelState

Owns dBFS metering and clipping detection. Do not duplicate these fields elsewhere in the snapshot.

```csharp
public readonly record struct LevelState
{
    public float RmsDb     { get; init; }   // dBFS; current frame RMS. True silence ≈ -96 dBFS; music ≈ -20 to -6 dBFS.
    public float PeakDb    { get; init; }   // dBFS; current frame peak sample.
    public bool  IsClipping { get; init; }  // true when any |sample| > 1.0 in this frame.
}
```

---

## EnergyState

```csharp
public readonly record struct EnergyState
{
    public SpectrumBands Spectrum { get; init; }
    // 64 log-scaled frequency magnitudes [0..1], 20 Hz – 20 kHz.
    // Fixed-size value type (InlineArray) — no heap allocation per snapshot.

    // Named band RMS energy [0..1]
    public float Overall  { get; init; }   // full-spectrum RMS
    public float SubBass  { get; init; }   // 20–60 Hz
    public float Bass     { get; init; }   // 60–250 Hz
    public float LowMid   { get; init; }   // 250–500 Hz
    public float Mid      { get; init; }   // 500–2 kHz
    public float HighMid  { get; init; }   // 2–4 kHz
    public float High     { get; init; }   // 4–8 kHz
    public float Air      { get; init; }   // 8–16 kHz

    // Band ratios [0..1] — fraction of total energy in each region.
    // Useful for lighting code without requiring manual ratio computation.
    // BassRatio + MidRatio + HighRatio ≈ 1.0 (normalised against full-spectrum energy).
    public float BassRatio  { get; init; }  // (SubBass + Bass) share of total
    public float MidRatio   { get; init; }  // (LowMid + Mid + HighMid) share of total
    public float HighRatio  { get; init; }  // (High + Air) share of total

    // Energy trend: positive = currently louder than recent baseline, negative = quieter.
    // Derived from short-term (~200 ms) vs long-term (~8 s) energy tracking.
    // Range [-1..1]; clamped.
    public float EnergyDelta { get; init; }

    // Slow energy envelope — EMA over ~20 s timescale.
    // Reflects sustained intensity: loud sustained sections stay high; breakdowns
    // gradually decay. Used by Stage/Color engines to drive large-scale room changes
    // (stage fullness, palette saturation pressure) without reacting to individual beats.
    // Range [0..1].
    public float EnergySlow { get; init; }

    // Section estimation — heuristic; gate on SectionConfidence before acting.
    // Classifies Unknown, Silent, LowEnergy, and Groove only.
    // Aurora.Audio does not classify musical structure (builds, drops, breakdowns) —
    // compose EnergyDelta, BassRatio, Transient, and Percussion in Aurora.Show instead.
    public MusicEnergyState Section           { get; init; }
    public float            SectionConfidence { get; init; }  // [0..1]

    public TransientState   Transient   { get; init; }
    public PercussionState? Percussion  { get; init; }
    // Null during warmup (first 16 frames) and when isSilent is true.
}
```

---

## SpectrumBands

```csharp
[System.Runtime.CompilerServices.InlineArray(64)]
public struct SpectrumBands
{
    private float _element0;
    // 64 log-scaled magnitudes [0..1], 20 Hz – 20 kHz. Stack-allocated — zero heap allocation.
}
```

---

## TransientState

```csharp
public readonly record struct TransientState
{
    public bool  IsHit    { get; init; }
    public float Strength { get; init; }  // [0..1]
}
```

---

## PercussionState

```csharp
public readonly record struct PercussionState
{
    // Smoothed strengths [0..1] — continuous; updated every frame via asymmetric envelope.
    // Fast attack (~5 ms), per-type decay. Use for continuous intensity modulation.
    public float KickStrength   { get; init; }
    public float SnareStrength  { get; init; }
    public float HiHatStrength  { get; init; }
    public float ImpactStrength { get; init; }  // broadband transient: crash cymbal, drop hit

    // Onset booleans — true only on the single frame where detection fired.
    // Use for precise beat-frame responses (flash, snap, pulse).
    public bool IsKick   { get; init; }
    public bool IsSnare  { get; init; }
    public bool IsHiHat  { get; init; }
    public bool IsImpact { get; init; }

    // Onset density — onsets per second over a trailing 2-second window.
    // KickDensity and HiHatDensity are particularly useful for driving movement speed.
    public float KickDensity  { get; init; }
    public float SnareDensity { get; init; }
    public float HiHatDensity { get; init; }

    public float Confidence { get; init; }  // [0..1] overall classification confidence
}
```

---

## QuietState

```csharp
public readonly record struct QuietState
{
    public bool  IsSilent  { get; init; }
    // Near-zero signal — no music present.

    public bool  IsQuiet   { get; init; }
    // Music present but very low energy — breakdown, intro, outro.

    public float Intensity { get; init; }
    // [0..1] overall perceived loudness of current frame. Raw Overall value, no transformation.

    public float Duration  { get; init; }
    // Seconds spent continuously in the current quiet/silent state.
    // Resets to 0 when energy returns above quiet threshold.
}
```

---

## RhythmState

```csharp
public readonly record struct RhythmState
{
    public BeatState         Beat        { get; init; }
    public BpmState          Bpm         { get; init; }
    public RhythmReliability Reliability { get; init; }
    // Top-level policy signal for Aurora.Show. Read Reliability first — avoids
    // interpreting multiple confidence floats independently.

    public TempoState Tempo { get; init; }
    // Coarse lock-quality state for Aurora.Show policy decisions.
    // Derived from Reliability + BPM stability. Use when a boolean "is the clock
    // trustworthy?" is more useful than reading Reliability + Confidence separately.

    // Per-detector diagnostics — raw outputs before fusion.
    // Aurora.Show must not act on individual detectors. Read Beat/Bpm/Reliability instead.
    // These are exposed for operator dashboards and debugging only.
    public RhythmDetectorState DetectorA { get; init; }  // BeatTracker PLL
    public RhythmDetectorState DetectorB { get; init; }  // OnsetEnvelopeAutocorrelator
    public RhythmDetectorState DetectorC { get; init; }  // EnergyPeriodicityDetector
}
```

---

## TempoState

Coarse lock-quality classification derived from fused confidence and BPM stability. Consumed by `TransitionEngine` and `MotionEngine` to decide whether bar/phrase timing is trustworthy enough for quantized transitions.

`TempoState` does **not** reflect any single detector's internal lock state. It reflects the aggregate picture: how confident and stable is the fused rhythm output right now? This means `TempoState.Locked` can be reached even when Detector A's PLL has not fully locked — if Detectors B and C provide high-confidence corroboration, the fused output is trustworthy enough for lighting purposes.

```csharp
public enum TempoState
{
    Unlocked,   // Fused confidence too low for beat-driven effects — timer fallback only
    Locking,    // BPM acquiring — beat pulses usable, bar counting unreliable
    Locked,     // BPM stable and confident — bar and phrase boundaries are trustworthy
    Unstable,   // Was locked but confidence dropped — hold bar clock, avoid new transitions
}
```

**Thresholds (derived in `RhythmFusionEngine`):**

| State | Condition |
|---|---|
| Unlocked | `fusedConfidence < 0.30` |
| Locking | `fusedConfidence ≥ 0.30` but not yet Locked |
| Locked | `fusedConfidence ≥ 0.60` AND `fusedStability ≥ 0.65` |
| Unstable | Was Locked; confidence or stability dropped below threshold — held up to 4s before reverting to Locking |

**Relationship to bar counting:** `BarIndex`, `BeatInBar`, and phrase indices are valid whenever `TempoState` is `Locked` or `Unstable`. They freeze (stop incrementing) when `TempoState` is `Locking` or `Unlocked`. Beat pulses (`IsBeat`) continue to fire from Detector A regardless of `TempoState` — `TempoState` only gates whether the *bar clock* is trustworthy, not whether individual beats are detected.

---

## RhythmDetectorState

Raw output from one rhythm detector before fusion. Exposed in `RhythmState` for diagnostics and operator dashboard display. `Aurora.Show` must not act on these directly — use `Beat`, `Bpm`, and `Reliability` instead.

```csharp
public readonly record struct RhythmDetectorState
{
    public float Bpm        { get; init; }  // BPM candidate, or 0 when inactive
    public float Confidence { get; init; }  // [0..1]; values below 0.40 do not qualify for fusion corroboration
    public bool  IsActive   { get; init; }  // true once warmup cleared and a valid estimate exists
}
```

---

## BeatState

```csharp
public readonly record struct BeatState
{
    public bool  IsBeat    { get; init; }
    // True only on the single frame where the beat was detected.

    public long  BeatCount { get; init; }
    // Monotonic counter. Increments on each confirmed beat pulse.
    // Resets to 0 on StartAsync() (new SessionId). Never decrements.
    // Compare deltas between polls to detect missed beats — avoids temporal
    // aliasing when Show polls at 30 Hz while audio runs at 86 Hz.

    public float Confidence { get; init; }  // [0..1] was this beat pulse likely real?
    public float Stability  { get; init; }  // [0..1] are beat pulses arriving consistently?

    public float Phase { get; init; }
    // [0..1) smooth position within the current beat interval.
    // 0.0 = beat just fired; 0.5 = halfway to next beat; approaches 1.0 before next beat.
    // 0 only when no rhythm estimate is active (all detectors inactive/stale).
    // Otherwise may be held and advanced by RhythmFusionEngine even without live beat
    // events — e.g. when Detector A has lost lock but B or C remain confident.
    // Use for continuous animation tied to beat position; check RhythmReliability
    // before using Phase for beat-triggered transitions.

    // Bar position — simple 4/4 beat counting.
    // Valid when RhythmReliability is Approximate or Stable.
    public int  BeatInBar     { get; init; }  // 1–4; 1 = bar boundary
    public bool IsBarBoundary { get; init; }  // true on beat 1 of each bar

    // Music clock — cumulative counters since tracking started (or last reset).
    // Reset to 0 when Detector A loses lock (Unlocked state).
    // Valid when RhythmReliability is Approximate or Stable.
    public int BarIndex     { get; init; }  // bars counted since tracking started
    public int Phrase4Index { get; init; }  // BarIndex / 4 — increments every 4 bars
    public int Phrase8Index { get; init; }  // BarIndex / 8 — increments every 8 bars
    public int Phrase16Index { get; init; } // BarIndex / 16 — increments every 16 bars
}
```

---

## BpmState

```csharp
public readonly record struct BpmState
{
    public float Bpm        { get; init; }   // 0 = unknown; [MinBpm, MaxBpm] when Candidate or Locked
    public float Confidence { get; init; }   // [0..1] is the BPM estimate believable?
    public float Stability  { get; init; }   // [0..1] has BPM remained stable over time?
    public bool  IsActive   { get; init; }   // true when at least one detector is contributing a valid estimate
}
```

---

## RhythmReliability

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

## MusicEnergyState

```csharp
public enum MusicEnergyState
{
    Unknown   = 0,  // not yet classified — pipeline warmup or no signal
    Silent    = 1,  // FrameFlags.Silence is set; no meaningful energy
    LowEnergy = 2,  // audible but quiet — breakdown, intro, outro
    Groove    = 3,  // consistent mid-energy; music playing at dance-floor level
}
```

Aurora.Audio deliberately does not classify musical structure (builds, drops, breakdowns). Section classification requires genre-specific threshold tuning that does not generalise reliably. Drop and build responses belong in Aurora.Show — compose `EnergyDelta`, `BassRatio`, `Transient`, and `Percussion` signals through `TransitionProfile.MusicSettings`.

---

## QualityState

```csharp
public readonly record struct QualityState
{
    public float SignalQuality    { get; init; }
    // [0..1] overall trust score for all snapshot signals.
    // Penalised by clipping, silence, warmup frames, and low SNR.

    public float RhythmConfidence { get; init; }
    // [0..1] aggregate rhythm confidence from RhythmFusionEngine.
    // Mirrors fused confidence — normally equal to RhythmState.Beat.Confidence and
    // RhythmState.Bpm.Confidence, which are themselves the fusion output.
    // Aurora.Show should prefer RhythmState.Reliability for policy decisions;
    // QualityState.RhythmConfidence is for diagnostics and UI display.
}
```

---

## Stage 1 additions

`AudioSnapshot` gained `Epoch`, `AudioTime`, `ProducedAt`, `Availability`; `FrameFlags` gained `Synthetic` (8) and `DeviceSilent` (16); `AudioStatus` gained `Availability`, `SilenceSource`, `Epoch`, `SampleRate`, `RecoveryAttempts`, `LastFault`, `PacketsAccepted`, `PacketsDropped`, `SyntheticSeconds`, `OverlapSamplesTrimmed`, `ClockSource`, `ClockDriftPpm`, `ClockResidualMicros`, `StampLeadSeconds`, `UsesDeviceTimestamps`. New public types: `AudioTime`, `IMonotonicClock`, `AudioAvailability`, `SilenceSource`, `ClockSource`, `AudioEvent`/`IAudioEventStream`/`AudioEventCursor`, `BeatGrid`, `MusicalPosition`, `BeatCursor`, `BeatCrossing`, `IAudioTimeline`. Definitions and semantics: `09-Stage1-Foundation.md`. Nothing was removed.

## AudioStatus

Operator-facing health summary exposed on `IAudioService`. Not part of `AudioSnapshot`.

```csharp
public sealed record AudioStatus
{
    public bool    IsRunning          { get; init; }
    public bool    IsConnected        { get; init; }
    public string? DeviceName         { get; init; }
    public float   CurrentBpm         { get; init; }  // mirrors RhythmState.Bpm.Bpm; 0 if unknown
    public float   SignalQuality      { get; init; }  // mirrors QualityState.SignalQuality
    public long    DroppedEventCount  { get; init; }  // cumulative event bus drops since last StartAsync
}
```

---

## Event Types

All events implement `IAudioEvent`. Timestamps use the audio-callback-derived capture time, not dispatch time.

```csharp
public interface IAudioEvent
{
    DateTimeOffset CapturedAt { get; }
}

// ── Beat events ─────────────────────────────────────────────────────────────

public sealed record BeatEvent(
    DateTimeOffset CapturedAt,
    float Bpm,
    float Confidence,
    float Phase,
    int   BeatInBar,
    bool  IsBarBoundary
) : IAudioEvent;

public sealed record BpmChangedEvent(
    DateTimeOffset CapturedAt,
    float PreviousBpm,
    float NewBpm
) : IAudioEvent;

public sealed record BarEvent(
    DateTimeOffset CapturedAt,
    int BarIndex   // bars counted since tracking started
) : IAudioEvent;

// ── Percussion events ────────────────────────────────────────────────────────

public sealed record KickEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

public sealed record SnareEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

public sealed record HatEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

public sealed record ImpactEvent(
    DateTimeOffset CapturedAt,
    float Strength
) : IAudioEvent;

// ── Energy events ─────────────────────────────────────────────────────────────

public sealed record EnergyStateChangedEvent(
    DateTimeOffset  CapturedAt,
    MusicEnergyState PreviousState,
    MusicEnergyState NewState,
    float           SectionConfidence
) : IAudioEvent;

// ── Silence events ────────────────────────────────────────────────────────────

public sealed record SilenceStartedEvent(
    DateTimeOffset CapturedAt
) : IAudioEvent;

public sealed record SilenceEndedEvent(
    DateTimeOffset CapturedAt,
    float          SilenceDuration   // seconds of silence that just ended
) : IAudioEvent;
```

---

## IAudioEventBus

Consumer-facing subscription interface. Events are dispatched from the capture thread via a background channel — handlers do not block audio analysis.

```csharp
public interface IAudioEventBus
{
    void Subscribe<T>(Action<T> handler) where T : IAudioEvent;
    void Unsubscribe<T>(Action<T> handler) where T : IAudioEvent;

    long DroppedEventCount { get; }
    // Increments when the dispatch queue is full. Indicates a slow subscriber.
}
```

Handlers are called on a background dispatch thread, not the capture thread. Keep handlers short. If a handler needs to marshal to the UI thread, use `DispatcherQueue.TryEnqueue` inside the handler.

`IAudioEventPublisher` (internal) is the write side used by `AudioService`. Consumers only ever see `IAudioEventBus`.
