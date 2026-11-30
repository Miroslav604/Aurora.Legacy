namespace Aurora.Audio.Processing;

/// <summary>
/// Detector C — finds beat periodicity in the overall energy envelope via sliding-window ACF.
/// </summary>
/// <remarks>
/// Completely independent of onset peak-picking: works when neither kick onsets nor spectral flux
/// are reliable but the music still modulates RMS energy at the beat rate (e.g. synthesiser intros,
/// filtered bass sections, DJ transitions where both tracks share similar energy patterns).
///
/// The input signal is mean-subtracted to remove DC offset and slow trend drift before ACF.
/// A pulsation gate suppresses output when the energy envelope is too flat to carry useful periodicity.
/// </remarks>
internal sealed class EnergyPeriodicityDetector
{
    // 688 frames × (512/44100) ≈ 8.0 s. Longer than Detector B because energy changes more slowly
    // than the onset envelope; a longer window is needed to see multiple clear ACF peaks.
    private const int   WindowFrames   = 688;

    // Same lag range as Detector B: covers BPM [60, 180].
    private const int   MinLagFrames   = 28;
    private const int   MaxLagFrames   = 86;
    private const int   NLags          = MaxLagFrames - MinLagFrames + 1;

    // Pulsation gate: stddev / meanAbs of the recent mean-subtracted energy buffer.
    // Below 0.15 the signal is too flat — no rhythmic structure to find.
    private const float PulsationMin   = 0.15f;

    // Slightly lower than Detector B's 2.0 because energy ACF peaks are softer; 1.5 avoids
    // under-reporting confidence on tracks where the energy pulse is real but gentle.
    private const float SharpnessScale = 1.5f;

    // Wait until the full window has filled: 8 s × 86 Hz = 688.5 → 689 frames.
    // The long-term mean (LtAlpha below) needs this long to fully converge.
    private const int   WarmupFrames   = 689;

    // Long-term mean EMA for mean-subtraction: α = 0.05 → τ ≈ 20 frames (~0.23 s).
    // Fast enough to track slow energy trends; slow enough not to follow the beat envelope.
    private const float LtAlpha        = 0.05f;

    private readonly float _frameRate;
    private readonly float[] _buffer;
    private readonly float[] _R;
    private float _R0;
    private int _bufHead;
    private int _frameCount;
    private float _longTermMean;

    // Rolling window for pulsation check
    private readonly float[] _recentBuf;
    private int _recentHead, _recentCount;

    public EnergyPeriodicityDetector(int sampleRate, int hopSize = 512)
    {
        _frameRate = (float)sampleRate / hopSize;
        int bufLen = WindowFrames + MaxLagFrames;
        _buffer     = new float[bufLen];
        _R          = new float[NLags];
        _recentBuf  = new float[WindowFrames];
    }

    public DetectorOutput Process(BeatFrame frame)
    {
        _frameCount++;

        // Update long-term mean
        _longTermMean = LtAlpha * frame.OverallEnergy + (1f - LtAlpha) * _longTermMean;
        float xNew = frame.OverallEnergy - _longTermMean;

        int bufLen  = _buffer.Length;
        int current = _bufHead % bufLen;
        int oldIdx  = (_bufHead - WindowFrames + bufLen * 2) % bufLen;
        float xOld  = _buffer[oldIdx];

        for (int li = 0; li < NLags; li++)
        {
            int lag       = MinLagFrames + li;
            int laggedIdx = (_bufHead - lag + bufLen * 4) % bufLen;
            int laggedOld = (_bufHead - lag - WindowFrames + bufLen * 8) % bufLen;
            _R[li] += xNew * _buffer[laggedIdx] - xOld * _buffer[laggedOld];
        }
        _R0 += xNew * xNew - xOld * xOld;

        _buffer[current] = xNew;
        _bufHead = (_bufHead + 1) % bufLen;

        // Pulsation check using recent buffer
        _recentBuf[_recentHead % WindowFrames] = xNew;
        _recentHead++;
        if (_recentCount < WindowFrames) _recentCount++;

        bool isActive = _frameCount > WarmupFrames && !frame.IsSilent;
        if (!isActive) return new DetectorOutput { LastUpdated = frame.Timestamp };

        // Pulsation gate
        float pulsation = ComputePulsation();
        if (pulsation < PulsationMin)
            return new DetectorOutput { LastUpdated = frame.Timestamp };

        float norm     = _R0 + 1e-9f;
        float peakVal  = float.MinValue;
        int   peakLi   = 0;
        float acfSum   = 0f;
        Span<float> rn = stackalloc float[NLags];
        for (int li = 0; li < NLags; li++)
        {
            rn[li]  = _R[li] / norm;
            acfSum += rn[li];
            if (rn[li] > peakVal) { peakVal = rn[li]; peakLi = li; }
        }

        float mean = acfSum / NLags;
        float varSum = 0f;
        for (int li = 0; li < NLags; li++) { float d = rn[li] - mean; varSum += d * d; }
        float std = (float)Math.Sqrt(varSum / NLags + 1e-9f);

        float sharpness  = (peakVal - mean) / (std + 1e-9f);
        float confidence = Math.Clamp(sharpness / SharpnessScale, 0f, 1f);

        int   peakLag      = MinLagFrames + peakLi;
        float candidateBpm = 60f * _frameRate / peakLag;
        candidateBpm       = Math.Clamp(candidateBpm, 60f, 180f);

        return new DetectorOutput
        {
            Bpm         = candidateBpm,
            Confidence  = confidence,
            IsActive    = true,
            LastUpdated = frame.Timestamp,
        };
    }

    private float ComputePulsation()
    {
        if (_recentCount < 8) return 0f;
        int n     = Math.Min(_recentCount, WindowFrames);
        float sum = 0f, sumAbs = 0f;
        for (int i = 0; i < n; i++)
        {
            float v = _recentBuf[(_recentHead - n + i + WindowFrames * 2) % WindowFrames];
            sum    += v;
            sumAbs += Math.Abs(v);
        }
        float mean    = sum / n;
        float meanAbs = sumAbs / n;
        float varSum  = 0f;
        for (int i = 0; i < n; i++)
        {
            float v = _recentBuf[(_recentHead - n + i + WindowFrames * 2) % WindowFrames];
            float d = v - mean;
            varSum += d * d;
        }
        float std = (float)Math.Sqrt(varSum / n);
        return meanAbs > 1e-9f ? std / (meanAbs + 1e-9f) : 0f;
    }
}
