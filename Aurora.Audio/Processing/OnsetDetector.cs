namespace Aurora.Audio.Processing;

/// <summary>
/// Detects onset events from FFT magnitudes using normalised spectral flux and an adaptive threshold.
/// Produces the shared <see cref="BeatFrame"/> signals consumed by all three rhythm detectors.
/// </summary>
/// <remarks>
/// Algorithm overview:
/// <list type="number">
///   <item>Compute half-wave rectified spectral flux (full spectrum and bass-only).</item>
///   <item>Normalise against a rolling mean to be loudness-invariant.</item>
///   <item>Apply a one-frame-delay peak detector: an onset fires on the frame after a local maximum
///       that exceeded the adaptive threshold. The one-frame delay is intentional — peaks can only
///       be confirmed once the next frame arrives.</item>
///   <item>Enforce a refractory period to prevent double-triggering on the same transient.</item>
/// </list>
/// </remarks>
internal sealed class OnsetDetector
{
    // Rolling mean window for flux normalisation.
    // 3 s makes the normalisation stable across fades and breaks without being too slow to adapt.
    private const float OdfNormWindowS      = 3.0f;
    // Bass flux uses a shorter window (2 s) because bass transients are sparser and the
    // long-term mean converges faster on bass-heavy material.
    private const float BassFluxNormWindowS = 2.0f;
    // Minimum gap between onsets. 150 ms = ~400 BPM — physically impossible double-kick rate;
    // prevents a single transient from generating two adjacent onsets.
    private const float RefractoryPeriodMs  = 150f;
    // Threshold multiplier k in: threshold = mean(shortHistory) + k × stddev(shortHistory).
    // k = 1.5 balances sensitivity (catches weak onsets) against false positives.
    private const float OdfSensitivity      = 1.5f;
    // Short window for adaptive threshold: ~0.2 s. Tracks local signal level, not long-term average.
    private const float ShortThresholdWindowS = 0.2f;
    // 2 s window for onset density: long enough for a stable hits/s estimate at typical EDM tempos
    // (128 BPM = ~4.3 beats in 2 s), short enough to reflect recent changes.
    private const float DensityWindowS       = 2.0f;

    private readonly int _fftSize;
    private readonly int _bassBinMin; // FFT bin for 20 Hz
    private readonly int _bassBinMax; // FFT bin for 250 Hz

    // ~6 s of ODF history at 86 Hz (44100/512) for long-term mean normalisation
    private readonly CircularBuffer _odfHistory      = new(512);
    private readonly CircularBuffer _bassFluxHistory = new(256);
    // ~0.4 s short history for adaptive threshold
    private readonly CircularBuffer _shortHistory    = new(32);

    // One-frame delay state: the onset decision for frame N is made when frame N+1 arrives
    private float _prevNormFlux;
    private float _prevPrevNormFlux;
    private bool  _prevExceeded; // whether the previous frame's flux exceeded the threshold

    private DateTimeOffset _lastOnset = DateTimeOffset.MinValue;
    private readonly TimestampRingBuffer _onsetTimestamps = new(128);
    private float[] _prevMagnitudes = Array.Empty<float>();

    public OnsetDetector(int sampleRate, int fftSize = 2048, int hopSize = 512)
    {
        _fftSize    = fftSize;
        _bassBinMin = FreqToBin(20f,  fftSize, sampleRate);
        _bassBinMax = FreqToBin(250f, fftSize, sampleRate);
    }

    private static int FreqToBin(float freq, int fftSize, int sampleRate)
        => (int)Math.Round((double)freq * fftSize / sampleRate);

    /// <summary>
    /// Process one frame of FFT magnitudes and output onset signals for the rhythm detectors.
    /// </summary>
    /// <param name="timestamp">Wall-clock time of this frame.</param>
    /// <param name="magnitudes">FFT magnitude array from <c>EnergyAnalyser</c>.</param>
    /// <param name="spectralFlux">Full-spectrum half-wave rectified flux (raw, not normalised).</param>
    /// <param name="bassFlux">Bass-band [20–250 Hz] half-wave rectified flux (raw).</param>
    /// <param name="normBassFlux">Bass flux normalised by its 2-second rolling mean.</param>
    /// <param name="isOnset"><c>true</c> when a peak was confirmed on the previous frame.</param>
    /// <param name="onsetStrength">Continuous ODF value [0, 1] — non-zero between onsets.</param>
    /// <param name="onsetDensity">Onset rate in events/second over the last 2 seconds.</param>
    public void ProcessFrame(
        DateTimeOffset timestamp,
        float[] magnitudes,
        out float spectralFlux,
        out float bassFlux,
        out float normBassFlux,
        out bool  isOnset,
        out float onsetStrength,
        out float onsetDensity)
    {
        int magLen = Math.Min(magnitudes.Length, _fftSize / 2);

        // Half-wave rectified spectral flux — only count magnitude increases, not decreases
        spectralFlux = 0f;
        bassFlux     = 0f;
        if (_prevMagnitudes.Length > 0)
        {
            int lim = Math.Min(magLen, _prevMagnitudes.Length);
            for (int i = 0; i < lim; i++)
            {
                float diff = magnitudes[i] - _prevMagnitudes[i];
                if (diff > 0)
                {
                    spectralFlux += diff;
                    if (i >= _bassBinMin && i < _bassBinMax)
                        bassFlux += diff;
                }
            }
        }

        if (_prevMagnitudes.Length != magLen)
            _prevMagnitudes = new float[magLen];
        Buffer.BlockCopy(magnitudes, 0, _prevMagnitudes, 0, magLen * sizeof(float));

        // Normalise: divide by rolling mean so the threshold adapts to overall loudness
        _odfHistory.Add(spectralFlux);
        _bassFluxHistory.Add(bassFlux);

        float odfMean    = _odfHistory.Mean();
        float bassMean   = _bassFluxHistory.Mean();
        float normFlux   = odfMean  > 1e-9f ? spectralFlux / odfMean : 0f;
        normBassFlux     = bassMean > 1e-9f ? bassFlux     / bassMean : 0f;

        _shortHistory.Add(normFlux);

        // Adaptive threshold: mean + k×σ over the short window
        float shortMean = _shortHistory.Mean();
        float shortStd  = _shortHistory.StdDev(shortMean);
        float threshold = shortMean + OdfSensitivity * shortStd;

        // One-frame-delay peak detection:
        // Fire on the frame AFTER the peak frame, once we can confirm the flux was falling.
        // _prevNormFlux = frame N-1; normFlux = frame N; onset applies to frame N-1.
        bool refractOk = (timestamp - _lastOnset).TotalMilliseconds >= RefractoryPeriodMs;
        isOnset = _odfHistory.Count >= 3
               && _prevNormFlux > _prevPrevNormFlux  // frame N-1 was rising
               && _prevNormFlux > normFlux            // frame N-1 is now falling (confirmed peak)
               && _prevExceeded                       // frame N-1 exceeded adaptive threshold
               && refractOk;

        if (isOnset)
        {
            _lastOnset = timestamp;
            _onsetTimestamps.Add(timestamp);
        }

        // Continuous ODF strength — non-zero between onsets, useful for Detector B's autocorrelation
        float strengthRaw = threshold > 1e-9f
            ? (_prevNormFlux - threshold) / (threshold + 1e-9f)
            : 0f;
        onsetStrength = Math.Clamp(strengthRaw, 0f, 1f);
        onsetDensity  = _onsetTimestamps.Density(timestamp, DensityWindowS);

        _prevPrevNormFlux = _prevNormFlux;
        _prevNormFlux     = normFlux;
        _prevExceeded     = normFlux > threshold;
    }
}
