# Aurora.Audio — Verification

Test strategy, invariants, and acceptance criteria for Aurora.Audio. One test file per Processing component. Tests live in `Aurora.Audio.Tests/`.

---

## Test Project Setup

```
Aurora.Audio.Tests/
    GlobalUsings.cs                 ← global using Xunit; FluentAssertions; Aurora.Audio; Aurora.Audio.Processing;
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

Test helpers:

```csharp
// Silence
static float[] Silence(int length = 2048) => new float[length];

// Pure sine wave at given frequency
static float[] Sine(float freq, int length, int sampleRate = 44100)
{
    var s = new float[length];
    for (int i = 0; i < length; i++)
        s[i] = (float)Math.Sin(2.0 * Math.PI * freq * i / sampleRate);
    return s;
}

// Impulse at position
static float[] Impulse(int position, int length = 2048)
{
    var s = new float[length];
    if (position < length) s[position] = 1f;
    return s;
}

// Simulate a periodic kick at given BPM
static IEnumerable<float[]> PeriodicKickFrames(float bpm, int frameCount,
    int sampleRate = 44100, int frameSize = 512)
{
    int samplesPerBeat = (int)(60f / bpm * sampleRate);
    for (int f = 0; f < frameCount; f++)
    {
        var frame = new float[frameSize];
        int frameStart = f * frameSize;
        for (int k = 0; k * samplesPerBeat < frameStart + frameSize; k++)
        {
            int kickPos = k * samplesPerBeat - frameStart;
            if (kickPos >= 0 && kickPos < frameSize)
                frame[kickPos] = 0.8f;
        }
        yield return frame;
    }
}

// Simulate timestamps at a given frame rate
static DateTimeOffset FrameTime(int frameIndex, int hopSize = 512, int sampleRate = 44100)
    => DateTimeOffset.UtcNow.AddSeconds((double)frameIndex * hopSize / sampleRate);
```

---

## EnergyAnalyser Tests

### Invariant tests

```csharp
[Fact] Analyse_Silence_OverallNearZero()
// energy.Overall < 0.01 on silence input

[Fact] Analyse_AllValues_Clamped01()
// All EnergyState floats ∈ [0, 1]
// All Spectrum[i] ∈ [0, 1] for i in 0..63

[Fact] Analyse_SpectrumBands_AlwaysCount64()
// Spectrum has exactly 64 bands — InlineArray size is fixed

[Fact] Analyse_MagnitudesLength_Is1024()
// out magnitudes has Length == 1024 (FftSize / 2)

[Fact] Analyse_Percussion_AlwaysNull()
// EnergyAnalyser never populates Percussion — PercussionDetector owns this

[Fact] Analyse_BassRatio_AlwaysZeroFromAnalyser()
// EnergyAnalyser returns BassRatio = 0 — EnergyEstimator fills it in
```

### Behaviour tests

```csharp
[Fact] Analyse_Sine440Hz_MidBandNonZero()
// 440 Hz tone → energy.Mid > 0

[Fact] Analyse_Sine60Hz_BassNonZero()
// 60 Hz tone → energy.Bass > 0

[Fact] Analyse_Sine60Hz_SubBassNonZero()
// 60 Hz tone → energy.SubBass > 0 (60 Hz is at the SubBass/Bass boundary)

[Fact] Analyse_Transient_DetectedOnSuddenOnset()
// Prime with 5× silence frames → loud sine frame → Transient.IsHit == true

[Fact] Analyse_Transient_NotDetectedOnSteadySignal()
// 10 consecutive identical sine frames → Transient.IsHit == false on later frames

[Fact] ComputeZcr_Silence_ReturnsZero()
// ZCR of silence = 0

[Fact] ComputeZcr_HighFreqSine_ReturnsHighValue()
// 10 kHz sine → ZCR > 0.3

[Fact] ComputeZcr_LowFreqSine_ReturnsLowValue()
// 60 Hz sine → ZCR < 0.05
```

---

## LevelMeter Tests

```csharp
[Fact] Measure_Silence_RmsDbVeryLow()
// float[] of zeros → RmsDb < -90 (near -96 dBFS floor)

[Fact] Measure_FullScale_RmsDbNearZero()
// All samples = 1.0 → RmsDb ≈ 0

[Fact] Measure_NotClipping_OnNormalSignal()
// All |samples| ≤ 1.0 → IsClipping == false

[Fact] Measure_IsClipping_OnOverdriveSignal()
// Any |sample| > 1.0 → IsClipping == true

[Fact] Measure_PeakDb_HigherThanRmsDb()
// For any non-silence signal PeakDb ≥ RmsDb
```

---

## QuietTracker Tests

```csharp
[Fact] Update_Silence_IsSilentAndIsQuiet()
// intensity = 0 → IsSilent = true, IsQuiet = true

[Fact] Update_QuietSignal_NotSilentButIsQuiet()
// intensity = 0.06 (between 0.02 and 0.12) → IsSilent = false, IsQuiet = true

[Fact] Update_LoudSignal_NeitherQuietNorSilent()
// intensity = 0.5 → IsSilent = false, IsQuiet = false

[Fact] Update_Duration_AccumulatesWhileQuiet()
// Call with intensity = 0 for 3 frames at 1/86s each → Duration ≈ 3/86

[Fact] Update_Duration_ResetsWhenLoud()
// 3 quiet frames → 1 loud frame → Duration == 0

[Fact] Update_Intensity_ReflectsInput()
// Intensity == the value passed in, no transformation

[Fact] Update_IsSilentImpliesIsQuiet()
// Whenever IsSilent, IsQuiet must also be true
```

---

## EnergyEstimator Tests

```csharp
[Fact] Update_Silence_SectionIsSilent()
// FrameFlags.Silence set → Section = MusicEnergyState.Silent

[Fact] Update_LowEnergy_SectionIsLowEnergy()
// Overall = 0.03 (below LowEnergyThreshold) → Section = LowEnergy after warmup

[Fact] Update_LoudSignal_SectionIsGroove()
// Overall = 0.5 sustained → Section = Groove after warmup

[Fact] Update_BassRatio_SumsToOne()
// BassRatio + MidRatio + HighRatio ≈ 1.0 (within floating-point tolerance)

[Fact] Update_BassHeavySignal_BassRatioHigh()
// Sine at 80 Hz → BassRatio > MidRatio, BassRatio > HighRatio

[Fact] Update_EnergyDelta_PositiveOnSuddenLoudness()
// 20 quiet frames → sudden loud frame → EnergyDelta > 0

[Fact] Update_EnergyDelta_NegativeOnSuddenQuiet()
// 20 loud frames → sudden quiet frame → EnergyDelta < 0

[Fact] Update_SectionConfidence_NonZeroAfterWarmup()
// After 30 frames of steady signal → SectionConfidence > 0
```

---

## OnsetDetector Tests

```csharp
[Fact] ProcessFrame_Silence_NoOnsets()
// 20 frames of silence → isOnset never true

[Fact] ProcessFrame_SuddenLoudFrame_DetectsOnset()
// 10 silence frames → 1 sudden loud frame → isOnset = true within 2 frames
// (one-frame delay: onset detected on frame after the peak)

[Fact] ProcessFrame_Refractory_PreventsDoubleOnset()
// Two consecutive loud frames after silence → only one onset within 150ms

[Fact] ProcessFrame_BassFlux_NonZeroOnLowFreq()
// Frame with energy in bass bins → bassFlux > 0

[Fact] ProcessFrame_SpectralFlux_NonZeroOnChange()
// Two different frames → spectralFlux > 0

[Fact] ProcessFrame_NormBassFlux_HighOnBassTransient()
// Several quiet frames then sudden bass frame → normBassFlux > 1.5

[Fact] ProcessFrame_OnsetDensity_IncreasesWithOnsets()
// Simulate 10 onsets in 2 seconds → onsetDensity ≈ 5/s

[Fact] ProcessFrame_OnsetStrength_PositiveOnOnset()
// When isOnset = true → onsetStrength > 0
```

---

## BeatTracker Tests

### State machine

```csharp
[Fact] Process_InitialState_ReliabilityNone()
// Fresh BeatTracker → reliability = None, bpm.Bpm = 0

[Fact] Process_FourBassOnsets_EntersCandidateState()
// Feed 4+ bass-weighted onset frames → bpm.Source = AudioAnalysis

[Fact] Process_EightStableBeats_EntersLockedState()
// Feed simulated kicks at 120 BPM for enough frames → reliability = Stable

[Fact] Process_TimeoutAfterSilence_ResetsToUnlocked()
// Lock tracker → silence for > 4 seconds → reliability = None

[Fact] Process_ConfidenceDrop_LockedToApproximate()
// Locked → inject random onsets to degrade confidence below 0.40 → reliability = Approximate
```

### BPM estimation

```csharp
[Fact] Process_Steady120Bpm_EstimatesNear120()
// Feed periodic bass onsets at 120 BPM → bpm.Bpm within ±5 of 120

[Fact] Process_Steady128Bpm_EstimatesNear128()
// Feed periodic bass onsets at 128 BPM → bpm.Bpm within ±5 of 128

[Fact] Process_HalfTimeKicks_DisambiguatesTo128()
// Feed kicks at 64 BPM (half-time) when locked at 128 → BPM stays near 128
```

### Beat pulses and phase

```csharp
[Fact] Process_BeatCount_Monotonic()
// BeatCount never decreases across any sequence of frames

[Fact] Process_BeatCount_ReflectsConfirmedBeats()
// N confirmed beat pulses → BeatCount == N

[Fact] Process_IsBeat_AtMostOncePerBeatInterval()
// IsBeat never fires twice within MinBeatInterval = 60000/MaxBpm ms

[Fact] Process_Phase_Between0And1_WhenLocked()
// When reliability = Stable → beat.Phase ∈ [0, 1) on every frame

[Fact] Process_Phase_ZeroWhenUnlocked()
// When reliability = None → beat.Phase == 0

[Fact] Process_Phase_IncreasesMonotonically_BetweenBeats()
// Between two consecutive IsBeat = true frames, Phase increases each frame
```

### Bar counting

```csharp
[Fact] Process_BeatInBar_CyclesOneTo4()
// After 8 confirmed beats → BeatInBar cycles 1, 2, 3, 4, 1, 2, 3, 4

[Fact] Process_IsBarBoundary_OnlyOnBeat1()
// IsBarBoundary = true only when BeatInBar == 1

[Fact] Process_BeatInBar_ZeroBeforeFirstBeat()
// Fresh tracker with no confirmed beats → BeatInBar == 0
```

### Reliability

```csharp
[Fact] Process_Silence_ReliabilityNone()
// All-silent input → reliability = None

[Fact] Process_Stability_IncreasesWithConsistentTempo()
// 30 seconds of steady 120 BPM → bpm.Stability > 0.7
```

---

## PercussionDetector Tests

### Warmup

```csharp
[Fact] Process_First16Frames_ReturnsNull()
// First 16 calls always return null regardless of input

[Fact] Process_Frame17_ReturnsNonNull()
// 17th call returns PercussionState (may be all zeros but not null)
```

### Silence

```csharp
[Fact] Process_SilentInput_ReturnsNull()
// isSilent = true → returns null

[Fact] Process_SilenceAfterDetection_StrengthsDecay()
// Kick detected → subsequent isSilent frames → KickStrength decreases over time (not instant snap)
```

### Output invariants

```csharp
[Fact] Process_AllStrengths_Clamped01()
// KickStrength, SnareStrength, HiHatStrength, ImpactStrength ∈ [0, 1]

[Fact] Process_Confidence_Clamped01()
// Confidence ∈ [0, 1]

[Fact] Process_AllDensities_NonNegative()
// KickDensity, SnareDensity, HiHatDensity ≥ 0
```

### Detection

```csharp
[Fact] Process_BassHeavyLowZcrFrame_KickStrengthRises()
// Frame with high bass flux, low ZCR, bass-dominated → KickStrength > 0 after warmup

[Fact] Process_HighFreqHighZcrFrame_HatStrengthRises()
// Frame with high high-freq flux, high ZCR, high energy → HiHatStrength > 0

[Fact] Process_Refractory_KickNotFiredTwiceIn150ms()
// Two consecutive kick frames → IsKick only fires once within 150ms

[Fact] Process_IsKick_OnlyOnDetectionFrame()
// IsKick = true only on the exact frame where kick was detected, false immediately after

[Fact] Process_IsImpact_OnBroadbandTransient()
// Frame with simultaneous energy rise across ≥ 8 bands → IsImpact = true after warmup

[Fact] Process_StrengthDecay_DecreasesAfterHit()
// Kick detected → subsequent non-silent frames → KickStrength decreases monotonically
```

---

## OnsetEnvelopeAutocorrelator Tests (Detector B)

### Invariants

```csharp
[Fact] DetectorB_First3Seconds_IsNotActive()
// First ~258 frames (3 s × 86 Hz) → IsActive = false on every output

[Fact] DetectorB_Silence_ConfidenceZero()
// isSilent = true → output.Confidence == 0 regardless of prior history

[Fact] DetectorB_Confidence_Clamped01()
// output.Confidence ∈ [0, 1] always

[Fact] DetectorB_Bpm_ZeroWhenNotActive()
// IsActive = false → output.Bpm == 0
```

### Behaviour

```csharp
[Fact] DetectorB_PeriodicOnsets_EstimatesNearTrueBpm()
// Feed synthetic periodic onset pulses at 120 BPM for 6 seconds
// → output.Bpm within ±8 of 120 after warmup
// → output.Confidence > 0.5

[Fact] DetectorB_PeriodicOnsets_HighConfidenceOnRegularSignal()
// Perfectly periodic OnsetStrength pulses at 128 BPM for 8 seconds
// → output.Confidence > 0.6

[Fact] DetectorB_TwoSimultaneousBpms_LowConfidence()
// Alternate two different onset periods (120 BPM and 140 BPM frames)
// → output.Confidence < 0.35 (ambiguous — two peaks in ACF)

[Fact] DetectorB_SparseOnsets_ReducedConfidence()
// Feed onsets at 0.3/s (below MinOnsetDensityForEstimate)
// → output.Confidence < 0.4

[Fact] DetectorB_WorksDuringBassLightSection()
// All frames have zero bassFlux but periodic non-zero OnsetStrength
// → IsActive = true after warmup, Bpm estimate present
// (this is the key advantage over Detector A)
```

---

## EnergyPeriodicityDetector Tests (Detector C)

### Invariants

```csharp
[Fact] DetectorC_First8Seconds_IsNotActive()
// First ~688 frames (8 s × 86 Hz) → IsActive = false

[Fact] DetectorC_Silence_ConfidenceZero()
// isSilent = true → output.Confidence == 0

[Fact] DetectorC_FlatEnergy_ConfidenceZero()
// Constant-value OverallEnergy (no modulation) → pulsation check fails
// → output.Confidence < 0.1

[Fact] DetectorC_Confidence_Clamped01()
// output.Confidence ∈ [0, 1] always
```

### Behaviour

```csharp
[Fact] DetectorC_PeriodicEnergyModulation_EstimatesBpm()
// Feed OverallEnergy sinusoidally modulated at 120 BPM for 12 seconds
// → output.Bpm within ±8 of 120 after warmup
// → output.Confidence > 0.4

[Fact] DetectorC_WorksWithoutAnyOnsets()
// All frames have IsOnset = false, OnsetStrength = 0
// but OverallEnergy pulses periodically
// → IsActive = true after warmup, Bpm estimate present
// (key advantage: works when B and A have no onset signal)

[Fact] DetectorC_HighReverbFlat_ReducedConfidence()
// Energy varies slowly with no periodic modulation
// → pulsation below threshold → Confidence < 0.15
```

---

## RhythmFusionEngine Tests

### Invariants

```csharp
[Fact] Fusion_AllDetectorsInactive_ReliabilityNone()
// All three detectors produce IsActive = false
// → reliability = RhythmReliability.None

[Fact] Fusion_BeatCount_NeverDecrements()
// BeatCount from fusion output never decreases across any frame sequence

[Fact] Fusion_Phase_Between0And1_WhenAnyDetectorActive()
// At least one detector active → Phase ∈ [0, 1) on every frame

[Fact] Fusion_Phase_NeverResetsToZero_MidSession()
// Phase must never jump to exactly 0 while any detector is still active

[Fact] Fusion_BpmChange_RateLimited()
// Even if weightedBpm jumps 20 BPM instantly, fusedBpm changes by ≤ MaxBpmStepPerFrame per frame

[Fact] Fusion_FusedBpm_Clamped_MinMaxBpm()
// fusedBpm always ∈ [MinBpm, MaxBpm]
```

### Agreement and confidence

```csharp
[Fact] Fusion_ThreeDetectorsAgree_HigherConfidence()
// A, B, C all report 128 BPM with confidence 0.6
// → fused confidence > 0.6 (agreement bonus applied)

[Fact] Fusion_TwoDetectorsDisagree_LowerConfidence()
// Detector A: 128 BPM, Detector B: 140 BPM (> DisagreementBandBpm apart)
// → fused confidence lower than either individual confidence

[Fact] Fusion_InactiveDetector_DoesNotCountAsDisagreement()
// Detector A: 128 BPM confidence 0.8, Detector B inactive, Detector C inactive
// → no disagreement penalty; fused confidence close to Detector A's

[Fact] Fusion_StaleDetector_ExcludedFromAgreement()
// Detector B last updated > 4 s ago → treated as inactive
// → fused output does not include B's stale BPM
```

### Phase continuity

```csharp
[Fact] Fusion_PhaseKeepsAdvancing_WhenDetectorAInactive()
// Detector A reports IsActive = false (Unlocked) for 30 frames
// Detector B active with Bpm = 128, confidence = 0.6
// → Phase advances monotonically across those 30 frames
// → IsBeat = false throughout (no beat events without Detector A)

[Fact] Fusion_PhaseReturnsSmoothly_WhenDetectorAReturns()
// Detector A inactive for 10 frames, then reactivates at same phase position
// → no phase discontinuity > TempoToleranceFactor at reactivation frame
```

### Reliability derivation

```csharp
[Fact] Fusion_Stable_RequiresDetectorALockedPlusOneOtherAgreeing()
// Detector A: Locked, confidence 0.80; Detector B: 128 BPM, confidence 0.50
// → reliability = Stable

[Fact] Fusion_Approximate_WhenOnlyDetectorAActive()
// Detector A: Locked, confidence 0.75; B and C both inactive
// → reliability = Approximate (only one detector — no corroboration)

[Fact] Fusion_None_WhenAllDetectorsLowConfidence()
// All detectors confidence < 0.25
// → reliability = None

[Fact] Fusion_ConfidenceDecays_WhenDetectorAInactiveOnly()
// Detector A inactive, B and C both inactive
// → fusedConfidence decays by PhaseHoldDecayPerFrame each frame
```

### BPM thrash prevention

```csharp
[Fact] Fusion_SmallBpmChange_AppliesImmediately()
// weightedBpm changes by 1.5 BPM → accepted on same frame

[Fact] Fusion_LargeBpmChange_RequiresMultipleFrames()
// weightedBpm jumps 15 BPM → not accepted until 8 frames of agreement
// → fusedBpm stays near original for at least 7 frames

[Fact] Fusion_BpmCandidateRejected_OnSingleFrameSpike()
// One frame: all detectors report 150 BPM (previously 128)
// Next frame: detectors return to 128 BPM
// → fusedBpm never reaches 150 BPM
```

---

## Integration Tests: Full Pipeline

```csharp
[Fact] Pipeline_SteadyKickAt128Bpm_ProducesStableReliability()
// Simulate AudioService.CaptureLoop manually (all 8 components instantiated):
// Feed ~800 frames of periodic 128 BPM kicks (enough for Detector C warmup)
// → final reliability = Stable
// → bpm.Bpm within ±10 of 128
// → beat.BeatCount > 0
// → Percussion.KickStrength > 0 after warmup
// → beat.Phase ∈ [0, 1) when Stable

[Fact] Pipeline_BassLightBreakdown_MaintainsApproximateReliability()
// Feed 300 frames of silence on bass bands (bassFlux = 0)
// but periodic OnsetStrength pulses at 128 BPM
// → Detector A may be Unlocked/Candidate; Detector B should be active
// → reliability ≠ None (Detector B provides corroborating BPM evidence)
// → reliability ∈ {Approximate, Stable}
// → Phase continues advancing (not frozen)

[Fact] Pipeline_DetectorA_LosesLock_PhaseDoesNotJumpToZero()
// Lock the pipeline at 128 BPM
// Then feed 50 frames of silence (Detector A will lose lock)
// → Phase never becomes exactly 0.0 during the silence period
// → Phase advances monotonically while any detector remains active

[Fact] Pipeline_DjTransition_ConfidenceDrops_NotCrashes()
// Feed alternating frames at 120 BPM and 140 BPM onsets (simulating crossfade)
// → reliability degrades to Approximate or None (not crash/exception)
// → fusedBpm does not oscillate between 120 and 140 rapidly

[Fact] Pipeline_Silence_QuietStatePopulated()
// Feed silence frames → Quiet.IsSilent = true, Quiet.Duration > 0
// → FrameFlags.Silence set

[Fact] Pipeline_FrameId_Monotonic()
// FrameId increments by 1 each frame

[Fact] Pipeline_SessionId_ConsistentWithinSession()
// All snapshots from one CaptureLoop run share the same SessionId

[Fact] Pipeline_BandRatios_SumToOne()
// BassRatio + MidRatio + HighRatio ≈ 1.0 on any non-silence frame

[Fact] Pipeline_LevelState_ClippingDetected()
// Feed samples with |sample| > 1.0 → snapshot.Level.IsClipping = true
// → FrameFlags.Clipped set

[Fact] Pipeline_PercussionDensity_ReflectsOnsets()
// Feed 4 kick onsets per second → Percussion.KickDensity ≈ 4 after 2 seconds
```

---

## Acceptance Criteria

A coding pass on Aurora.Audio is considered complete when:

- [ ] `dotnet test Aurora.Audio.Tests` passes with 0 failures
- [ ] All invariant tests pass for all 8 Processing components
- [ ] `Pipeline_SteadyKickAt128Bpm_ProducesStableReliability` passes
- [ ] `Pipeline_BassLightBreakdown_MaintainsApproximateReliability` passes
- [ ] `Pipeline_DetectorA_LosesLock_PhaseDoesNotJumpToZero` passes
- [ ] `Fusion_LargeBpmChange_RequiresMultipleFrames` passes
- [ ] `dotnet build Aurora.Audio` produces 0 errors, 0 warnings
- [ ] No test uses `Thread.Sleep` — all timing is simulated via `DateTimeOffset` inputs and `deltaSeconds` parameters
- [ ] No test reaches into Processing component internals — all assertions use public outputs only
- [ ] `RhythmFusionEngine` tests pass with all three detectors active, B only, C only, and all inactive scenarios

---

## What Not to Test

- Internal state of `BeatTracker` (lock state enum, BPM history buffer) — test the outputs, not the internals
- NAudio FFT correctness — that is NAudio's concern
- Exact BPM values — always use ±5 BPM tolerance or wider
- Frame-exact beat timing — always use a window of 1–2 frames tolerance
- `EnergyEstimator` section state before 20 frames — the short/long term smoothing needs warmup
