namespace Aurora.Audio.Processing;

/// <summary>
/// Combines output from Detectors A, B, and C into the single published rhythm result.
/// </summary>
/// <remarks>
/// Responsibilities:
/// <list type="number">
///   <item>Confidence²-weighted BPM average across active detectors.</item>
///   <item>Anti-thrash gate: prevents single-detector BPM spikes from corrupting the fused value.</item>
///   <item>Asymmetric confidence smoothing (fast attack, slow decay).</item>
///   <item>Phase continuity: when Detector A is inactive, advances a held phase accumulator.</item>
///   <item>Reliability derivation from multi-detector agreement.</item>
/// </list>
///
/// Critical invariant: the fusion engine never synthesises beat pulses.
/// <see cref="BeatState.IsBeat"/> and <see cref="BeatState.BeatCount"/> come exclusively from Detector A.
/// </remarks>
internal sealed class RhythmFusionEngine
{
    // Detectors below this confidence contribute nothing to the weighted average.
    private const float MinConfidenceThreshold = 0.10f;

    // A detector that hasn't updated in 4 s is treated as inactive (covers silence and track breaks).
    private const float StaleTimeoutS          = 4.0f;

    // Two detectors are "agreeing" if their BPMs are within ±3 BPM of each other.
    // ±3 BPM covers normal IBI jitter and minor tempo drift without merging harmonics.
    private const float AgreementBandBpm       = 3.0f;

    // Confidence modifiers when detectors agree or disagree strongly.
    private const float AgreementBonus         = 0.15f;
    private const float DisagreementPenalty    = 0.20f;

    // Asymmetric confidence smoothing: attack τ = 0.5 s, decay τ = 2 s.
    // Fast attack: confidence rises quickly when detectors agree (avoid delaying beat sync).
    // Slow decay: confidence falls slowly when a detector drops out (hold stable through brief gaps).
    private const float ConfidenceAttackTauS   = 0.5f;
    private const float ConfidenceDecayTauS    = 2.0f;

    // BPM anti-thrash gate tiers:
    // Tiny  (< 2 BPM):  accept immediately — normal IBI jitter.
    // Small (2–5 BPM):  require 3 frames of consistent evidence at 0.60 agreement.
    // Large (5–10 BPM): require 5 frames at 0.75 agreement.
    // Huge  (> 10 BPM): require 8 frames at 0.90 agreement (near-unanimous).
    private const float BpmGateTiny            = 2.0f;
    private const float BpmGateSmall           = 5.0f;
    private const float BpmGateLarge           = 10.0f;
    private const int   BpmGateSmallFrames     = 3;
    private const int   BpmGateLargeFrames     = 5;
    private const int   BpmGateHugeFrames      = 8;
    private const float BpmGateSmallAgreement  = 0.60f;
    private const float BpmGateLargeAgreement  = 0.75f;
    private const float BpmGateHugeAgreement   = 0.90f;

    // Gate-accepted changes snap immediately; unconfirmed drift is rate-limited to 0.5 BPM/frame.
    // At 86 Hz this limits unconfirmed drift to ~43 BPM/s — fast enough for normal tempo variation,
    // slow enough to resist single-frame spikes from a transitioning second track.
    private const float MaxBpmStepPerFrame     = 0.5f;

    // When Detector A is inactive, fused confidence decays at 0.998/frame.
    // After 4 s (≈ 344 frames): confidence × 0.998^344 ≈ 0.50 — still visible, not yet zero.
    private const float PhaseHoldDecayPerFrame = 0.998f;

    // Detector A must have confidence ≥ 0.15 to drive phase; below this it is treated as inactive.
    private const float MinPrimaryThreshold    = 0.15f;

    // Newly active Detectors B and C ramp in over 2 s to avoid perturbing a stable fused BPM.
    private const float MaturityRampS          = 2.0f;

    private readonly float _frameRate;
    private float _fusedBpm = 120f;
    private float _fusedConfidence;
    private bool  _hasBpm;
    private long  _lastPublishedBeatCount;
    private int   _lastPublishedBeatInBar;
    private float _publishedPhase;
    private DateTimeOffset _heldLastBeatAt = DateTimeOffset.MinValue;

    // BPM gate state
    private float _pendingBpm;
    private int   _pendingFrames;
    private int   _inactiveFrames;

    // Maturity tracking for B and C
    private DateTimeOffset _bActiveSince = DateTimeOffset.MinValue;
    private DateTimeOffset _cActiveSince = DateTimeOffset.MinValue;
    private bool _bWasActive, _cWasActive;

    private readonly float[] _bpmHistory = new float[30];
    private int _bhHead, _bhCount;

    // TempoState hysteresis — how long we've been below the Locked threshold after being Locked
    private const float LockedHysteresisS = 4.0f;
    private bool  _wasLocked;
    private float _lockedHysteresisAccum;

    public RhythmFusionEngine(int sampleRate, int hopSize = 512)
    {
        _frameRate = (float)sampleRate / hopSize;
    }

    /// <summary>
    /// Fuse outputs from all three detectors into the published rhythm result.
    /// Called once per hop on the capture thread.
    /// </summary>
    public (BeatState beat, BpmState bpm, RhythmReliability reliability, TempoState tempo)
        Fuse(
            BeatState         detectorABeat,
            DetectorOutput    detectorA,
            RhythmReliability detectorAReliability,
            DetectorOutput    detectorB,
            DetectorOutput    detectorC,
            DateTimeOffset    timestamp)
    {
        float frameStep = 1f / _frameRate;

        // Step 1: Stale detection on B and C
        if (detectorB.IsActive && (timestamp - detectorB.LastUpdated).TotalSeconds > StaleTimeoutS)
            detectorB = default;
        if (detectorC.IsActive && (timestamp - detectorC.LastUpdated).TotalSeconds > StaleTimeoutS)
            detectorC = default;

        // Step 2a: Detector A — use the real DetectorOutput from BeatTracker
        var detA = detectorA with
        {
            IsActive = detectorA.Bpm > 0 && detectorA.Confidence >= MinConfidenceThreshold,
            LastUpdated = timestamp,
        };

        // Step 2b: Maturity ramp-in for B and C
        if (detectorB.IsActive)
        {
            if (!_bWasActive) { _bActiveSince = timestamp; _bWasActive = true; }
            float maturity = Math.Min(1f, (float)(timestamp - _bActiveSince).TotalSeconds / MaturityRampS);
            detectorB = detectorB with { Confidence = detectorB.Confidence * maturity };
        }
        else { _bWasActive = false; }

        if (detectorC.IsActive)
        {
            if (!_cWasActive) { _cActiveSince = timestamp; _cWasActive = true; }
            float maturity = Math.Min(1f, (float)(timestamp - _cActiveSince).TotalSeconds / MaturityRampS);
            detectorC = detectorC with { Confidence = detectorC.Confidence * maturity };
        }
        else { _cWasActive = false; }

        // Filter active detectors above threshold
        DetectorOutput[] allDets = [detA, detectorB, detectorC];
        var active = new List<DetectorOutput>(3);
        foreach (var d in allDets)
            if (d.IsActive && d.Confidence >= MinConfidenceThreshold) active.Add(d);

        if (active.Count == 0)
        {
            // Hold phase, decay confidence
            _fusedConfidence *= PhaseHoldDecayPerFrame;
            _publishedPhase = AdvanceHeldPhase(timestamp, frameStep);
            // After 2 seconds of inactivity, reset so next onset snaps immediately
            _inactiveFrames++;
            if (_inactiveFrames >= (int)(_frameRate * 2f))
                _hasBpm = false;
            return BuildOutput(timestamp, detectorABeat, false, _lastPublishedBeatCount,
                _lastPublishedBeatInBar, _publishedPhase, RhythmReliability.None, TempoState.Unlocked);
        }
        _inactiveFrames = 0;

        // Step 3: Confidence²-weighted BPM average
        float totalWeight = 0f, weightedBpm = 0f;
        foreach (var d in active)
        {
            float w = d.Confidence * d.Confidence;
            totalWeight  += w;
            weightedBpm  += d.Bpm * w;
        }
        weightedBpm /= totalWeight + 1e-9f;

        // Step 4: Agreement assessment
        float clusterWeight = ComputeClusterWeight(active, totalWeight);
        float agreementScore = clusterWeight;

        // Step 5: Raw fused confidence
        float rawConf = 0f;
        foreach (var d in active)
        {
            float w = d.Confidence * d.Confidence;
            rawConf += d.Confidence * w;
        }
        rawConf /= totalWeight + 1e-9f;

        if (agreementScore >= 0.80f) rawConf = Math.Min(1f, rawConf + AgreementBonus);
        if (agreementScore <= 0.40f) rawConf = Math.Max(0f, rawConf - DisagreementPenalty);

        // Step 6: Asymmetric confidence smoothing
        float attackAlpha = 1f - (float)Math.Exp(-frameStep / ConfidenceAttackTauS);
        float decayAlpha  = 1f - (float)Math.Exp(-frameStep / ConfidenceDecayTauS);
        float alpha       = rawConf > _fusedConfidence ? attackAlpha : decayAlpha;
        _fusedConfidence  = _fusedConfidence + alpha * (rawConf - _fusedConfidence);
        _fusedConfidence  = Math.Clamp(_fusedConfidence, 0f, 1f);

        // Step 7: BPM anti-thrash gate
        if (!_hasBpm) { _fusedBpm = weightedBpm; _hasBpm = true; }
        float bpmDelta = Math.Abs(weightedBpm - _fusedBpm);
        bool  accept   = false;
        if (bpmDelta < BpmGateTiny)
        {
            accept = true;
        }
        else if (bpmDelta < BpmGateSmall)
        {
            if (Math.Abs(weightedBpm - _pendingBpm) < 1.0f) _pendingFrames++;
            else { _pendingBpm = weightedBpm; _pendingFrames = 1; }
            accept = _pendingFrames >= BpmGateSmallFrames && agreementScore >= BpmGateSmallAgreement;
        }
        else if (bpmDelta < BpmGateLarge)
        {
            if (Math.Abs(weightedBpm - _pendingBpm) < 1.0f) _pendingFrames++;
            else { _pendingBpm = weightedBpm; _pendingFrames = 1; }
            accept = _pendingFrames >= BpmGateLargeFrames && agreementScore >= BpmGateLargeAgreement;
        }
        else
        {
            if (Math.Abs(weightedBpm - _pendingBpm) < 1.0f) _pendingFrames++;
            else { _pendingBpm = weightedBpm; _pendingFrames = 1; }
            accept = _pendingFrames >= BpmGateHugeFrames && agreementScore >= BpmGateHugeAgreement;
        }
        if (accept)
        {
            _pendingFrames = 0;
            // Snap immediately on acceptance — rate limit only applies to unconfirmed drift
            _fusedBpm = Math.Clamp(weightedBpm, 60f, 180f);
        }
        else
        {
            // Small confirmed drift: rate-limited smooth tracking
            float bpmStep = Math.Clamp(weightedBpm - _fusedBpm, -MaxBpmStepPerFrame, MaxBpmStepPerFrame);
            _fusedBpm = Math.Clamp(_fusedBpm + bpmStep, 60f, 180f);
        }
        // Step 8: Record accepted BPM in history (used by ComputeFusedStability)
        AddBpmHistory(_fusedBpm);

        // Step 9: Phase continuity
        bool detAActive = detA.IsActive && detectorA.Confidence >= MinPrimaryThreshold;
        bool isBeat     = false;
        long beatCount  = _lastPublishedBeatCount;
        int  beatInBar  = _lastPublishedBeatInBar;
        bool isBarBound = false;

        if (detAActive)
        {
            _publishedPhase           = detectorABeat.Phase;
            _heldLastBeatAt           = timestamp;
            isBeat                    = detectorABeat.IsBeat;
            beatCount                 = detectorABeat.BeatCount;
            beatInBar                 = detectorABeat.BeatInBar;
            isBarBound                = detectorABeat.IsBarBoundary;
            _lastPublishedBeatCount   = beatCount;
            _lastPublishedBeatInBar   = beatInBar;
        }
        else
        {
            _publishedPhase   = AdvanceHeldPhase(timestamp, frameStep);
            _fusedConfidence *= PhaseHoldDecayPerFrame;
        }

        // Step 10: Reliability derivation
        int nActiveAbove40 = 0;
        foreach (var d in active)
            if (d.Confidence >= 0.40f) nActiveAbove40++;

        RhythmReliability reliability;
        if (_fusedConfidence < 0.25f || nActiveAbove40 == 0)
            reliability = RhythmReliability.None;
        else if (_fusedConfidence < 0.45f || !detAActive)
            reliability = RhythmReliability.TransientOnly;
        else if (_fusedConfidence < 0.65f)
            reliability = RhythmReliability.Approximate;
        else
        {
            int otherAgreeing = 0;
            foreach (var d in new[] { detectorB, detectorC })
                if (d.IsActive && d.Confidence >= 0.40f
                    && Math.Abs(d.Bpm - _fusedBpm) <= AgreementBandBpm)
                    otherAgreeing++;
            bool aReliable       = detectorAReliability != RhythmReliability.None;
            bool sustainedLock   = _fusedConfidence >= 0.80f && ComputeFusedStability() >= 0.90f;
            // Stable if A is reliable plus at least one of B/C corroborates,
            // OR the fused BPM has been deeply stable for many frames with one corroborator.
            // B and C alone cannot produce Stable — Detector A is the beat-pulse authority.
            reliability = (aReliable && otherAgreeing >= 1) || (sustainedLock && aReliable && otherAgreeing >= 1)
                ? RhythmReliability.Stable
                : RhythmReliability.Approximate;
        }

        // Derive TempoState from fused confidence + stability — NOT from Detector A's internal lock.
        // Any combination of detectors can push the fused output into Locked territory.
        float bpmStability = ComputeFusedStability();
        bool lockCondition = _fusedConfidence >= 0.60f && bpmStability >= 0.65f;

        TempoState tempo;
        if (lockCondition)
        {
            tempo                   = TempoState.Locked;
            _wasLocked              = true;
            _lockedHysteresisAccum  = 0f;
        }
        else if (_fusedConfidence < 0.30f)
        {
            tempo      = TempoState.Unlocked;
            _wasLocked = false;
            _lockedHysteresisAccum = 0f;
        }
        else if (_wasLocked)
        {
            _lockedHysteresisAccum += frameStep;
            tempo = _lockedHysteresisAccum < LockedHysteresisS
                ? TempoState.Unstable
                : TempoState.Locking;
            if (_lockedHysteresisAccum >= LockedHysteresisS)
                _wasLocked = false;
        }
        else
        {
            tempo = TempoState.Locking;
        }

        return BuildOutput(timestamp, detectorABeat, isBeat, beatCount, beatInBar, _publishedPhase, reliability,
            tempo, isBarBound);
    }

    private float AdvanceHeldPhase(DateTimeOffset timestamp, float frameStep)
    {
        if (_heldLastBeatAt == DateTimeOffset.MinValue)
        {
            _heldLastBeatAt = timestamp;
            return _publishedPhase;
        }
        float intervalMs = 60000f / Math.Max(_fusedBpm, 1f);
        float elapsedMs  = (float)(timestamp - _heldLastBeatAt).TotalMilliseconds;
        return Math.Clamp((elapsedMs % intervalMs) / intervalMs, 0f, 0.9999f);
    }

    private static float ComputeClusterWeight(List<DetectorOutput> active, float totalWeight)
    {
        if (active.Count == 0 || totalWeight < 1e-9f) return 0f;
        float best = 0f;
        for (int i = 0; i < active.Count; i++)
        {
            float cluster = 0f;
            for (int j = 0; j < active.Count; j++)
            {
                if (Math.Abs(active[i].Bpm - active[j].Bpm) <= AgreementBandBpm)
                    cluster += active[j].Confidence * active[j].Confidence;
            }
            if (cluster > best) best = cluster;
        }
        return best / (totalWeight + 1e-9f);
    }

    private void AddBpmHistory(float bpm)
    {
        _bpmHistory[_bhHead % _bpmHistory.Length] = bpm;
        _bhHead++;
        if (_bhCount < _bpmHistory.Length) _bhCount++;
    }

    private float ComputeFusedStability()
    {
        if (_bhCount < 2) return 0f;
        float mean = 0f;
        for (int i = 0; i < _bhCount; i++)
            mean += _bpmHistory[(_bhHead - _bhCount + i) % _bpmHistory.Length];
        mean /= _bhCount;
        float v = 0f;
        for (int i = 0; i < _bhCount; i++)
        {
            float d = _bpmHistory[(_bhHead - _bhCount + i) % _bpmHistory.Length] - mean;
            v += d * d;
        }
        return Math.Clamp(1f - (float)Math.Sqrt(v / _bhCount) / 5f, 0f, 1f);
    }

    private (BeatState beat, BpmState bpm, RhythmReliability reliability, TempoState tempo)
        BuildOutput(
            DateTimeOffset timestamp,
            BeatState detABeat,
            bool isBeat, long beatCount, int beatInBar, float phase,
            RhythmReliability reliability,
            TempoState tempo,
            bool isBarBound = false)
    {
        float stability = ComputeFusedStability();
        var beat = new BeatState
        {
            IsBeat        = isBeat,
            BeatCount     = beatCount,
            Confidence    = _fusedConfidence,
            Stability     = stability,
            Phase         = phase,
            BeatInBar     = beatInBar,
            IsBarBoundary = isBarBound,
            BarIndex      = detABeat.BarIndex,
            Phrase4Index  = detABeat.Phrase4Index,
            Phrase8Index  = detABeat.Phrase8Index,
            Phrase16Index = detABeat.Phrase16Index,
        };
        var bpm = new BpmState
        {
            Bpm        = _fusedBpm,
            Confidence = _fusedConfidence,
            Stability  = stability,
            IsActive   = _fusedBpm > 0 && _fusedConfidence > 0,
        };
        return (beat, bpm, reliability, tempo);
    }
}
