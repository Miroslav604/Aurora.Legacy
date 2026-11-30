namespace Aurora.Audio.Processing;

/// <summary>
/// Detector B — finds dominant beat periodicity in the onset strength envelope via sliding-window ACF.
/// </summary>
/// <remarks>
/// Where Detector A needs clean, sparse bass onsets, Detector B needs only a <em>periodic</em> signal —
/// it works even during bass-light breakdowns because the full-spectrum onset envelope still shows
/// regularity from mid/high frequency content.
///
/// Algorithm: maintains running ACF sums (O(N_lags) per frame) over a 6-second sliding window.
/// The lag with the sharpest normalised ACF peak determines the candidate BPM.
/// Confidence is derived from peak sharpness relative to the mean ACF value.
/// </remarks>
internal sealed class OnsetEnvelopeAutocorrelator
{
    // 516 frames × (512/44100) s/frame ≈ 6.0 s of onset history.
    // Must cover at least two full periods of the slowest expected BPM (60 BPM = 1 s/beat → 2 s minimum).
    private const int   WindowFrames    = 516;

    // Lag range maps BPM [60, 180] to frame counts:
    //   MinLagFrames = floor(86 × 60 / 180) = 28 frames  → 180 BPM
    //   MaxLagFrames = floor(86 × 60 /  60) = 86 frames  →  60 BPM
    private const int   MinLagFrames    = 28;
    private const int   MaxLagFrames    = 86;
    private const int   NLags           = MaxLagFrames - MinLagFrames + 1; // 59 lags

    // Maps ACF peak sharpness (z-score above mean) to [0,1] confidence.
    // Scale = 2.0: a sharpness of 2σ gives confidence = 1.0.
    private const float SharpnessScale  = 2.0f;

    // Below 0.5 onsets/second the ACF is not meaningful — confidence is suppressed.
    private const float MinOnsetDensity = 0.5f;

    // Wait for half the window before reporting results; ACF needs ≥ 2 beat periods to stabilise.
    private const int   WarmupFrames    = WindowFrames / 2;

    private readonly float _frameRate;
    private readonly float[] _buffer;     // circular; length = WindowFrames + MaxLagFrames
    private readonly float[] _R;          // running ACF sums, indexed [0..NLags-1]
    private float _R0;                     // running sum x²
    private int _bufHead;
    private int _frameCount;

    public OnsetEnvelopeAutocorrelator(int sampleRate, int hopSize = 512)
    {
        _frameRate = (float)sampleRate / hopSize;
        int bufLen = WindowFrames + MaxLagFrames;
        _buffer = new float[bufLen];
        _R      = new float[NLags];
    }

    public DetectorOutput Process(BeatFrame frame)
    {
        _frameCount++;

        float xNew = frame.IsSilent ? 0f : frame.OnsetStrength;

        int bufLen  = _buffer.Length;
        int current = (_bufHead) % bufLen;

        // Sample leaving the window (oldest)
        int oldIdx  = (_bufHead - WindowFrames + bufLen) % bufLen;
        float xOld  = _buffer[oldIdx];

        // Update running ACF sums
        for (int li = 0; li < NLags; li++)
        {
            int lag        = MinLagFrames + li;
            int laggedIdx  = (_bufHead - lag + bufLen * 2) % bufLen;
            int laggedOld  = (_bufHead - lag - WindowFrames + bufLen * 4) % bufLen;
            _R[li] += xNew * _buffer[laggedIdx] - xOld * _buffer[laggedOld];
        }
        _R0 += xNew * xNew - xOld * xOld;

        // Store new sample
        _buffer[current] = xNew;
        _bufHead = (_bufHead + 1) % bufLen;

        bool isActive = _frameCount > WarmupFrames && !frame.IsSilent;
        if (!isActive) return new DetectorOutput { LastUpdated = frame.Timestamp };

        // Compute normalised ACF
        float norm = _R0 + 1e-9f;
        float peakVal = float.MinValue;
        int   peakLi  = 0;
        float acfSum  = 0f;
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

        int  peakLag       = MinLagFrames + peakLi;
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
}
