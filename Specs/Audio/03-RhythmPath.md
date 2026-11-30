# Aurora.Audio — Rhythm Path

Covers `OnsetDetector`, `BeatTracker` (Detector A), `OnsetEnvelopeAutocorrelator` (Detector B), `EnergyPeriodicityDetector` (Detector C), and `RhythmFusionEngine`. See `04-Audio.md` for the public contract, `01-Architecture.md` for the full pipeline, and `05-Models.md` for type definitions.

---

## Design Philosophy

Three detectors operate in parallel, each consuming the shared `BeatFrame`. The `RhythmFusionEngine` combines their outputs into the single published `RhythmState`. All detectors contribute BPM confidence equally in the fusion layer, but **Detector A remains the beat-pulse and phase-reference authority** — `IsBeat`, `BeatCount`, and the PLL phase reference are produced exclusively by Detector A. Detectors B and C influence the fused BPM and overall confidence; they do not fire beat events.

**Detector roles are complementary, not redundant.** Detector diversity is more valuable than detector quantity. Adding multiple detectors with nearly identical failure modes provides no additional resilience — the design should ensure each detector degrades in different conditions. The detector ceiling (5–7 total) exists to limit fusion complexity, not because more detectors are inherently better.

**Detector independence rule:** Each rhythm detector must remain algorithmically independent. Detectors must not share internal state, must not access each other's buffers, and must not be designed as minor variants of an existing detector. If a proposed detector would fail under the same conditions as an existing one, it should not be added.

**Confidence semantics:** Confidence values in Aurora.Audio are heuristic trust scores, not calibrated probabilities. A confidence of 0.8 does not mean "80% chance this BPM is correct." Confidence values are designed for relative comparison and gating decisions — e.g., "is this estimate trustworthy enough to trigger a lighting transition?" Do not interpret them as probabilities or use them for statistical reasoning.

| Detector | Primary signal | Strongest when | Weakest when |
|---|---|---|---|
| A — BeatTracker | Bass-weighted onset IOI + PLL | Strong kick, stable EDM | Bass-light breakdowns, weak kick |
| B — OnsetEnvelopeAutocorrelator | Periodicity in full-spectrum onset envelope | Any periodic music, even without strong bass | Very sparse onsets, DJ transitions with two tempos |
| C — EnergyPeriodicityDetector | Periodicity in overall energy envelope | Synth-heavy or bass-light sections, DJ transitions | Flat-energy sections, sustained pads without beat modulation |

---

## OnsetDetector

**File:** `Processing/OnsetDetector.cs`
**Class:** `internal sealed class OnsetDetector`

### Responsibilities

Compute a shared onset signal from FFT magnitudes. All rhythm detectors consume this signal — none has independent access to raw audio or FFT data.

### Constants

| Constant | Value | Notes |
|---|---|---|
| `OdfNormWindowS` | 3.0 s | Long history window for loudness normalisation |
| `BassFluxNormWindowS` | 2.0 s | Shorter window — bass transients are sparser |
| `RefractoryPeriodMs` | 150 ms | Prevents double-fire on same onset |
| `OdfSensitivity` (k) | 1.5 | Threshold multiplier: mean + k × stddev |
| Bass flux min | 20 Hz | Lower bound for bass flux bin range |
| Bass flux max | 250 Hz | Upper bound for bass flux bin range |
| Short threshold window | 200 ms | Window for adaptive threshold computation |
| Density window | 2.0 s | Window for onset density calculation |

### Algorithm

```
spectralFlux = Σ max(0, magnitudes[i] − prevMagnitudes[i])   // full spectrum
bassFlux     = Σ max(0, magnitudes[i] − prevMagnitudes[i])   // bass bins only (20–250 Hz)

normFlux     = spectralFlux / mean(rawOdfHistory[3s])
normBassFlux = bassFlux / mean(bassFluxHistory[2s])

threshold    = mean(normOdfShortHistory[200ms]) + 1.5 × stddev(normOdfShortHistory[200ms])

// Onset fires when the PREVIOUS frame was a local peak AND exceeded threshold.
// One-frame delay: true peaks can only be confirmed after the following frame arrives.
isOnset      = prevNormFlux > prevPrevNormFlux       // prev was rising
               AND prevNormFlux > normFlux            // prev was falling (peak confirmed)
               AND prevExceedsThreshold               // prev exceeded adaptive threshold
               AND prevRefractoryExpired              // refractory period has elapsed

onsetStrength = clamp((prevNormFlux − threshold) / (threshold + ε), 0, 1)
onsetDensity  = onsetCount(last 2s) / 2.0   // onsets per second
```

The one-frame delay is intentional and makes the effective refractory ~1 hop (~12 ms) longer than configured — conservative rather than permissive.

### Public API

```csharp
OnsetDetector(int sampleRate, int fftSize = 2048, int hopSize = 512)

void ProcessFrame(
    DateTimeOffset timestamp,
    float[] magnitudes,
    out float spectralFlux,
    out float bassFlux,
    out float normBassFlux,
    out bool isOnset,
    out float onsetStrength,
    out float onsetDensity)
```

### Invariants

- `spectralFlux` and `bassFlux` are always ≥ 0
- `isOnset` is false for the first 3 frames (insufficient history)
- `normBassFlux` > 1.0 indicates above-average bass activity
- `onsetDensity` is in onsets/second over a 2-second window

---

## Shared Input: BeatFrame

All three rhythm detectors consume `BeatFrame` exclusively. No detector accesses raw audio, magnitudes, or any other upstream buffer directly.

```csharp
internal readonly struct BeatFrame
{
    public DateTimeOffset Timestamp     { get; init; }

    // From OnsetDetector
    public bool           IsOnset       { get; init; }
    public float          OnsetStrength { get; init; }  // [0,1]; continuous ODF value
    public float          SpectralFlux  { get; init; }  // full-spectrum half-wave rectified flux
    public float          BassFlux      { get; init; }  // bass-band flux (20–250 Hz)
    public float          NormBassFlux  { get; init; }  // bass flux / rolling 2s mean

    // From EnergyAnalyser (via AudioService)
    public float          OverallEnergy { get; init; }  // [0,1]; linear RMS energy

    // Derived in AudioService
    public bool           IsSilent      { get; init; }  // OverallEnergy < 0.015
}
```

`OverallEnergy` is included for Detector C, which operates on the energy envelope rather than the onset function. It is set from `energy.Overall` before BeatFrame is constructed.

---

## Detector A — BeatTracker

**File:** `Processing/BeatTracker.cs`
**Class:** `internal sealed class BeatTracker`

### Responsibilities

Primary BPM estimator and beat pulse source. Tracks tempo using bass-weighted onsets, maintains a phase-locked loop (PLL) to fire beat pulses and compute `Phase`, manages a lock state machine (Unlocked → Candidate → Locked), and counts bar boundaries. Beat pulse events and `BeatCount` are owned by Detector A — the fusion engine does not independently detect beats.

### Why Detector A is the beat-pulse and phase-reference authority

Detector A uses bass-weighted IOI + PLL. The bass filter avoids locking on hi-hat subdivisions. The PLL provides precise beat timing (< 40 ms error on stable EDM) and continuous phase. Detectors B and C provide BPM evidence only — they inform the fused BPM and aggregate confidence, but they do not produce beat pulse events, increment `BeatCount`, or set the phase reference.

### Constants

| Constant | Value | Notes |
|---|---|---|
| `MinBpm` | 60 | Hard lower bound for BPM estimation |
| `MaxBpm` | 180 | Hard upper bound for BPM estimation |
| `LockConfirmBeats` | 8 | Stable beats required before Locked state |
| `LockThreshold` | 0.65 | Confidence required to enter Locked state |
| `UnlockTimeoutS` | 4.0 s | No onsets for this long → reset to Unlocked |
| `BeatsPerBar` | 4 | Bar tracking counter wraps at this value |
| `PllGainUnlocked` | 0.00 | No phase correction in Unlocked state |
| `PllGainCandidate` | 0.25 | Aggressive phase acquisition in Candidate state |
| `PllGainLocked` | 0.05 | Conservative phase inertia in Locked state |
| `PllGainReAlign` | 0.15 | Temporary gain when Locked but confidence < 0.5 |
| `TempoToleranceFactor` | 0.15 | Beat fires if phase within ±15% of beat interval |
| `ConfidenceLostThresh` | 0.40 | Locked → Candidate if confidence drops below this |
| `IbiBufferDepth` | 16 | IBIs retained for confidence calculation |
| `BpmStabilityThreshold` | 3.0 BPM | stddev tolerance for stable BPM |
| `BpmChangeRecentWindowS` | 3.0 s | BPM considered recently changed within this window |
| `CandidateBpmHistorySize` | 8 | BPM candidates retained for median smoothing |
| BPM history size | 30 | BPM values retained for stability output |

### Lock State Machine

```
Unlocked ─── 4+ bass-weighted onsets ──────────────────────────► Candidate
    ▲                                                                  │
    │   no onsets for UnlockTimeoutS (4s) from any state              │ 8+ stable beats
    │◄─────────────────────────────────────────────────────────────    │ confidence ≥ 0.65
    │                                                             │    │ BPM stddev < 3 BPM
    │                                                             │    ▼
    │                                                           Locked
    │                                                             │
    │   confidence < ConfidenceLostThresh (0.40)                  │
    └─────────────────────────────────────────── Candidate ◄──────┘
```

### Dynamic PLL Gain

| State | Gain | Rationale |
|---|---|---|
| Unlocked | 0.00 | No stable phase — no correction |
| Candidate | 0.25 | Acquisition mode — quickly aligns to early onsets |
| Locked | 0.05 | Inertial mode — resists jitter from off-beat onsets |
| Locked + confidence < 0.5 | 0.15 | Re-alignment attempt before releasing lock |

Using the same gain for all states causes instability when Locked — the 0.25 acquisition gain will chase off-beat snares and corrupt phase. The per-state values are intentional.

### BPM Estimation

Only **bass-weighted onsets** feed BPM estimation:

```
isBassWeighted = normBassFlux > 1.5  OR  (bassFlux / spectralFlux) > 0.30
```

Estimation uses **median inter-onset interval (IOI)**:

```
intervals      = [IOI between consecutive bass-weighted onset timestamps]
                 filtered to 0.1s – 2.0s (outlier rejection)
medianInterval = median(intervals)
rawBpm         = 60 / medianInterval
```

### Half/Double Disambiguation

```
ratio = candidateInterval / currentInterval

if ratio ∈ (1.8, 2.2):   candidate /= 2   // detected double tempo
if ratio ∈ (0.45, 0.55): candidate *= 2   // detected half tempo

// EDM bias: if candidate > 160 BPM and half lands in 120–140 range, halve it
// Candidate-state guard: if candidate > 160 BPM, try halving before committing
```

### BPM Smoothing

```
candidateBpmHistory.Enqueue(rawCandidate)
smoothedBpm = median(candidateBpmHistory)

// If jump > 10 BPM, require near-unanimous agreement across history
// before accepting the new BPM
```

### Phase-Locked Loop (PLL)

```
phase = msSinceLastBeat / beatIntervalMs   // advances 0 → 1 between beats

isBeat = isOnset AND (|phase − 1.0| < TempoToleranceFactor  OR  phase >= 1.0)

if isBeat AND |phaseError| < TempoToleranceFactor:
    gain           = DynamicPllGain(lockState, confidence)
    correction     = phaseError × gain × beatIntervalMs
    beatIntervalMs = clamp(beatIntervalMs + correction, 60000/MaxBpm, 60000/MinBpm)
    bpm            = 60000 / beatIntervalMs
    lastBeatAt     = timestamp

// Missed beat: if phase >= 1.2 and no onset, auto-advance (does not increment BeatCount)
```

### Bar Counting

```
BeatInBar     = ((acceptedBeatCount − 1) mod BeatsPerBar) + 1   // 1–4
IsBarBoundary = (BeatInBar == 1)

// Cumulative bar index — increments on each bar boundary
if IsBarBoundary:
    _barIndex++

BarIndex      = _barIndex      // bars counted since tracking started
Phrase4Index  = _barIndex / 4
Phrase8Index  = _barIndex / 8
Phrase16Index = _barIndex / 16
```

`BeatInBar` is 0 when lock state is Unlocked.

`_barIndex` resets to 0 when lock state transitions to Unlocked (i.e., when the no-onset timeout fires or confidence drops below the unlock threshold). It does NOT reset on the Locked → Candidate downgrade — only on a full return to Unlocked.

`BarIndex`, `Phrase4Index`, `Phrase8Index`, `Phrase16Index` are all 0 when lock state is Unlocked.

### Confidence

```
CV         = stdDev(IBIs) / mean(IBIs)
confidence = clamp(1 − 2 × CV, 0, 1)
           + 0.20 bonus if stableBeatsCount ≥ 8   (capped at 1.0)
           − penalty if BPM stddev > 3 (up to −0.40)
           − penalty if bpmChangeCount > 5 (up to −0.30)
```

### Stability

```
stdDev    = stdDev(bpmHistory[30])
Stability = clamp(1 − stdDev / 5, 0, 1)
```

### Output Contract

```csharp
BeatTracker(int sampleRate, int hopSize = 512)

(BeatState beat, BpmState bpm, RhythmReliability reliability, DetectorOutput detectorOutput)
    Process(BeatFrame frame)
```

`DetectorOutput` is the form consumed by `RhythmFusionEngine`. `beat`, `bpm`, `reliability` are Detector A's own view — the fusion engine may override these before publishing to `AudioSnapshot`.

### Invariants

- `BeatCount` is monotonic and never decrements
- `BeatCount` resets to 0 on construction (not on lock state reset)
- `IsBeat` is true for at most one frame per beat interval
- `Phase` is in [0, 1) when lock state is Candidate or Locked; 0 when Unlocked
- `BeatInBar` is in [1, BeatsPerBar] when at least one beat has been confirmed; 0 otherwise
- `BpmState.Source = AudioAnalysis` only when lock state is Candidate or Locked and BPM > 0
- `BpmState.Source = None` when Unlocked

---

## Detector B — OnsetEnvelopeAutocorrelator

**File:** `Processing/OnsetEnvelopeAutocorrelator.cs`
**Class:** `internal sealed class OnsetEnvelopeAutocorrelator`

### Role

Finds the dominant periodicity in the onset strength envelope using sliding-window autocorrelation. Produces a confidence-weighted BPM candidate independent of individual onset peak-picking and bass-weighting.

Where Detector A requires clean, sparse, bass-heavy peaks, Detector B needs only a *periodic* signal — the magnitude of individual onsets matters less than their regularity.

### Strengths

- Works during **bass-light breakdowns** — spectral flux has periodicity even without strong kick transients
- Works with **weak or absent kick** — uses full-spectrum onset strength, not bass-weighted
- Robust to **DJ transitions** where individual peaks are confused but periodic structure persists in one track
- **No peak-picking threshold** — uses the continuous onset envelope, so it cannot "miss" a beat the way threshold-based detectors can
- Accumulates evidence over 6 seconds — single anomalous frames have minimal impact

### Weaknesses

- Slower to acquire than Detector A (~2 s minimum vs ~4 onsets) — requires at least two full beat periods to see autocorrelation peak
- **Harmonic ambiguity** — may peak at 2× or 0.5× the true period (half/double BPM); relies on fusion layer to resolve with Detector A's context
- **DJ transition with two tempos** — the autocorrelation may show two peaks of similar height; confidence drops appropriately
- Low onset density (< 0.5 events/s) degrades quality — not enough events to build a meaningful autocorrelation

### What It Consumes

From `BeatFrame`: `OnsetStrength`, `IsSilent`, `Timestamp`

Detector B uses `OnsetStrength` as its envelope signal — the continuous normalised ODF value, not the binary `IsOnset` flag. This preserves sub-threshold periodicity that peak-picking would discard.

### Algorithm

```
// Constants
WindowFrames  = 516    // 6 s × 86 Hz; autocorrelation history
MinLagFrames  = 28     // corresponds to MaxBpm (180 BPM): floor(86 × 60 / 180)
MaxLagFrames  = 86     // corresponds to MinBpm  (60 BPM): floor(86 × 60 / 60)
MinOnsetDensityForEstimate = 0.5   // onsets/s; below this → confidence = 0
SharpnessScale = 2.0   // maps ACF peak sharpness to [0,1] confidence

// State: circular buffer of OnsetStrength values, length WindowFrames + MaxLagFrames
//        running sums R[l] for each lag l in [MinLagFrames, MaxLagFrames]
//        running signal power R0 = Σ x²

// Per-frame update
x_new = frame.IsSilent ? 0f : frame.OnsetStrength
x_old = buffer[windowStart]    // sample leaving the window

// Update running sums (O(N_lags) per frame; ~58 iterations)
for l in [MinLagFrames .. MaxLagFrames]:
    R[l] += x_new × buffer[n - l]        // add new contribution
    R[l] -= x_old × buffer[n - l - WindowFrames]  // remove old contribution
R0 += x_new² − x_old²

// Normalised ACF values
Rn[l] = R[l] / (R0 + ε)

// Find peak lag
l_peak = argmax Rn[l] for l in [MinLagFrames .. MaxLagFrames]
candidateBpm = 60f × FrameRate / l_peak

// Confidence: sharpness of ACF peak vs mean
meanAcf    = mean(Rn[l] for l in range)
sharpness  = (Rn[l_peak] − meanAcf) / (stddev(Rn[l] for l in range) + ε)
confidence = clamp(sharpness / SharpnessScale, 0, 1)

// Silence gate
if frame.IsSilent: confidence = 0

// Low-density gate: if onset density too low, no meaningful periodicity
if onsetDensity < MinOnsetDensityForEstimate: confidence *= 0.3
```

**Warmup:** Returns `IsActive = false` for the first `WindowFrames / 2` frames (≈ 3 s). The autocorrelation buffer needs at least two periods of the slowest expected BPM before peaks are meaningful.

### Outputs

```csharp
DetectorOutput Process(BeatFrame frame)
// Returns Bpm = candidateBpm, Confidence = confidence,
//         IsActive = (frameCount >= warmupFrames AND !frame.IsSilent)
```

### Why It Complements Detector A

Detector A degrades when bass-weighted onsets are sparse — it literally has no IOI data to estimate from. Detector B's signal is richer at the same time: the onset envelope still shows periodicity from mid/high frequency content (hat patterns, synth arpeggios, vocal chops) that Detector A deliberately ignores. In the fusion layer, Detector B's confident estimate can hold the fused BPM while Detector A is Unlocked.

### Computational Complexity

O(N_lags) per frame = O(58) multiply-add pairs = ~116 floating-point operations. At 86 Hz: < 0.01 ms per frame. Negligible.

Memory: (516 + 86) float values for the buffer = ~2.4 KB. One float per lag (58 lags) for R[] = ~0.2 KB. Total: < 3 KB.

### Expected Failure Modes

- **Two simultaneous tempos (DJ transition)**: ACF shows two peaks of similar height. Sharpness drops. Confidence degrades gracefully to < 0.3.
- **Aperiodic material** (crowd noise, ambient pads): No ACF peak. Confidence ≈ 0.
- **Very fast syncopated material** (DnB at 174 BPM): Onset envelope may have stronger periodicity at half tempo. Half/double disambiguation is handled by fusion, not detector.
- **Near-silence with sparse low-energy events**: x values near 0, R[l] ≈ 0 for all lags. Confidence → 0.

---

## Detector C — EnergyPeriodicityDetector

**File:** `Processing/EnergyPeriodicityDetector.cs`
**Class:** `internal sealed class EnergyPeriodicityDetector`

### Role

Finds periodicity in the overall energy envelope via autocorrelation. Useful when neither kick onsets nor spectral flux are reliable but the music still modulates energy at the beat rate — e.g., a breakdown where only sustained synth pads play, where the kick has been filtered out but the bassline still pulses, or during a layered DJ transition where both tracks happen to share a similar energy modulation pattern.

### Strengths

- Completely **independent of onset peak-picking** — a track with no detectable onset events can still have periodic energy modulation
- Useful during **bass-light and percussion-free sections** (synth intros/outros, filter sweeps)
- Resistant to **short-duration anomalies** — energy envelope is slow-moving; single loud frames don't corrupt the buffer
- Provides **corroborating evidence** for Detector A's BPM during transitions where onset-based evidence is ambiguous

### Weaknesses

- **Flat-energy sections** (sustained pad chords, constant-level noise): signal is not periodic → pulsation check gates confidence to near 0
- **Fast percussion** (DnB ≥ 160 BPM): the energy envelope is smoothed — individual beats may not create distinct energy pulses, may track at half tempo
- **High-reverb material**: reverb tails elevate inter-beat energy, flattening the modulation → lower pulsation score → lower confidence
- Longer warmup than Detector B due to slower energy envelope dynamics

### What It Consumes

From `BeatFrame`: `OverallEnergy`, `IsSilent`, `Timestamp`

Detector C uses `OverallEnergy` — the linear [0,1] overall RMS energy — as its envelope signal. It performs its own mean-subtraction internally to remove DC offset and slow-trend drift.

### Algorithm

```
// Constants
WindowFrames   = 688   // 8 s × 86 Hz; longer than Detector B — energy changes slowly
MinLagFrames   = 28    // same as Detector B (same BPM range)
MaxLagFrames   = 86
PulsationMin   = 0.15  // minimum stddev/mean ratio; below this → signal too flat
SharpnessScale = 1.5   // calibrated lower than Detector B — energy ACF peaks are softer

// Signal: bandpassed energy envelope (remove DC and slow trend)
// Internal state: longTermEnergyMean (exponential smoothing τ ≈ 8 s, same as EnergyEstimator)
longTermEnergyMean = α × overallEnergy + (1 − α) × longTermEnergyMean   // α ≈ 0.002 per frame
x_new = frame.OverallEnergy − longTermEnergyMean   // mean-subtracted

// Pulsation check: if signal is too flat, no useful periodicity
recentBuffer[n mod WindowFrames] = x_new
pulsation = stddev(recentBuffer) / (mean(|recentBuffer|) + ε)
if pulsation < PulsationMin:
    → output confidence = 0; IsActive = false

// Same sliding-window ACF update as Detector B (using mean-subtracted signal)
// O(N_lags) per frame

// Find peak, compute sharpness, derive confidence
// Same formula as Detector B, with SharpnessScale = 1.5

// Silence gate
if frame.IsSilent: confidence = 0
```

**Warmup:** Returns `IsActive = false` for the first `WindowFrames` frames (≈ 8 s). The long-term mean needs at least one full window to stabilise before the mean-subtracted signal is reliable.

Note: Detector C's 8-second warmup is longer than Detector A and B. This is acceptable — it is a corroborating detector, not a primary source.

### Outputs

```csharp
DetectorOutput Process(BeatFrame frame)
```

### Why It Complements Detector A and B

During a bass-light breakdown where Detector A is Unlocked and Detector B has a low-confidence estimate (sparse onsets), the energy envelope may still modulate clearly at the beat rate. Detector C provides the third vote. Even if it only reaches confidence 0.4, combined with Detector B's 0.5, the fusion engine can sustain `Approximate` reliability rather than dropping to `None` — keeping Aurora.Show in energy-driven mode instead of timer fallback.

### Computational Complexity

Same O(N_lags) per frame as Detector B. Slightly larger buffer (688 vs 516 floats). Total: < 3 KB, < 0.01 ms per frame.

### Expected Failure Modes

- **Constant-loudness sections**: `pulsation` below threshold → confidence → 0. Expected and correct.
- **Two tracks at different levels** (DJ transition): energy modulates at both tempos. ACF shows beats. Confidence degrades gracefully.
- **Low-energy section then sudden drop**: if longTermEnergyMean hasn't tracked the sudden jump, mean-subtracted signal spikes briefly. One frame of spike doesn't corrupt the 688-frame buffer significantly.

---

## DetectorOutput

Internal contract between detectors and `RhythmFusionEngine`. All three detectors produce this struct.

```csharp
internal readonly struct DetectorOutput
{
    public float          Bpm         { get; init; }  // 0 if no estimate
    public float          Confidence  { get; init; }  // [0,1]
    public bool           IsActive    { get; init; }  // false during warmup or silence
    public DateTimeOffset LastUpdated { get; init; }  // timestamp of last frame with IsActive = true
}
```

Detectors A, B, and C each produce a `DetectorOutput` alongside their per-detector outputs. `RhythmFusionEngine` only sees `DetectorOutput` from B and C — it also receives the full `BeatState` / `BpmState` from Detector A, since Detector A is the beat pulse source.

---

## RhythmFusionEngine

**File:** `Processing/RhythmFusionEngine.cs`
**Class:** `internal sealed class RhythmFusionEngine`

### Role

Combines `DetectorOutput` from all three detectors into the final `BeatState`, `BpmState`, and `RhythmReliability` published in `AudioSnapshot`. Preserves beat phase continuity across detector transitions. Prevents BPM thrashing from single-detector spikes.

The fusion engine does **not** detect beats independently. Beat pulses (`IsBeat`, `BeatCount`) always come from Detector A. The fusion engine's jobs are:

1. Produce a stable fused BPM that outlasts any single detector's loss
2. Provide a fused confidence that reflects multi-detector agreement
3. Maintain phase continuity when Detector A temporarily loses lock
4. Derive `RhythmReliability` from the multi-detector picture

### Invariant: Fusion Never Invents Beats

This is a critical architectural invariant:

- `RhythmFusionEngine` **never synthesizes beat pulses**
- `IsBeat` events originate exclusively from Detector A's PLL
- `BeatCount` increments exclusively when Detector A confirms a beat
- The fusion engine may continue advancing `Phase` while Detector A is inactive — using a held phase accumulator driven by the fused BPM
- But `IsBeat` is always `false` and `BeatCount` is always frozen when Detector A is not active

Aurora.Show can rely on this invariant: if `IsBeat` fires, Detector A detected it. The fusion engine cannot generate spurious beat events from Detector B or C signals.

### Public API

```csharp
RhythmFusionEngine(int sampleRate, int hopSize = 512)

(BeatState beat, BpmState bpm, RhythmReliability reliability)
    Fuse(
        BeatState        detectorABeat,
        BpmState         detectorABpm,
        RhythmReliability detectorAReliability,
        DetectorOutput   detectorB,
        DetectorOutput   detectorC,
        DateTimeOffset   timestamp)
```

### Constants

| Constant | Value | Notes |
|---|---|---|
| `MinConfidenceThreshold` | 0.10 | Detectors below this are treated as inactive |
| `StaleTimeoutS` | 4.0 s | Detector not updated → treated as inactive |
| `AgreementBandBpm` | 3.0 BPM | Detectors within this band are "agreeing" |
| `DisagreementBandBpm` | 5.0 BPM | Detectors outside this band trigger penalty |
| `AgreementBonus` | 0.15 | Added to fused confidence when ≥ 2 detectors agree |
| `DisagreementPenalty` | 0.20 | Subtracted from fused confidence when detectors disagree |
| `ConfidenceAttackTauS` | 1.0 s | How fast fused confidence rises |
| `ConfidenceDecayTauS` | 2.0 s | How fast fused confidence falls |
| `BpmGateTiny` | 2.0 BPM | Changes smaller than this apply immediately |
| `BpmGateSmall` | 5.0 BPM | Changes 2–5 BPM require 3 frames agreement |
| `BpmGateLarge` | 10.0 BPM | Changes 5–10 BPM require 5 frames agreement at 0.75 agreement score |
| `BpmGateHuge` | > 10 BPM | Require 8 frames unanimous agreement (0.90) |
| `MaxBpmStepPerFrame` | 0.5 BPM | Maximum BPM change per frame to preserve phase continuity |
| `PhaseHoldDecayPerFrame` | 0.998 | Confidence decay multiplier when Detector A is inactive |
| `MinPrimaryThreshold` | 0.15 | Detector A confidence threshold to be considered active |
| `MaturityRampS` | 2.0 s | Ramp-in duration for newly active Detectors B and C |

### Fusion Algorithm (pseudocode)

```
Fuse(detectorABeat, detectorABpm, detectorAReliability, detB, detC, timestamp):

// ─── Step 1: Stale detection ────────────────────────────────────────────────
// Detectors that haven't updated recently are set inactive.
// Stale = (timestamp − d.LastUpdated) > StaleTimeoutS
// Apply to detectors B and C only — Detector A's own state machine handles its timeout.

// ─── Step 2: Build active detector list ────────────────────────────────────
// Detector A's contribution as DetectorOutput:
detA = { Bpm = detectorABpm.Bpm, Confidence = detectorABpm.Confidence,
         IsActive = (detectorABpm.Bpm > 0 AND detectorABpm.Confidence >= MinConfidenceThreshold) }

active = [d for d in [detA, detB, detC] if d.IsActive AND d.Confidence >= MinConfidenceThreshold]

if active is empty:
    → hold fused phase, apply PhaseHoldDecay, downgrade reliability to None
    → return (holdBeatState, holdBpmState, RhythmReliability.None)

// ─── Step 2b: Detector maturity ramp-in ────────────────────────────────────
// A newly active detector (just cleared warmup or just reactivated after silence)
// does not instantly influence the fused BPM at full weight. Its confidence is
// multiplied by a maturity factor that linearly ramps from 0 → 1 over 2 seconds.
// This prevents a fresh estimate from suddenly perturbing a stable fused BPM.
//
// maturity[d] = min(1.0, activeDurationS[d] / MaturityRampS)
//   where activeDurationS[d] = seconds since d.IsActive first became true in the current run
//         MaturityRampS       = 2.0 s
//
// Apply to Detectors B and C only — Detector A's lock state machine already gates
// its own confidence during warmup (Unlocked → Candidate transition).
//
for d in [detB, detC]:
    maturity[d]    = min(1.0f, activeSeconds[d] / MaturityRampS)
    d.Confidence  *= maturity[d]   // scaled in-place before weighting

// ─── Step 3: Weighted average BPM ──────────────────────────────────────────
// Weight is confidence squared — this strongly favours high-confidence detectors.
weights      = [d.Confidence² for d in active]
totalWeight  = Σ(weights)
weightedBpm  = Σ(d.Bpm × w) / totalWeight

// ─── Step 4: Agreement assessment ──────────────────────────────────────────
// Find the largest cluster of detectors within AgreementBandBpm.
// clusterWeight = fraction of total weight in the most agreeing cluster.
largestCluster = maxCluster(active, band = AgreementBandBpm)
clusterWeight  = Σ(d.Confidence² for d in largestCluster) / totalWeight
agreementScore = clusterWeight   // 1.0 = all agree; < 0.5 = majority disagree

// ─── Step 5: Raw fused confidence ──────────────────────────────────────────
// Confidence-weighted mean of individual confidences — higher-confidence
// detectors have quadratic influence (their confidence appears in both weight and value).
rawConf = Σ(d.Confidence × d.Confidence²) / totalWeight

// Agreement modifier
if agreementScore >= 0.80: rawConf = min(1.0, rawConf + AgreementBonus)
if agreementScore <= 0.40: rawConf = max(0.0, rawConf − DisagreementPenalty)

// ─── Step 6: Smooth fused confidence (asymmetric) ──────────────────────────
// Confidence rises slowly (reduces false-positive upgrades) and falls faster
// (quickly reflects genuine signal degradation).
// attack: τ ≈ 1s (α ≈ 1 − exp(−δt / AttackTau))
// decay:  τ ≈ 2s
fusedConfidence = rawConf > fusedConfidence
    ? lerp(fusedConfidence, rawConf, attackAlpha)
    : lerp(fusedConfidence, rawConf, decayAlpha)

// ─── Step 7: BPM anti-thrash gate ──────────────────────────────────────────
// Candidate BPM must be confirmed over multiple frames before fusedBpm changes.
// This prevents a single high-confidence spike from a transitioning track from
// corrupting the fused BPM.
bpmDelta = |weightedBpm − fusedBpmSmoothed|

if bpmDelta < BpmGateTiny:
    // Apply immediately — within normal IOI jitter
    acceptCandidate = true

elif bpmDelta < BpmGateSmall:
    // Require 3 consecutive frames of agreement
    if |weightedBpm − pendingBpm| < 1.0: pendingFrames++
    else: pendingBpm = weightedBpm; pendingFrames = 1
    acceptCandidate = (pendingFrames >= 3 AND agreementScore >= 0.60)

elif bpmDelta < BpmGateLarge:
    // Require 5 frames, stronger agreement
    acceptCandidate = (pendingFrames >= 5 AND agreementScore >= 0.75)

else:
    // Large jump — require near-unanimous, 8 frames
    acceptCandidate = (pendingFrames >= 8 AND agreementScore >= 0.90)

if acceptCandidate:
    targetBpm = weightedBpm
    pendingFrames = 0
else:
    targetBpm = fusedBpmSmoothed   // hold current

// ─── Step 8: Gradual BPM update (phase continuity) ────────────────────────
// Apply at most MaxBpmStepPerFrame per frame. This limits phase drift to
// < 0.5/interval per frame — imperceptible in lighting at 86 Hz.
bpmStep       = clamp(targetBpm − fusedBpmSmoothed, −MaxBpmStepPerFrame, MaxBpmStepPerFrame)
fusedBpmSmoothed += bpmStep
fusedIntervalMs  = 60000f / fusedBpmSmoothed

// ─── Step 9: Phase continuity ──────────────────────────────────────────────
// Phase is always published as Detector A's phase when Detector A is active.
// When Detector A is inactive (Unlocked), the fusion engine advances a held phase
// accumulator using fusedBpmSmoothed. This keeps continuous animation smooth
// even across Detector A's temporary loss of lock.
//
// CRITICAL: Phase is NEVER reset to 0 by the fusion engine.
// Only Detector A's PLL can set the phase reference via lastBeatAt.

if detA.IsActive AND detectorABpm.Confidence >= MinPrimaryThreshold:
    // Detector A is primary — use its phase and beat timing directly
    publishedPhase    = detectorABeat.Phase
    publishedLastBeat = detectorABeat.LastBeatAt (internal reference)
    // Beat events come from Detector A
    isBeat      = detectorABeat.IsBeat
    beatCount   = detectorABeat.BeatCount
    beatInBar   = detectorABeat.BeatInBar
    isBarBound  = detectorABeat.IsBarBoundary
else:
    // Detector A is inactive — hold phase accumulator, no new beat events
    // Phase continues advancing at fusedBpmSmoothed; BeatCount does not increment
    elapsed          = (timestamp − heldLastBeatAt).TotalMilliseconds
    publishedPhase   = clamp((elapsed mod fusedIntervalMs) / fusedIntervalMs, 0f, 0.9999f)
    isBeat           = false
    beatCount        = lastPublishedBeatCount   // frozen until Detector A returns
    beatInBar        = lastPublishedBeatInBar   // frozen
    isBarBound       = false
    // Apply phase-hold confidence decay — eventually signals that beat events are gone
    fusedConfidence *= PhaseHoldDecayPerFrame

// ─── Step 10: Reliability derivation ───────────────────────────────────────
// More conservative than single-detector. Stable requires Detector A to be locked
// AND at least one other detector to agree.
nActiveAbove40 = count(d where d.Confidence >= 0.40 AND d.IsActive)

if fusedConfidence < 0.25 OR nActiveAbove40 == 0:
    reliability = RhythmReliability.None

elif fusedConfidence < 0.45 OR NOT detA.IsActive:
    reliability = RhythmReliability.TransientOnly

elif fusedConfidence < 0.65 OR detectorAReliability == Unlocked:
    reliability = RhythmReliability.Approximate

else:
    // Stable requires: Detector A locked + at least one other detector agreeing
    otherAgreeing = count(d in [detB, detC] where d.IsActive
                         AND d.Confidence >= 0.40
                         AND |d.Bpm − fusedBpmSmoothed| <= AgreementBandBpm)
    reliability = (otherAgreeing >= 1) ? Stable : Approximate

// ─── Step 11: TempoState derivation ─────────────────────────────────────────
// Coarse lock-quality state for Aurora.Show policy decisions.
// Derived entirely from the fused picture — NOT from Detector A's internal lock state.
//
// Rationale: Aurora is not a precision metronome. The goal is lighting that feels
// rhythmically connected. If the fused output (from any combination of A, B, C) is
// confident and stable, the bar clock is trustworthy for lighting purposes — even if
// Detector A's PLL has not fully locked.
//
//   Unlocked  → fusedConfidence < 0.30 — no reliable rhythm; timer fallback only
//   Locking   → fusedConfidence ≥ 0.30 — beat pulses usable; bar counting not yet trusted
//   Locked    → fusedConfidence ≥ 0.60 AND fusedStability ≥ 0.65
//               bar and phrase boundaries are trustworthy for transitions
//   Unstable  → was Locked; confidence or stability dropped below threshold
//               hold bar clock for up to 4s before reverting to Locking

bpmStability = ComputeFusedStability()

if fusedConfidence < 0.30:
    tempoState = TempoState.Unlocked
elif fusedConfidence >= 0.60 AND bpmStability >= 0.65:
    tempoState = TempoState.Locked
elif previously Locked (hysteresis window < 4s):
    tempoState = TempoState.Unstable
else:
    tempoState = TempoState.Locking

// Hysteresis: Locked → Unstable is held for up to 4s before degrading to Locking.
// This prevents transient dips from immediately cancelling armed quantized transitions.

// ─── Step 12: Assemble output ───────────────────────────────────────────────
return (
    beat = new BeatState
    {
        IsBeat        = isBeat,
        BeatCount     = beatCount,
        Confidence    = fusedConfidence,
        Stability     = computeStability(fusedBpmHistory),
        Phase         = publishedPhase,
        BeatInBar     = beatInBar,
        IsBarBoundary = isBarBound,
        BarIndex      = detectorABeat.BarIndex,
        Phrase4Index  = detectorABeat.Phrase4Index,
        Phrase8Index  = detectorABeat.Phrase8Index,
        Phrase16Index = detectorABeat.Phrase16Index,
    },
    bpm = new BpmState
    {
        Bpm        = fusedBpmSmoothed,
        Confidence = fusedConfidence,
        Stability  = computeStability(fusedBpmHistory),
        Source     = (active is not empty) ? AudioAnalysis : None,
    },
    reliability = reliability,
    tempo       = tempoState
)
```

### Agreement Bonus and Disagreement Penalty — Rationale

**Bonus:** When two detectors independently produce the same BPM from different signal types (onset + energy), this is stronger evidence than either alone. The bonus nudges confidence upward but is capped at 1.0.

**Penalty:** When detectors disagree by > 5 BPM — which happens during DJ transitions with two tracks at different tempos — the system should not confidently publish either estimate. The penalty keeps confidence below the Stable threshold until the transition resolves.

**No penalty from inactive detectors.** A detector that's inactive (confidence < 0.1 or stale) is excluded from the agreement calculation entirely. It does not count as "disagreeing."

### Phase Continuity — Key Design Decisions

1. **Phase is never reset to 0 by fusion.** Only Detector A's `lastBeatAt` reference changes phase. This prevents visible glitches in phase-driven lighting animations.

2. **BPM change is rate-limited to 0.5 BPM/frame.** At 86 Hz, a 5 BPM correction takes ~10 frames (~120 ms). This is inaudible in lighting. A sudden 5 BPM jump in one frame would shift phase by (5/120 × interval) ≈ 35 ms at 128 BPM — perceptible in tight beat-sync.

3. **When Detector A loses lock, phase continues from where it stopped.** The fusion accumulator uses the last fused BPM to keep advancing phase. Beat events stop (BeatCount freezes), but `Phase` stays valid for continuous animation. Aurora.Show can detect this by observing `IsBeat` going silent while `Phase` keeps moving.

4. **When Detector A regains lock**, its PLL restarts from its own phase reference. The fusion engine switches back to publishing Detector A's phase on the next frame. If the two phases are close (within TempoToleranceFactor), the transition is seamless. If they diverge significantly during the locked-out period, there may be a one-frame phase discontinuity — acceptable as it only occurs after a genuine lock-loss event.

### BPM Thrashing Prevention — Key Design Decisions

During a DJ transition, the incoming track may have a different BPM that slowly rises to dominance. Without thrash prevention:

1. Detector B might flip between both track BPMs frame-by-frame
2. The fused BPM would oscillate rapidly
3. Phase would become chaotic
4. Light effects sync to a flickering beat → visible jitter

With the gating scheme:
- Small adjustments (< 2 BPM) apply immediately — normal operation
- Medium adjustments (2–5 BPM) need 3 frames of agreement — ~35 ms delay, barely perceptible
- Large adjustments (> 10 BPM) need 8 frames of near-unanimous agreement — ~93 ms delay, invisible to lighting
- The outgoing track gradually loses detector weight as its onset density drops; the incoming track gains weight. The transition is smooth, not a snap.

### Lock-Loss Handling

When Detector A enters Unlocked:
- `IsBeat` stops firing immediately
- `BeatCount` freezes
- Fusion begins holding the phase accumulator using last fused BPM
- `fusedConfidence` applies `PhaseHoldDecayPerFrame` (0.998) per frame
- After ~4 seconds: confidence has decayed ~34%; reliability will have downgraded
- After ~30 seconds: confidence → near 0; reliability → None

During this period, if Detectors B and C remain confident, `fusedBpmSmoothed` stays accurate and phase stays meaningful for continuous animation. Aurora.Show should treat `IsBeat` silence as "no beat events" but can still use `Phase` for waveform animations.

### Stale Detector Handling

A detector is stale if it hasn't produced an `IsActive = true` output in > 4 seconds. Stale detectors receive weight 0 in all calculations. They do not count toward disagreement.

If all three detectors go stale simultaneously (e.g., sustained silence), the fusion engine returns `RhythmReliability.None` and begins holding the last published state with decaying confidence. This is the normal silence path — QuietState handles the Aurora.Show response.

### Expected Latency Impact

All three detectors and the fusion engine run synchronously on the capture thread within the existing per-frame budget.

| Component | Per-frame cost |
|---|---|
| Detector B (ACF update) | < 0.01 ms |
| Detector C (ACF update) | < 0.01 ms |
| RhythmFusionEngine | < 0.05 ms |
| **Total addition to frame budget** | **< 0.07 ms** |

The 2 ms per-frame budget is not meaningfully impacted. The detectors' warmup periods (B: ~3 s, C: ~8 s) add to initial lock acquisition time for their respective signals, but Detector A's 4–10 s acquisition time remains the binding constraint at startup.

---

## Rhythm Non-Goals

Aurora.Audio does not guarantee:

- **Exact musical phrasing** — bar counting is simple 4/4 beat counting, not musical analysis
- **Reliable downbeat detection** — bar boundaries are inferred from beat count modulo 4, not from musical cues
- **Phrase prediction** — the system reacts to signals, it does not predict upcoming musical structure
- **Genre understanding** — there is no genre classifier; EDM, breakbeats, and live recordings are treated identically by the DSP
- **Musically correct bar alignment during complex DJ transitions** — during a crossfade the bar counter may drift from the musical bar boundary; this is expected behaviour, not a bug

These are expectation-setting constraints. They do not weaken the architecture — the system delivers everything it claims in `Specs/04-Audio.md`. These are the boundaries of those claims.

---

## Detector Ceiling

The current architecture supports a maximum of **5–7 rhythm detectors**. Adding more provides diminishing returns and increases the risk of detector conflict and complex fusion debugging.

Current count: 3 (A, B, C). Reserved capacity: 2–4 additional detectors.

Candidates for future addition, if accuracy gaps are observed in practice:
- **Comb filterbank estimator** — resonator bank tuned to integer BPM hypotheses; accumulates evidence over multiple frames; useful for very syncopated material
- **Spectral centroid periodicity** — tracks periodicity in spectral brightness, useful for filter-sweep sequences

New detectors may only be added by updating this spec first. The maximum of 5–7 is a deliberate constraint, not a soft guideline.

---

## Future Steps

### Rhythm detectors — hold at three

Three detectors (A, B, C) are sufficient for the home-party use case. Real-world testing against house, disco, pop/rock, and EDM reference tracks has produced ≤ 2 BPM error and `Stable` reliability on steady material. Do not add a fourth detector speculatively.

**Add comb filter / tempogram only if real-world tracks expose a concrete failure mode** — specifically: a track where A, B, and C all produce low confidence or wrong BPM for a sustained period (> 10 seconds), and the failure is reproducible. Document the failing track and the failure mode in this spec before implementing.

### Fusion tuning

The current fusion constants (`BpmGate*`, `AgreementBandBpm`, `ConfidenceAttackTauS`, `sustainedLock` thresholds) were set against the reference song set in `Aurora.Audio.App`. If new failure patterns emerge — false `Stable`, premature `None`, slow BPM acquisition — tune the relevant constant and document the track and symptom here.

### Beat phase authority

Detector A is the sole source of `IsBeat`, `BeatCount`, and `Phase`. If A consistently fails to achieve `Locked` state on a class of music (e.g. music with no detectable bass-weighted onsets), the correct fix is to improve Detector A's bass-weighting or IBI filtering — not to transfer beat authority to B or C. B and C are corroborators, not fallback beat sources.

### Next layer

Aurora.Audio feeds `AudioSnapshot` into Aurora.Show. The rhythm path is ready for Show integration. The next work item is Aurora.Show — using `RhythmReliability.Stable` for beat-sync transitions and energy fallback when reliability is `Approximate` or lower.
