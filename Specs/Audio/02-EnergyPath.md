# Aurora.Audio — Energy Path

Covers `EnergyAnalyser`, `LevelMeter`, `QuietTracker`, `EnergyEstimator`, and `PercussionDetector`. These components form the Energy Path — per-frame analysis driven by the current FFT frame and recent history. See `01-Architecture.md` for how they fit into the full pipeline. Type definitions are in `05-Models.md`.

---

## EnergyAnalyser

**File:** `Processing/EnergyAnalyser.cs`
**Class:** `internal sealed class EnergyAnalyser`

### Responsibilities

- Apply Hann window and compute FFT (2048-point, NAudio)
- Map FFT bins to 64 log-scaled spectrum bands
- Compute RMS energy for 7 named frequency bands
- Detect transients via spectral flux with adaptive normalisation
- Expose raw FFT magnitudes for downstream components (OnsetDetector, PercussionDetector)
- Compute zero-crossing rate (ZCR) from raw samples

### Constants

| Constant | Value | Notes |
|---|---|---|
| `FftSize` | 2048 | Fixed. Changing requires rebuilding all bin mappings. |
| `FftM` | 11 | `log2(FftSize)` — required by NAudio FFT API |
| `SpectrumBandCount` | 64 | Log-scaled 20 Hz – 20 kHz |
| `HitThreshold` | 0.15 | Transient fires when normalised flux ≥ this |
| `_fluxMax` decay | 0.995× per frame | Rolling max decay rate for transient normalisation |

### Frequency Band Mapping

Named bands use hard boundaries. Bins are precomputed in the constructor via `FreqToBin()`.

| Band | Range | Field |
|---|---|---|
| SubBass | 20–60 Hz | `EnergyState.SubBass` |
| Bass | 60–250 Hz | `EnergyState.Bass` |
| LowMid | 250–500 Hz | `EnergyState.LowMid` |
| Mid | 500–2000 Hz | `EnergyState.Mid` |
| HighMid | 2000–4000 Hz | `EnergyState.HighMid` |
| High | 4000–8000 Hz | `EnergyState.High` |
| Air | 8000–16000 Hz | `EnergyState.Air` |

Spectrum bands (64) use log spacing: `freqLow = exp(logMin + (logMax − logMin) × b / 64)`. Band boundaries can share bins at low frequencies — expected and acceptable.

### Public API

```csharp
EnergyAnalyser(int sampleRate)

// Analyse samples and return energy state. Magnitudes discarded.
EnergyState Analyse(float[] samples, int sampleRate)

// Analyse samples and expose magnitudes for downstream use.
// magnitudes is float[FftSize/2] = float[1024].
// Also returns zcrRate [0..1] via out parameter.
EnergyState Analyse(float[] samples, int sampleRate, out float[] magnitudes, out float zcrRate)

// ZCR: sign crossings / (length - 1), clamped [0, 1].
static float ComputeZcr(float[] samples)
```

### Transient Detection

Spectral flux = sum of positive differences between current and previous frame magnitudes (half-wave rectified). Normalised against a running max that decays at 0.995× per frame — adapts to signal level so quiet sections still produce meaningful transients.

```
flux       = Σ max(0, magnitudes[i] − prevMagnitudes[i])
_fluxMax   = max(_fluxMax × 0.995, flux)
normalised = flux / _fluxMax
IsHit      = normalised ≥ 0.15
Strength   = clamp(normalised, 0, 1)
```

`EnergyState.Percussion` is always `null` from `EnergyAnalyser` — `PercussionDetector` fills it in after the call. `EnergyState.BassRatio`, `MidRatio`, `HighRatio`, `EnergyDelta`, `Section`, and `SectionConfidence` are all zero/default — `EnergyEstimator` fills them in after.

### ZCR

Zero-crossing rate measures how frequently the signal crosses zero — a proxy for spectral brightness/noisiness. Low ZCR = bass-dominated (kick). High ZCR = high-frequency content (hi-hat, noise).

```
ZCR = count of sign changes / (samples.Length − 1)
```

Returns 0 for inputs shorter than 2 samples.

---

## LevelMeter

**File:** `Processing/LevelMeter.cs`
**Class:** `internal sealed class LevelMeter`

### Responsibilities

Per-frame dBFS RMS and peak measurement with clipping detection. Feeds `LevelState` in `AudioSnapshot`.

### Algorithm

```
RmsDb      = 20 × log10(sqrt(mean(samples²)))   // dBFS
PeakDb     = 20 × log10(max(|samples|))          // dBFS
IsClipping = any |sample| > 1.0
```

True silence ≈ −96 dBFS. Typical music ≈ −20 to −6 dBFS.

### Public API

```csharp
LevelMeter()

LevelState Measure(float[] samples)
```

### Invariants

- `RmsDb` and `PeakDb` are always ≤ 0 for normalised input (samples in [−1, +1])
- `IsClipping` is independent of `RmsDb` — a single clipped sample in an otherwise quiet frame still sets it

---

## QuietTracker

**File:** `Processing/QuietTracker.cs`
**Class:** `internal sealed class QuietTracker`

### Responsibilities

Track how long the signal has been in a quiet or silent state. `Duration` is the primary signal — it prevents Show from reacting to brief dips between beats.

### Constants

| Constant | Value | Notes |
|---|---|---|
| `SilentThreshold` | 0.02 | Overall RMS below this = silent |
| `QuietThreshold` | 0.12 | Overall RMS below this = quiet (but not silent) |

### Behaviour

- `IsSilent` and `IsQuiet` use separate thresholds — a silent signal is also quiet (0.02 < 0.12), but not vice versa
- `Duration` accumulates while `IsQuiet || IsSilent`. Resets to 0 on the first frame where `intensity ≥ QuietThreshold`
- `Intensity` = the raw `Overall` value passed in — no transformation

### Public API

```csharp
QuietTracker()

QuietState Update(float intensity, float deltaSeconds)
```

### Invariants

- `Duration` is always ≥ 0
- `IsSilent` implies `IsQuiet` (0.02 < 0.12)
- `Duration` resets on the first frame where `intensity ≥ QuietThreshold`

---

## EnergyEstimator

**File:** `Processing/EnergyEstimator.cs`
**Class:** `internal sealed class EnergyEstimator`

### Responsibilities

Derive band ratios, energy trend (delta), and section classification from per-frame `EnergyState`. Consumes `EnergyAnalyser` output — never touches magnitudes or raw samples.

### Constants

| Constant | Value | Notes |
|---|---|---|
| `ShortTermAlpha` | 0.95 | Exponential smoothing for ~200 ms window |
| `LongTermAlpha` | 0.998 | Exponential smoothing for ~8 s baseline |
| `LowEnergyThreshold` | 0.05 | Overall below this (linear) = LowEnergy state |

### Band Ratio Computation

```
total       = SubBass + Bass + LowMid + Mid + HighMid + High + Air + ε
BassRatio   = (SubBass + Bass) / total
MidRatio    = (LowMid + Mid + HighMid) / total
HighRatio   = (High + Air) / total
```

### Energy Delta

```
shortTermEnergy = exponentialSmooth(energy.Overall, ShortTermAlpha)
longTermEnergy  = exponentialSmooth(energy.Overall, LongTermAlpha)
EnergyDelta     = clamp((shortTermEnergy − longTermEnergy) / (longTermEnergy + ε), −1, 1)
```

Positive = currently louder than recent baseline. Negative = currently quieter.

### Section State Machine

Classifies `Unknown`, `Silent`, `LowEnergy`, and `Groove` only. Aurora.Audio deliberately does not classify musical structure (builds, drops, breakdowns) — these require genre-specific threshold tuning that does not generalise. Compose `EnergyDelta`, `BassRatio`, `Transient`, and `Percussion` signals in Aurora.Show instead.

```
Unknown ──► Silent       (FrameFlags.Silence set)
Silent  ──► LowEnergy    (energy returns above noise floor)
LowEnergy ──► Groove     (EnergyDelta rises above LowEnergyThreshold)
Groove  ──► LowEnergy    (EnergyDelta falls below LowEnergyThreshold for sustained period)
Any     ──► Silent       (FrameFlags.Silence set)
```

`SectionConfidence` is `1.0` for `Silent` and `LowEnergy` (these are reliable). For `Groove` it reflects EnergyDelta stability — typically 0.6–0.9 on clean EDM material.

### Public API

```csharp
EnergyEstimator(int sampleRate, int hopSize = 512)

(float bassRatio, float midRatio, float highRatio,
 float energyDelta,
 MusicEnergyState section, float sectionConfidence)
    Update(EnergyState energy, float deltaSeconds)
```

---

## PercussionDetector

**File:** `Processing/PercussionDetector.cs`
**Class:** `internal sealed class PercussionDetector`

### Responsibilities

Classify individual percussion hits into kick, snare, hi-hat, and impact using frequency-band flux signals, ZCR gating, and adaptive thresholds. Return smoothed strength values with onset booleans, per-type density, and an overall confidence score.

### Constants

| Constant | Value | Notes |
|---|---|---|
| `KickZcrMax` | 0.15 | Kick requires low ZCR (bass-dominated signal) |
| `SnareZcrMin` | 0.15 | Snare requires moderate ZCR |
| `HatZcrMin` | 0.30 | Hi-hat requires high ZCR (high-frequency content) |
| `HatEnergyMin` | 0.02 | Hat requires minimum high-band energy |
| `KickBassRatioMin` | 0.30 | Kick: bass flux must be ≥ 30% of spectral flux |
| `SnareBassRatioMax` | 0.50 | Snare: bass flux must be < 50% of mid flux |
| `ImpactMinBandRiseCount` | 8 | Impact: at least 8 of 16 bands must rise simultaneously |
| `ImpactFluxThreshold` | 2.0 | Impact: full-spectrum flux must exceed 2× adaptive baseline |
| `KickRefractoryMs` | 150 ms | Minimum time between kick detections |
| `SnareRefractoryMs` | 100 ms | Minimum time between snare detections |
| `HatRefractoryMs` | 80 ms | Minimum time between hi-hat detections |
| `ImpactRefractoryMs` | 400 ms | Minimum time between impact detections |
| `StrengthAttackMs` | 5 ms | Fast attack — same for all types |
| `KickDecayMs` | 150 ms | Kick strength decay time constant |
| `SnareDecayMs` | 100 ms | Snare strength decay time constant |
| `HatDecayMs` | 60 ms | Hi-hat strength decay (fast — hats are brief) |
| `ImpactDecayMs` | 200 ms | Impact strength decay (long — sustain through crash) |
| `WarmupFrames` | 16 | Returns null for first 16 frames |
| `MidBinStart` | 43 | ≈ 250 Hz at 44100 Hz / 2048 FFT |
| `MidBinEnd` | 172 | ≈ 1000 Hz |
| `HighBinStart` | 172 | ≈ 1000 Hz |
| `HighBinEnd` | 344 | ≈ 2000 Hz |
| `DensityWindowS` | 2.0 s | Window for per-type onset density calculation |

### Detection Algorithm

Each percussion type uses a gate chain:

```
1. Refractory check     — time since last detection must exceed refractory period
2. ZCR gate             — frequency character must match type (low/mid/high ZCR)
3. Flux ratio gate      — frequency content must be dominated by the expected band
4. Adaptive threshold   — flux must exceed (mean + 1.5 × stddev) of recent history
5. Strength             — (flux − threshold) / (recentPeak − threshold), clamped [0, 1]
```

**Kick:** `bassFlux` signal, ZCR < 0.15, bass/spectral ratio > 30%, adaptive threshold over 2-second bass flux history.

**Snare:** `midFlux` (bins 43–172), ZCR > 0.15, bass/mid ratio < 50%, adaptive threshold over 5-second mid flux history.

**Hi-Hat:** `highFlux` (bins 172–344), ZCR > 0.30, high-band energy > 0.02, adaptive threshold over 5-second high flux history.

**Impact:** `spectralFlux` (full spectrum), count of simultaneously rising bands ≥ 8, full-flux norm > 2× adaptive baseline, 400 ms refractory.

### Strength Smoothing

Asymmetric exponential smoothing — fast attack (5 ms), per-type decay:

```
timeConstant = target > current ? AttackMs : DecayMs[type]
alpha        = 1 − exp(−frameStep / timeConstant)
strength     = alpha × target + (1 − alpha) × current
```

This makes hits feel instantaneous but fade naturally. Use strength values for continuous intensity modulation; use `IsKick`/`IsSnare`/`IsHiHat`/`IsImpact` for precise single-frame responses.

### Density

```
density[type] = onsetCount[type](trailing 2 s) / 2.0   // onsets per second
```

`KickDensity` ~ 1–2/s on typical 4/4 EDM (one kick per beat at 120–128 BPM).
`HiHatDensity` ~ 4–8/s on typical 4/4 EDM (8th or 16th note hat pattern).

### Confidence

Overall confidence is derived from the coefficient of variation (CV) of the combined bass/mid/high flux histories. High variance in flux = unpredictable signal = lower confidence.

```
combined   = bassFluxHistory + midFluxHistory + highFluxHistory
CV         = stdDev(combined) / mean(combined)
Confidence = clamp(1 − CV, 0, 1)
```

Returns 0 until all three flux histories have ≥ 8 entries.

### Public API

```csharp
PercussionDetector(int sampleRate, int fftSize = 2048, int hopSize = 512)

// Returns null during warmup (first 16 frames) or when isSilent is true.
// During silence, strengths decay toward zero at the normal release rate — no abrupt snap.
PercussionState? Process(
    float[] magnitudes,
    float bassFlux,
    float spectralFlux,
    float zcrRate,
    DateTimeOffset timestamp,
    bool isSilent)
```

### Invariants

- Returns `null` for exactly the first `WarmupFrames` (16) frames regardless of signal content
- Returns `null` whenever `isSilent` is true
- All strength values are clamped to [0, 1]
- All density values are ≥ 0
- Confidence is clamped to [0, 1]
- `bassFlux` input must come from `OnsetDetector` — not recomputed internally
- `IsImpact` will not fire during warmup or silence even if flux thresholds are exceeded
