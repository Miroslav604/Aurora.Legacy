namespace Aurora.Audio.Processing;

/// <summary>
/// Detector A — primary BPM estimator and beat pulse source.
/// </summary>
/// <remarks>
/// Uses a bass-weighted inter-onset interval (IOI) median for BPM estimation and a
/// phase-locked loop (PLL) to fire precise beat events. Manages a three-state lock
/// machine (Unlocked → Candidate → Locked) and counts bar boundaries.
///
/// Beat pulses (<see cref="BeatState.IsBeat"/>, <see cref="BeatState.BeatCount"/>) originate
/// exclusively from this class. The fusion engine never synthesises beats from Detectors B or C.
/// </remarks>
internal sealed class BeatTracker
{
    private const float MinBpm = 60f;   // hard BPM floor — slower tempos are not valid
    private const float MaxBpm = 180f;  // hard BPM ceiling

    // Candidate → Locked requires 8 consecutive accepted beats AND confidence ≥ 0.45.
    // 8 beats ≈ 2 bars at 120 BPM (≈ 4 s) — enough to confirm a stable tempo.
    // Threshold is 0.45 (not higher) because the ±15% beat acceptance window alone
    // produces enough IBI variance to keep confidence below 0.65 indefinitely.
    private const int   LockConfirmBeats    = 8;
    private const float LockThreshold       = 0.45f;

    // No bass-weighted onsets for 4 s → PLL loses its reference and resets to Unlocked.
    private const float UnlockTimeoutS      = 4.0f;

    private const int   BeatsPerBar         = 4;

    // PLL gains — dispatched by GetPllGain() per lock state and confidence.
    // Unlocked: no onsets yet, no correction needed.
    // Candidate: aggressive acquisition — quickly aligns phase to early onsets.
    // Locked: conservative inertia — resists off-beat snares and fills.
    // ReAlign: temporary higher gain when Locked but confidence has degraded.
    private const float PllGainUnlocked     = 0.00f;
    private const float PllGainCandidate    = 0.25f;
    private const float PllGainLocked       = 0.05f;
    private const float PllGainReAlign      = 0.15f;

    // Beat fires if phase is within ±15% of the expected interval end.
    // This allows small timing variations without missing the beat.
    private const float TempoToleranceFactor = 0.15f;

    // Locked → Candidate when confidence drops below 0.40.
    private const float ConfidenceLostThresh = 0.40f;

    // Retain last 16 IBIs for median BPM estimation — enough to be robust to outliers.
    private const int   IbiBufferDepth       = 16;
    private const float BpmStabilityThreshold = 3.0f; // BPM stddev above this → stability penalty

    // Median candidate BPM history for smoothing rapid small variations.
    private const int   CandidateBpmHistorySize = 8;
    // Stability computed over last 30 BPM values (~350 ms at 86 Hz).
    private const int   BpmHistorySize          = 30;

    // Bass-weighted onset gate: onset counts as "bass-weighted" if normBassFlux > 1.5
    // OR if bass flux accounts for ≥ 30% of total spectral flux.
    private const float BassWeightedNormThresh  = 1.5f;
    private const float BassWeightedRatioThresh = 0.30f;

    private enum LockState { Unlocked, Candidate, Locked }

    private readonly int _sampleRate;
    private readonly int _hopSize;

    private LockState _state = LockState.Unlocked;
    private float _beatIntervalMs = 60000f / 120f;
    private float _smoothedBpm;
    private DateTimeOffset _lastBeatAt;
    private DateTimeOffset _lastOnsetAt;
    private long  _beatCount;
    private int   _beatInBar;
    private int   _barIndex;          // cumulative bars since tracking started; resets on Unlocked
    private int   _stableBeatsCount;
    private float _confidence;
    private int   _acceptedBeatCount;

    private readonly float[] _ibiBuffer      = new float[IbiBufferDepth];
    private int _ibiHead, _ibiCount;

    private readonly float[] _candidateBpmHistory = new float[CandidateBpmHistorySize];
    private int _cbHead, _cbCount;

    private readonly float[] _bpmHistory = new float[BpmHistorySize];
    private int _bhHead, _bhCount;

    private bool _hasLastOnset;
    private DateTimeOffset _prevOnsetAt;

    public BeatTracker(int sampleRate, int hopSize = 512)
    {
        _sampleRate = sampleRate;
        _hopSize    = hopSize;
        _lastBeatAt = DateTimeOffset.MinValue;
        _lastOnsetAt = DateTimeOffset.MinValue;
    }

    public (BeatState beat, BpmState bpm, RhythmReliability reliability, DetectorOutput detectorOutput)
        Process(BeatFrame frame)
    {
        double elapsedSinceOnset = _hasLastOnset
            ? (frame.Timestamp - _lastOnsetAt).TotalSeconds : double.MaxValue;

        // Unlock timeout
        if (elapsedSinceOnset > UnlockTimeoutS && _state != LockState.Unlocked)
        {
            _state           = LockState.Unlocked;
            _stableBeatsCount = 0;
            _confidence      = 0f;
            _barIndex        = 0;
        }

        // Update onset history for IBIs
        bool isBassWeighted = frame.NormBassFlux > BassWeightedNormThresh
                           || (frame.BassFlux / (frame.SpectralFlux + 1e-9f)) > BassWeightedRatioThresh;

        if (frame.IsOnset && !frame.IsSilent)
        {
            if (_hasLastOnset && isBassWeighted)
            {
                float ibi = (float)(frame.Timestamp - _prevOnsetAt).TotalMilliseconds;
                if (ibi >= 100f && ibi <= 2000f)
                    AddIbi(ibi);
            }
            if (isBassWeighted)
            {
                _prevOnsetAt  = frame.Timestamp;
                _hasLastOnset = true;
            }
            _lastOnsetAt = frame.Timestamp;
        }

        // Estimate BPM from IBI median
        if (_ibiCount >= 4)
        {
            float medIbi = MedianIbi();
            float rawBpm = 60000f / medIbi;
            rawBpm = DisambiguateHalfDouble(rawBpm);
            rawBpm = Math.Clamp(rawBpm, MinBpm, MaxBpm);
            AddCandidateBpm(rawBpm);
            float smoothed = MedianCandidate();
            _smoothedBpm = smoothed;
        }

        // State transitions
        if (_state == LockState.Unlocked && _ibiCount >= 4)
            _state = LockState.Candidate;

        // PLL beat detection
        bool isBeat = false;
        float phase = 0f;

        if (_state != LockState.Unlocked && _smoothedBpm > 0)
        {
            _beatIntervalMs = 60000f / _smoothedBpm;
            double elapsed  = (frame.Timestamp - _lastBeatAt).TotalMilliseconds;
            phase = (float)Math.Clamp(elapsed / _beatIntervalMs, 0.0, 0.9999);

            bool nearBeat = phase >= (1f - TempoToleranceFactor);
            if (frame.IsOnset && nearBeat && !frame.IsSilent)
            {
                float phaseErr = phase - 1f;
                if (Math.Abs(phaseErr) < TempoToleranceFactor)
                {
                    float gain = GetPllGain();
                    float correction = phaseErr * gain * _beatIntervalMs;
                    _beatIntervalMs = Math.Clamp(_beatIntervalMs + correction,
                        60000f / MaxBpm, 60000f / MinBpm);
                    _smoothedBpm = 60000f / _beatIntervalMs;
                }
                isBeat     = true;
                _lastBeatAt = frame.Timestamp;
                _beatCount++;
                _acceptedBeatCount++;
                _stableBeatsCount++;

                _beatInBar = ((_acceptedBeatCount - 1) % BeatsPerBar) + 1;
                if (_beatInBar == 1) _barIndex++;
            }
            else if (elapsed > _beatIntervalMs * 1.2)
            {
                // Missed beat — advance reference without incrementing BeatCount
                _lastBeatAt = frame.Timestamp;
            }
        }

        // Update bpm history and compute confidence/stability
        if (_smoothedBpm > 0)
        {
            AddBpmHistory(_smoothedBpm);
        }
        UpdateConfidence();
        float stability = ComputeStability();

        // Second-pass state transitions (post-confidence update): promote or demote lock level.
        // Lock if IBI confidence is high enough OR if BPM output is stable — both indicate a solid lock.
        if (_state == LockState.Candidate
            && _stableBeatsCount >= LockConfirmBeats
            && (_confidence >= LockThreshold || stability >= 0.80f))
        {
            _state = LockState.Locked;
        }
        if (_state == LockState.Locked && _confidence < ConfidenceLostThresh && stability < 0.70f)
        {
            _state = LockState.Candidate;
        }
        var   reliability = DeriveReliability();

        bool isUnlocked = _state == LockState.Unlocked;
        var beat = new BeatState
        {
            IsBeat        = isBeat,
            BeatCount     = _beatCount,
            Confidence    = _confidence,
            Stability     = stability,
            Phase         = isUnlocked ? 0f : phase,
            BeatInBar     = _acceptedBeatCount == 0 ? 0 : _beatInBar,
            IsBarBoundary = isBeat && _beatInBar == 1,
            BarIndex      = isUnlocked ? 0 : _barIndex,
            Phrase4Index  = isUnlocked ? 0 : _barIndex / 4,
            Phrase8Index  = isUnlocked ? 0 : _barIndex / 8,
            Phrase16Index = isUnlocked ? 0 : _barIndex / 16,
        };
        var bpm = new BpmState
        {
            Bpm        = _smoothedBpm,
            Confidence = _confidence,
            Stability  = stability,
            IsActive   = !isUnlocked && _smoothedBpm > 0,
        };
        var det = new DetectorOutput
        {
            Bpm         = _smoothedBpm,
            Confidence  = _confidence,
            IsActive    = !isUnlocked && _smoothedBpm > 0,
            IsLocked    = _state == LockState.Locked,
            LastUpdated = frame.Timestamp,
        };
        return (beat, bpm, reliability, det);
    }

    private float GetPllGain() => _state switch
    {
        LockState.Candidate => PllGainCandidate,
        LockState.Locked when _confidence < 0.5f => PllGainReAlign,
        LockState.Locked    => PllGainLocked,
        _                   => PllGainUnlocked,
    };

    private float DisambiguateHalfDouble(float bpm)
    {
        if (_smoothedBpm <= 0) return bpm;
        float ratio = bpm / _smoothedBpm;
        if (ratio > 1.8f && ratio < 2.2f) bpm /= 2f;
        if (ratio > 0.45f && ratio < 0.55f) bpm *= 2f;
        if (bpm > 160f)
        {
            float half = bpm / 2f;
            if (half >= 120f && half <= 140f) bpm = half;
        }
        return Math.Clamp(bpm, MinBpm, MaxBpm);
    }

    private void AddIbi(float ibi)
    {
        // Once we have a BPM estimate, reject IBIs outside the expected beat interval window.
        // Candidate: ±30% — wide enough to acquire on noisy material.
        // Locked: ±15% — tight enough to resist off-beat synth arps that drag the median.
        if (_smoothedBpm > 0)
        {
            float expected = 60000f / _smoothedBpm;
            float ratio    = ibi / expected;
            float tolerance = _state == LockState.Locked ? 0.15f : 0.30f;
            if (ratio < (1f - tolerance) || ratio > (1f + tolerance)) return;
        }
        _ibiBuffer[_ibiHead % IbiBufferDepth] = ibi;
        _ibiHead++;
        if (_ibiCount < IbiBufferDepth) _ibiCount++;
    }

    private float MedianIbi()
    {
        int n = _ibiCount;
        float[] tmp = new float[n];
        for (int i = 0; i < n; i++)
            tmp[i] = _ibiBuffer[(_ibiHead - _ibiCount + i) % IbiBufferDepth];
        Array.Sort(tmp);
        return n % 2 == 1 ? tmp[n / 2] : (tmp[n / 2 - 1] + tmp[n / 2]) * 0.5f;
    }

    private void AddCandidateBpm(float bpm)
    {
        _candidateBpmHistory[_cbHead % CandidateBpmHistorySize] = bpm;
        _cbHead++;
        if (_cbCount < CandidateBpmHistorySize) _cbCount++;
    }

    private float MedianCandidate()
    {
        int n = _cbCount;
        float[] tmp = new float[n];
        for (int i = 0; i < n; i++)
            tmp[i] = _candidateBpmHistory[(_cbHead - _cbCount + i) % CandidateBpmHistorySize];
        Array.Sort(tmp);
        return n % 2 == 1 ? tmp[n / 2] : (tmp[n / 2 - 1] + tmp[n / 2]) * 0.5f;
    }

    private void AddBpmHistory(float bpm)
    {
        _bpmHistory[_bhHead % BpmHistorySize] = bpm;
        _bhHead++;
        if (_bhCount < BpmHistorySize) _bhCount++;
    }

    private void UpdateConfidence()
    {
        if (_ibiCount < 4) { _confidence = 0f; return; }
        float medIbi = MedianIbi();
        float variance = 0f;
        for (int i = 0; i < _ibiCount; i++)
            variance += MathF.Pow(_ibiBuffer[(_ibiHead - _ibiCount + i) % IbiBufferDepth] - medIbi, 2);
        float stdDev = MathF.Sqrt(variance / _ibiCount);
        float cv     = medIbi > 0 ? stdDev / medIbi : 1f;
        _confidence  = Math.Clamp(1f - 2f * cv, 0f, 1f);
        if (_stableBeatsCount >= 8) _confidence = Math.Min(1f, _confidence + 0.20f);
    }

    private float ComputeStability()
    {
        if (_bhCount < 2) return 0f;
        float mean = 0f;
        for (int i = 0; i < _bhCount; i++)
            mean += _bpmHistory[(_bhHead - _bhCount + i) % BpmHistorySize];
        mean /= _bhCount;
        float variance = 0f;
        for (int i = 0; i < _bhCount; i++)
        {
            float d = _bpmHistory[(_bhHead - _bhCount + i) % BpmHistorySize] - mean;
            variance += d * d;
        }
        float std = MathF.Sqrt(variance / _bhCount);
        return Math.Clamp(1f - std / 5f, 0f, 1f);
    }

    // Detector A never reports Stable on its own — that requires corroboration from B or C,
    // which is the fusion engine's job. The best this detector alone can claim is Approximate.
    private RhythmReliability DeriveReliability() => _state switch
    {
        LockState.Locked when _confidence >= 0.65f    => RhythmReliability.Approximate,
        LockState.Candidate when _confidence >= 0.40f => RhythmReliability.Approximate,
        _ when _confidence < 0.25f || _state == LockState.Unlocked => RhythmReliability.None,
        _ => RhythmReliability.Approximate,
    };

    internal bool IsLocked    => _state == LockState.Locked;
    internal bool IsCandidate => _state == LockState.Candidate;
    internal bool IsUnlocked  => _state == LockState.Unlocked;
}
