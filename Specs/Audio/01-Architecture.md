# Aurora.Audio — Architecture

Internal architecture spec. The public contract is in `Specs/04-Audio.md`. Type definitions are in `Specs/Audio/05-Models.md`. This spec tells implementors how the project is structured, what each component owns, and how data flows.

---

> **Stage 1 update (capture, timing, synchronisation).** Capture, time and availability are specified in `09-Stage1-Foundation.md`, which supersedes this file wherever they differ — in particular §Data Flow's "WASAPI loopback callback" (capture is now an event-driven low-level WASAPI source feeding a packet queue; the analysis thread derives hop times from sample positions and device packet timestamps through `AudioClock`) and every statement that `CapturedAt` comes from the callback. Musical time is `AudioTime` (monotonic); `CapturedAt` remains as a wall-clock *projection* of it for compatibility. The DSP described below is unchanged.

---

## Project Structure

```
Aurora.Audio/
    IAudioService.cs              ← public interface (see 04-Audio.md)
    IAudioEventBus.cs             ← consumer event subscription interface
    AudioService.cs               ← service implementation, capture loop, lifecycle
    AssemblyInfo.cs               ← InternalsVisibleTo("Aurora.Audio.Tests")

    Models/                       ← public DTOs (authoritative definitions in 05-Models.md)
        AudioSnapshot.cs
        AudioStatus.cs
        BeatState.cs
        BpmSource.cs
        BpmState.cs
        EnergyState.cs
        FrameFlags.cs
        LevelState.cs
        MusicEnergyState.cs
        PercussionState.cs
        QualityState.cs
        QuietState.cs
        RhythmReliability.cs
        RhythmState.cs
        SpectrumBands.cs
        TransientState.cs
        Events/
            IAudioEvent.cs
            BeatEvent.cs
            BpmChangedEvent.cs
            BarEvent.cs
            KickEvent.cs
            SnareEvent.cs
            HatEvent.cs
            ImpactEvent.cs
            EnergyStateChangedEvent.cs
            SilenceStartedEvent.cs
            SilenceEndedEvent.cs

    AudioPipeline.cs              ← internal: sample buffering into 512-sample hops + the whole DSP chain → AudioSnapshot.
                                    Extracted verbatim from AudioService (Stage 0) so it can be driven without a device;
                                    AudioService keeps WASAPI capture, the snapshot store and the event bus. See 08-Stage0-Baseline.md.

    Processing/                   ← internal analysis components (no public types)
        EnergyAnalyser.cs         ← FFT, spectrum, named bands, transient, ZCR
        LevelMeter.cs             ← dBFS RMS/peak measurement, clipping detection
        QuietTracker.cs           ← silence/quiet state with duration tracking
        EnergyEstimator.cs        ← band ratios, energy delta, section estimation
        OnsetDetector.cs          ← shared onset signal for all rhythm detectors
        BeatTracker.cs            ← Detector A: PLL-based beat and BPM estimation
        OnsetEnvelopeAutocorrelator.cs  ← Detector B: full-spectrum onset periodicity
        EnergyPeriodicityDetector.cs    ← Detector C: energy envelope periodicity
        RhythmFusionEngine.cs     ← combines A/B/C into final BeatState/BpmState
        PercussionDetector.cs     ← kick/snare/hi-hat/impact classification

    Internal/
        AudioEventBus.cs          ← implements IAudioEventBus + internal publisher interface
        AudioSnapshotStore.cs     ← Volatile.Write/Read wrapper

Aurora.Audio.Tests/
    GlobalUsings.cs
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
    IntegrationTests.cs
```

---

## Component Responsibilities

Each component owns exactly one concern. No component reads from another component's internal state.

| Component | Owns | Inputs | Outputs |
|---|---|---|---|
| `EnergyAnalyser` | FFT, spectrum bands, transient detection, ZCR | `float[] samples`, `sampleRate` | `EnergyState` (Percussion = null), `float[] magnitudes`, `float zcrRate` |
| `LevelMeter` | dBFS metering, clipping detection | `float[] samples` | `LevelState` |
| `QuietTracker` | Silence/quiet duration tracking | `float intensity`, `float deltaSeconds` | `QuietState` |
| `EnergyEstimator` | Band ratios, energy delta, section classification | `EnergyState`, `float deltaSeconds` | `EnergyDelta`, `BassRatio/MidRatio/HighRatio`, `MusicEnergyState`, `SectionConfidence` |
| `OnsetDetector` | Shared onset signal | `float[] magnitudes`, `DateTimeOffset` | `spectralFlux`, `bassFlux`, `normBassFlux`, `isOnset`, `onsetStrength`, `onsetDensity` |
| `BeatTracker` | Beat pulse, BPM estimation, lock state, phase, bar counting | `BeatFrame` | `BeatState`, `BpmState`, `RhythmReliability`, `DetectorOutput` |
| `OnsetEnvelopeAutocorrelator` | Full-spectrum onset periodicity via ACF | `BeatFrame` | `DetectorOutput` (bpm candidate + confidence) |
| `EnergyPeriodicityDetector` | Energy envelope periodicity via ACF | `BeatFrame` | `DetectorOutput` (bpm candidate + confidence) |
| `RhythmFusionEngine` | Combine A/B/C into stable published rhythm state | `BeatState`, `BpmState`, `RhythmReliability` from A; `DetectorOutput` from B, C | `BeatState`, `BpmState`, `RhythmReliability` |
| `PercussionDetector` | Kick/snare/hi-hat/impact classification | `float[] magnitudes`, flux signals, ZCR, `DateTimeOffset`, `isSilent` | `PercussionState?` |
| `AudioService` | Capture loop, threading, lifecycle, snapshot assembly, event dispatch | WASAPI loopback | `AudioSnapshot` via `Volatile.Write`, events via `AudioEventBus` |

---

## Data Flow

```
WASAPI loopback callback
    │
    ├─ 1. Preprocessing
    │       float32 conversion, stereo → mono, resample if needed
    │       DC removal (HP filter ~5 Hz), high-pass filter (≥ 20 Hz)
    │       AudioFrame { Samples[], SampleRateHz, TimestampUtc }
    │
    ├─ 2. EnergyAnalyser.Analyse(samples, sampleRate, out magnitudes)
    │       → EnergyState (Percussion = null, BassRatio = 0, EnergyDelta = 0)
    │       → float[] magnitudes  (FftSize/2 = 1024 bins)
    │       → float zcrRate
    │
    ├─ 3. LevelMeter.Measure(samples)
    │       → LevelState { RmsDb, PeakDb, IsClipping }
    │
    ├─ 4. OnsetDetector.ProcessFrame(timestamp, magnitudes)
    │       → spectralFlux, bassFlux, normBassFlux
    │       → isOnset, onsetStrength, onsetDensity
    │
    ├─ 5. isSilent = energy.Overall < 0.015f
    │
    ├─ 6. PercussionDetector.Process(magnitudes, bassFlux, spectralFlux, zcrRate, timestamp, isSilent)
    │       → PercussionState? percussion
    │
    ├─ 7. EnergyEstimator.Update(energy, deltaSeconds)
    │       → bassRatio, midRatio, highRatio
    │       → energyDelta
    │       → MusicEnergyState section, float sectionConfidence
    │
    ├─ 8. energy = energy with { Percussion = percussion, BassRatio = ..., EnergyDelta = ..., Section = ... }
    │
    ├─ 9. BeatTracker.Process(BeatFrame { ... })           [Detector A]
    │       → BeatState_A, BpmState_A, RhythmReliability_A, DetectorOutput_A
    │
    ├─ 10. OnsetEnvelopeAutocorrelator.Process(BeatFrame)  [Detector B]
    │       → DetectorOutput_B  (bpm candidate, confidence, isActive)
    │
    ├─ 11. EnergyPeriodicityDetector.Process(BeatFrame)    [Detector C]
    │       → DetectorOutput_C  (bpm candidate, confidence, isActive)
    │
    ├─ 12. RhythmFusionEngine.Fuse(BeatState_A, BpmState_A, Reliability_A, DetB, DetC, now)
    │       → BeatState (fused), BpmState (fused), RhythmReliability (fused)
    │
    ├─ 13. QuietTracker.Update(energy.Overall, deltaSeconds)
    │       → QuietState
    │
    ├─ 14. Build and publish AudioSnapshot
    │       Volatile.Write(ref _latest, new AudioSnapshot { ... })
    │
    └─ 15. Dispatch events via AudioEventBus
            (BeatEvent when IsBeat, KickEvent when IsKick, etc.)
```

**Key rules:**
- FFT magnitudes are computed once per frame by `EnergyAnalyser` and shared downstream. No other component computes its own FFT.
- `EnergyEstimator` reads `EnergyState` outputs — it does not touch magnitudes or raw samples.
- `BeatFrame.IsSilent` is computed from `energy.Overall`, not from `LevelState.RmsDb` — consistent with how PercussionDetector gates itself.
- Detectors B and C consume `BeatFrame` only — they do not access magnitudes or the onset detector's internal state.
- `RhythmFusionEngine` receives the full `BeatState`/`BpmState` from Detector A (because A is the beat pulse source) and only `DetectorOutput` from B and C.
- The fused `BeatState` and `BpmState` are what gets published in `AudioSnapshot` — never the raw per-detector outputs.

---

## Threading

```
UI thread                    Capture thread               Dispatch thread
    │                            │                             │
    ├─ StartAsync()              │                             │
    │   creates CTS, bus ───────►│ begins CaptureLoop          │
    │                            │ ~86 Hz: analyse             │
    │                            │ Volatile.Write(snapshot) ──►│ dispatch events
    │                            │                             │ → subscriber handlers
    ├─ StopAsync()               │                             │
    │   CTS.Cancel() ───────────►│ loop exits                  │
    │                            │                             │
    ├─ reads Latest ◄────────────┘ Volatile.Read (lock-free)
    ├─ reads Events.DroppedCount ◄──────────────────────────────┘
```

Three strict rules:
1. All Processing components run exclusively on the capture thread. They are not thread-safe.
2. `AudioSnapshot` is published via `Volatile.Write`. Consumers read via `Volatile.Read`. No lock required.
3. Event handlers are called on the dispatch thread. Handlers must not block — marshal to UI thread with `DispatcherQueue.TryEnqueue` if needed.

---

## Capture Loop (pseudocode)

```csharp
// Created once per StartAsync()
var energyAnalyser    = new EnergyAnalyser(sampleRate);
var levelMeter        = new LevelMeter();
var onsetDetector     = new OnsetDetector(sampleRate);
var beatTracker       = new BeatTracker(sampleRate);
var detectorB         = new OnsetEnvelopeAutocorrelator(sampleRate);
var detectorC         = new EnergyPeriodicityDetector(sampleRate);
var fusionEngine      = new RhythmFusionEngine(sampleRate);
var percussionDetector = new PercussionDetector(sampleRate);
var quietTracker      = new QuietTracker();
var energyEstimator   = new EnergyEstimator();
var sessionId         = Guid.NewGuid();
long frameId          = 0;

// Per-frame (each DataAvailable callback)
var now   = captureTimestamp;   // Stage 1: projection of the stream-derived AudioTime; never callback arrival, never DateTimeOffset.UtcNow for musical timing
float delta = (float)(now - prevTimestamp).TotalSeconds;

var energy = energyAnalyser.Analyse(samples, sampleRate, out float[] magnitudes);
float zcr  = EnergyAnalyser.ComputeZcr(samples);
var level  = levelMeter.Measure(samples);

onsetDetector.ProcessFrame(now, magnitudes,
    out float spectralFlux, out float bassFlux, out float normBassFlux,
    out bool isOnset, out float onsetStrength, out float onsetDensity);

bool isSilent = energy.Overall < 0.015f;

PercussionState? perc = percussionDetector.Process(
    magnitudes, bassFlux, spectralFlux, zcr, now, isSilent);

var (bassRatio, midRatio, highRatio, energyDelta, section, sectionConf) =
    energyEstimator.Update(energy, delta);

energy = energy with
{
    Percussion        = perc,
    BassRatio         = bassRatio,
    MidRatio          = midRatio,
    HighRatio         = highRatio,
    EnergyDelta       = energyDelta,
    Section           = section,
    SectionConfidence = sectionConf,
};

var beatFrame = new BeatFrame
{
    Timestamp     = now,
    IsOnset       = isOnset,
    OnsetStrength = onsetStrength,
    SpectralFlux  = spectralFlux,
    BassFlux      = bassFlux,
    NormBassFlux  = normBassFlux,
    OverallEnergy = energy.Overall,
    IsSilent      = isSilent,
};

// Rhythm detectors (all consume BeatFrame; no direct audio access)
var (beatA, bpmA, reliabilityA, detOutA) = beatTracker.Process(beatFrame);
var detOutB = detectorB.Process(beatFrame);
var detOutC = detectorC.Process(beatFrame);

// Fusion: produces the single published rhythm state
var (beat, bpm, reliability) =
    fusionEngine.Fuse(beatA, bpmA, reliabilityA, detOutB, detOutC, now);

var quiet = quietTracker.Update(energy.Overall, delta);

bool isWarmup = frameId < 16;
var flags = (isSilent ? FrameFlags.Silence : FrameFlags.None)
          | (level.IsClipping ? FrameFlags.Clipped : FrameFlags.None)
          | (isWarmup ? FrameFlags.Warmup : FrameFlags.None);

var snapshot = new AudioSnapshot
{
    CapturedAt = now,
    FrameId    = frameId++,
    SessionId  = sessionId,
    Flags      = flags,
    Level      = level,
    Energy     = energy,
    Quiet      = quiet,
    Rhythm     = new RhythmState { Beat = beat, Bpm = bpm, Reliability = reliability },
    Quality    = new QualityState { SignalQuality = ComputeSignalQuality(level, flags) },
};

Volatile.Write(ref _latest, snapshot);
_eventBus.Publish(snapshot);   // async dispatch; never blocks capture loop
```

---

## Adding a New Rhythm Detector

Detectors B and C are implemented. The detector ceiling is 5–7 total. Before adding any new detector:

1. Update `Specs/Audio/03-RhythmPath.md` with role, algorithm, failure modes, and complexity analysis
2. Create `Processing/DetectorX.cs` — `internal sealed class`, namespace `Aurora.Audio.Processing`
3. Input must come from `BeatFrame` only — never raw samples, magnitudes, or other detector internals
4. Output must be `DetectorOutput` (see `03-RhythmPath.md`)
5. Add a constructor parameter to `RhythmFusionEngine.Fuse()` and update fusion logic
6. Wire it into `AudioService.CaptureLoop` after the existing detectors and before `fusionEngine.Fuse()`
7. Add `Aurora.Audio.Tests/DetectorXTests.cs`

When adding a new Energy Path component, follow the same pattern: reads from already-computed signals, never from raw samples or magnitudes directly.

---

## Runtime Latency Targets

Aurora.Audio targets **< 2 ms processing time per audio frame**. At 86 Hz the available budget per frame is ~11.6 ms; the 2 ms target leaves headroom for OS jitter and buffer management.

This is an engineering target, not a hard real-time guarantee. The system runs on a general-purpose OS — individual frames may occasionally exceed 2 ms under CPU load.

| Concern | Target |
|---|---|
| Per-frame processing (all components) | < 2 ms |
| Detector B + C + fusion addition to budget | < 0.07 ms |
| Beat timing accuracy (stable EDM, Detector A locked) | ~ < 40 ms |

**BPM acquisition latency** — time from audio start to first reliable rhythm estimate — is allowed to trade speed for stability:

- Detector A: several stable beats (~4–10 onsets; typically 3–6 s at 120–128 BPM)
- Detector B: ~3 s warmup (ACF window population)
- Detector C: ~8 s warmup (long-term energy mean stabilisation)

The warmup windows are not conservative tuning choices. The algorithms are mathematically invalid before the required history is populated — reducing the windows would produce unreliable estimates, not faster ones.

---

## Invariants

- `EnergyState.Energy`, `Quiet`, `Rhythm`, `Level` are always fully populated — never null
- `EnergyState.Percussion` is null for the first 16 frames (warmup) and whenever `isSilent` is true
- `FrameId` is monotonic and resets to 0 on each `StartAsync()`
- `SessionId` changes on every `StartAsync()` — never reused
- `FrameFlags.Silence` is always set when `isSilent` is true; `FrameFlags.Warmup` is always set for `FrameId < 16`
- `Volatile.Write` is the only snapshot publication mechanism — never assign `_latest` directly
- `CapturedAt` is a wall-clock projection (`wallBase + (AudioTime − monoBase)`) of the stream-derived `AudioTime` of the hop end (Stage 1) — not the callback arrival time, and `DateTimeOffset.UtcNow` is read exactly once per ingest, as the projection base
- All Processing components use bounded rolling windows. No component accumulates unbounded history — all internal buffers have a fixed maximum size.
