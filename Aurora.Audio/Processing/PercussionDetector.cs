namespace Aurora.Audio.Processing;

/// <summary>
/// Detects kick, snare, hi-hat, and broad-spectrum impact events using spectral flux,
/// zero-crossing rate (ZCR), and per-band adaptive thresholds.
/// </summary>
/// <remarks>
/// Each instrument is gated by ZCR and bass ratio to separate frequency regions:
/// kick = low ZCR + bass-dominated; snare = mid ZCR + mid flux; hi-hat = high ZCR + high flux.
/// Adaptive thresholds (mean + 1.5σ over a rolling window) automatically adjust to the
/// current signal level, so the detector works across different playback volumes.
/// </remarks>
internal sealed class PercussionDetector
{
    // ── ZCR gates ──────────────────────────────────────────────────────────────
    // Kick: bass-heavy, very few zero crossings (low-frequency waveform)
    private const float KickZcrMax       = 0.15f;
    // Snare: broadband, moderate zero crossings (snappy transient + noise)
    private const float SnareZcrMin      = 0.15f;
    // Hi-hat: high-frequency noise, many zero crossings
    private const float HatZcrMin        = 0.30f;
    private const float HatEnergyMin     = 0.02f; // minimum flux to avoid firing on near-silence
    // Kick also requires bass flux to dominate the spectral flux (≥30%)
    private const float KickBassRatioMin = 0.30f;

    // ── Refractory periods ─────────────────────────────────────────────────────
    // Minimum inter-hit interval per instrument. Prevents double-triggering on the same transient.
    // Values reflect minimum musical inter-hit intervals at realistic tempos.
    private const float KickRefractoryMs   = 150f; // ≥ 400 BPM (physically impossible double-kick rate)
    private const float SnareRefractoryMs  = 100f;
    private const float HatRefractoryMs    =  80f; // 16th notes at 188 BPM
    private const float ImpactRefractoryMs = 400f; // impacts are rare events; allow max ~2.5/s

    // ── Strength envelope smoothing ────────────────────────────────────────────
    // Attack is intentionally fast (5 ms) so the envelope reaches 1.0 near the hit.
    // Decay is per-instrument, modelling the physical decay time of each drum sound.
    private const float StrengthAttackMs = 5f;
    private const float KickDecayMs      = 150f;
    private const float SnareDecayMs     = 100f;
    private const float HatDecayMs       =  60f;
    private const float ImpactDecayMs    = 200f;

    private const int   WarmupFrames    = 16;   // skip first ~185 ms until adaptive thresholds stabilise
    private const float DensityWindowS  = 2.0f; // window for hits/second density calculation

    // ── Impact detection ───────────────────────────────────────────────────────
    // An impact requires energy to rise across many frequency bands simultaneously.
    // ImpactMinBandRiseCount: at least 8 of 16 equal-width bands must show flux increase.
    // ImpactFluxThreshold: total spectral flux must be ≥ 2× the rolling baseline.
    private const int   ImpactMinBandRiseCount = 8;
    private const float ImpactFluxThreshold    = 2.0f;

    // ── FFT bin ranges ─────────────────────────────────────────────────────────
    // At 44100 Hz / 2048 FFT: bin resolution = 44100/2048 ≈ 21.5 Hz/bin
    // MidBinStart  = 43  → ~925 Hz   MidBinEnd  = 172 → ~3700 Hz  (snare body + crack)
    // HighBinStart = 172 → ~3700 Hz  HighBinEnd = 344 → ~7400 Hz  (hi-hat shimmer)
    private const int MidBinStart  =  43;
    private const int MidBinEnd    = 172;
    private const int HighBinStart = 172;
    private const int HighBinEnd   = 344;
    private const int BandCount16  =  16; // coarse band grid for impact detection

    private readonly int _sampleRate;
    private readonly int _hopSize;

    private int   _frameCount;
    private float _kickStrength, _snareStrength, _hatStrength, _impactStrength;
    private DateTimeOffset _lastKick, _lastSnare, _lastHat, _lastImpact;

    // Per-instrument flux history for adaptive thresholds (mean + 1.5σ)
    private readonly CircularBuffer _bassFluxHistory   = new(256);
    private readonly CircularBuffer _midFluxHistory    = new(512);
    private readonly CircularBuffer _highFluxHistory   = new(512);
    private readonly CircularBuffer _fullFluxHistory   = new(256);
    private readonly CircularBuffer _impactBaseHistory = new(128);

    // Timestamp rings for density calculation (hits/second over DensityWindowS)
    private readonly TimestampRingBuffer _kickTimestamps  = new(32);
    private readonly TimestampRingBuffer _snareTimestamps = new(32);
    private readonly TimestampRingBuffer _hatTimestamps   = new(64);

    private float[] _prevMagnitudes = Array.Empty<float>();

    public PercussionDetector(int sampleRate, int fftSize = 2048, int hopSize = 512)
    {
        _sampleRate = sampleRate;
        _hopSize    = hopSize;
    }

    /// <summary>
    /// Process one frame of FFT magnitudes and return per-instrument detection state.
    /// Returns <c>null</c> during the warmup period or when the signal is silent.
    /// </summary>
    public PercussionState? Process(
        float[] magnitudes,
        float bassFlux,
        float spectralFlux,
        float zcrRate,
        DateTimeOffset timestamp,
        bool isSilent)
    {
        _frameCount++;

        if (_frameCount <= WarmupFrames) return null;

        if (isSilent)
        {
            // Let strength envelopes decay naturally during silence rather than snapping to zero
            float silentStep = (float)_hopSize / _sampleRate;
            _kickStrength   = Decay(_kickStrength,   0f, silentStep, KickDecayMs);
            _snareStrength  = Decay(_snareStrength,  0f, silentStep, SnareDecayMs);
            _hatStrength    = Decay(_hatStrength,    0f, silentStep, HatDecayMs);
            _impactStrength = Decay(_impactStrength, 0f, silentStep, ImpactDecayMs);
            return null;
        }

        float frameStep = (float)_hopSize / _sampleRate;

        float midFlux  = ComputeBandFlux(magnitudes, MidBinStart,  MidBinEnd);
        float highFlux = ComputeBandFlux(magnitudes, HighBinStart, HighBinEnd);

        _bassFluxHistory.Add(bassFlux);
        _midFluxHistory.Add(midFlux);
        _highFluxHistory.Add(highFlux);
        _fullFluxHistory.Add(spectralFlux);

        // ── Kick ──────────────────────────────────────────────────────────────
        bool  isKick     = false;
        float kickThresh = AdaptiveThreshold(_bassFluxHistory);
        if (zcrRate < KickZcrMax
            && spectralFlux > 1e-6f
            && bassFlux / (spectralFlux + 1e-6f) >= KickBassRatioMin // bass dominates spectrum
            && bassFlux > kickThresh
            && (timestamp - _lastKick).TotalMilliseconds >= KickRefractoryMs)
        {
            isKick    = true;
            _lastKick = timestamp;
            _kickTimestamps.Add(timestamp);
        }

        // ── Snare ─────────────────────────────────────────────────────────────
        bool  isSnare     = false;
        float snareThresh = AdaptiveThreshold(_midFluxHistory);
        if (zcrRate >= SnareZcrMin
            && midFlux > snareThresh
            && (timestamp - _lastSnare).TotalMilliseconds >= SnareRefractoryMs)
        {
            isSnare    = true;
            _lastSnare = timestamp;
            _snareTimestamps.Add(timestamp);
        }

        // ── Hi-Hat ────────────────────────────────────────────────────────────
        bool  isHat     = false;
        float hatThresh = AdaptiveThreshold(_highFluxHistory);
        if (zcrRate >= HatZcrMin
            && highFlux > hatThresh
            && highFlux > HatEnergyMin
            && (timestamp - _lastHat).TotalMilliseconds >= HatRefractoryMs)
        {
            isHat    = true;
            _lastHat = timestamp;
            _hatTimestamps.Add(timestamp);
        }

        // ── Impact ────────────────────────────────────────────────────────────
        // Requires a broad-spectrum flux surge: many bands rising + flux well above baseline.
        bool  isImpact       = false;
        float impactBaseline = _impactBaseHistory.Count > 0 ? _impactBaseHistory.Mean() : 0f;
        _impactBaseHistory.Add(spectralFlux);

        if (impactBaseline > 1e-6f)
        {
            int   bandRiseCount = CountBandRises(magnitudes);
            float normFull      = spectralFlux / impactBaseline;
            if (bandRiseCount >= ImpactMinBandRiseCount
                && normFull >= ImpactFluxThreshold
                && (timestamp - _lastImpact).TotalMilliseconds >= ImpactRefractoryMs)
            {
                isImpact    = true;
                _lastImpact = timestamp;
            }
        }

        // Exponential attack/decay envelopes for continuous strength values
        _kickStrength   = Smooth(_kickStrength,   isKick   ? 1f : 0f, frameStep, StrengthAttackMs, KickDecayMs);
        _snareStrength  = Smooth(_snareStrength,  isSnare  ? 1f : 0f, frameStep, StrengthAttackMs, SnareDecayMs);
        _hatStrength    = Smooth(_hatStrength,    isHat    ? 1f : 0f, frameStep, StrengthAttackMs, HatDecayMs);
        _impactStrength = Smooth(_impactStrength, isImpact ? 1f : 0f, frameStep, StrengthAttackMs, ImpactDecayMs);

        float kickDensity  = _kickTimestamps.Density(timestamp, DensityWindowS);
        float snareDensity = _snareTimestamps.Density(timestamp, DensityWindowS);
        float hatDensity   = _hatTimestamps.Density(timestamp, DensityWindowS);

        _prevMagnitudes = magnitudes;

        return new PercussionState
        {
            KickStrength   = _kickStrength,
            SnareStrength  = _snareStrength,
            HiHatStrength  = _hatStrength,
            ImpactStrength = _impactStrength,
            IsKick    = isKick,
            IsSnare   = isSnare,
            IsHiHat   = isHat,
            IsImpact  = isImpact,
            KickDensity  = kickDensity,
            SnareDensity = snareDensity,
            HiHatDensity = hatDensity,
            Confidence   = ComputeConfidence(),
        };
    }

    /// <summary>Half-wave rectified spectral flux within a specific bin range.</summary>
    private float ComputeBandFlux(float[] mags, int start, int end)
    {
        if (_prevMagnitudes.Length == 0) return 0f;
        float flux = 0f;
        int   lim  = Math.Min(end, Math.Min(mags.Length, _prevMagnitudes.Length) - 1);
        for (int i = Math.Max(0, start); i <= lim; i++)
            flux += Math.Max(0f, mags[i] - _prevMagnitudes[i]);
        return flux;
    }

    /// <summary>
    /// Count how many of 16 equal-width bands show a magnitude increase this frame.
    /// Used by impact detection: a true drop/stab rises across most of the spectrum simultaneously.
    /// </summary>
    private int CountBandRises(float[] mags)
    {
        if (_prevMagnitudes.Length == 0) return 0;
        int bandSize = Math.Min(mags.Length, _prevMagnitudes.Length) / BandCount16;
        if (bandSize == 0) return 0;
        int rises = 0;
        for (int b = 0; b < BandCount16; b++)
        {
            int   s    = b * bandSize;
            int   e    = s + bandSize - 1;
            float curr = 0f, prev = 0f;
            for (int i = s; i <= e && i < mags.Length; i++)              curr += mags[i];
            for (int i = s; i <= e && i < _prevMagnitudes.Length; i++)   prev += _prevMagnitudes[i];
            if (curr > prev) rises++;
        }
        return rises;
    }

    /// <summary>Adaptive threshold: mean + 1.5σ of recent flux history.</summary>
    private static float AdaptiveThreshold(CircularBuffer buf)
    {
        if (buf.Count < 4) return float.MaxValue; // not enough history → no hits
        float mean = buf.Mean();
        float std  = buf.StdDev(mean);
        return mean + 1.5f * std;
    }

    /// <summary>
    /// Overall detector confidence based on flux variability.
    /// A steady groove produces consistent flux values → low CV → high confidence.
    /// Aperiodic noise or silence produces erratic flux → high CV → low confidence.
    /// </summary>
    private float ComputeConfidence()
    {
        if (_bassFluxHistory.Count < 8 || _midFluxHistory.Count < 8 || _highFluxHistory.Count < 8)
            return 0f;
        float allMean = (_bassFluxHistory.Mean() + _midFluxHistory.Mean() + _highFluxHistory.Mean()) / 3f;
        float allStd  = (_bassFluxHistory.StdDev() + _midFluxHistory.StdDev() + _highFluxHistory.StdDev()) / 3f;
        float cv = allMean > 1e-6f ? allStd / allMean : 1f;
        return Math.Clamp(1f - cv, 0f, 1f);
    }

    /// <summary>Single-direction exponential decay (for silence path where only decay applies).</summary>
    private static float Decay(float current, float target, float frameStep, float decayMs)
    {
        float alpha = 1f - (float)Math.Exp(-frameStep * 1000f / decayMs);
        return current + alpha * (target - current);
    }

    /// <summary>Asymmetric exponential envelope: fast attack, slower decay.</summary>
    private static float Smooth(float current, float target, float frameStep, float attackMs, float decayMs)
    {
        float ms    = target > current ? attackMs : decayMs;
        float alpha = 1f - (float)Math.Exp(-frameStep * 1000f / ms);
        return Math.Clamp(current + alpha * (target - current), 0f, 1f);
    }
}

/// <summary>
/// Fixed-capacity circular buffer of float values.
/// Overwrites oldest entries when full. Provides mean and standard deviation.
/// </summary>
internal sealed class CircularBuffer
{
    private readonly float[] _buf;
    private int _head, _count;

    public CircularBuffer(int capacity) => _buf = new float[capacity];

    /// <summary>Number of valid entries (≤ capacity).</summary>
    public int Count => _count;

    public void Add(float v)
    {
        _buf[_head % _buf.Length] = v;
        _head++;
        if (_count < _buf.Length) _count++;
    }

    public float Mean()
    {
        if (_count == 0) return 0f;
        float sum   = 0f;
        int   start = _head - _count;
        for (int i = 0; i < _count; i++) sum += _buf[(start + i) % _buf.Length];
        return sum / _count;
    }

    /// <param name="mean">Pass pre-computed mean to avoid computing it twice.</param>
    public float StdDev(float mean = float.NaN)
    {
        if (_count < 2) return 0f;
        if (float.IsNaN(mean)) mean = Mean();
        float sum   = 0f;
        int   start = _head - _count;
        for (int i = 0; i < _count; i++)
        {
            float d = _buf[(start + i) % _buf.Length] - mean;
            sum += d * d;
        }
        return (float)Math.Sqrt(sum / _count);
    }
}

/// <summary>
/// Fixed-capacity circular buffer of timestamps.
/// Used to compute event density (events per second) over a sliding time window.
/// </summary>
internal sealed class TimestampRingBuffer
{
    private readonly DateTimeOffset[] _buf;
    private int _head, _count;

    public TimestampRingBuffer(int capacity) => _buf = new DateTimeOffset[capacity];

    public void Add(DateTimeOffset ts)
    {
        _buf[_head % _buf.Length] = ts;
        _head++;
        if (_count < _buf.Length) _count++;
    }

    /// <summary>
    /// Count events within <paramref name="windowS"/> seconds of <paramref name="now"/>
    /// and return density in events/second.
    /// </summary>
    public float Density(DateTimeOffset now, float windowS)
    {
        int hits  = 0;
        int start = _head - _count;
        for (int i = 0; i < _count; i++)
        {
            double age = (now - _buf[(start + i) % _buf.Length]).TotalSeconds;
            if (age >= 0 && age <= windowS) hits++;
        }
        return hits / windowS;
    }
}
