using NAudio.Dsp;

namespace Aurora.Audio.Processing;

/// <summary>
/// Computes per-frame spectral energy, named band RMS values, zero-crossing rate,
/// and a spectral flux transient signal.
/// </summary>
/// <remarks>
/// A 2048-point FFT is applied to each hop with a Hann window. Magnitudes are
/// mapped to 64 log-spaced bands (for the <see cref="SpectrumBands"/> array) and to
/// 7 named perceptual bands (SubBass through Air). Spectral flux drives the
/// <see cref="TransientState"/> and is also consumed by <c>OnsetDetector</c>.
/// </remarks>
internal sealed class EnergyAnalyser
{
    private const int   FftSize   = 2048;
    private const int   FftM      = 11;        // 2^11 = 2048; required by NAudio FFT
    private const int   MagCount  = FftSize / 2;
    private const int   BandCount = 64;

    // Transient fires when normalised flux exceeds 15% of the rolling peak.
    // Lower = more sensitive (more false positives); higher = only strong transients.
    private const float HitThreshold = 0.15f;

    // Rolling peak decays at 0.5%/frame so it tracks the current signal level rather
    // than being dominated by a single loud event from minutes ago.
    private const float FluxMaxDecay = 0.995f;

    private readonly int _sampleRate;
    private readonly float[]   _prevMagnitudes   = new float[MagCount];
    private readonly float[]   _magnitudesBuffer  = new float[MagCount];
    private readonly Complex[] _fftBuffer         = new Complex[FftSize];
    private readonly int[]     _bandBinStart      = new int[BandCount];
    private readonly int[]     _bandBinEnd        = new int[BandCount];
    private readonly int[]     _namedBinStart     = new int[7];
    private readonly int[]     _namedBinEnd       = new int[7];

    private float _fluxMax = 1e-6f;
    private bool  _hasFirst; // false on the very first frame — no previous magnitudes to diff against

    // Named band frequency boundaries [Hz]: SubBass, Bass, LowMid, Mid, HighMid, High, Air
    private static readonly float[] BandFreqLow  = { 20f,  60f,  250f,  500f, 2000f, 4000f,  8000f };
    private static readonly float[] BandFreqHigh = { 60f, 250f,  500f, 2000f, 4000f, 8000f, 16000f };

    public EnergyAnalyser(int sampleRate)
    {
        _sampleRate = sampleRate;
        PrecomputeBandBins();
    }

    /// <summary>Pre-compute FFT bin start/end indices for each band at construction time.</summary>
    private void PrecomputeBandBins()
    {
        // 64 log-spaced bands from 20 Hz to 20 kHz
        double logMin = Math.Log(20.0);
        double logMax = Math.Log(20000.0);
        for (int b = 0; b < BandCount; b++)
        {
            double freqLow  = Math.Exp(logMin + (logMax - logMin) * b       / BandCount);
            double freqHigh = Math.Exp(logMin + (logMax - logMin) * (b + 1) / BandCount);
            _bandBinStart[b] = Math.Max(0, FreqToBin(freqLow));
            _bandBinEnd[b]   = Math.Min(MagCount - 1, FreqToBin(freqHigh));
            if (_bandBinEnd[b] < _bandBinStart[b]) _bandBinEnd[b] = _bandBinStart[b];
        }
        for (int i = 0; i < 7; i++)
        {
            _namedBinStart[i] = Math.Max(0, FreqToBin(BandFreqLow[i]));
            _namedBinEnd[i]   = Math.Min(MagCount - 1, FreqToBin(BandFreqHigh[i]));
        }
    }

    private int FreqToBin(double freq) => (int)Math.Round(freq * FftSize / _sampleRate);

    /// <summary>
    /// Run FFT analysis on one hop of PCM and return the energy state.
    /// </summary>
    /// <param name="samples">Mono PCM hop (up to <c>FftSize</c> samples; zero-padded if shorter).</param>
    /// <param name="magnitudes">Output: FFT magnitude array [0..MagCount-1], reused across frames.</param>
    /// <param name="zcrRate">Output: zero-crossing rate [0, 1] for percussion classification.</param>
    public EnergyState Analyse(float[] samples, out float[] magnitudes, out float zcrRate)
    {
        // Apply Hann window to reduce spectral leakage, then load into FFT buffer
        int len = Math.Min(samples.Length, FftSize);
        for (int i = 0; i < FftSize; i++)
        {
            float s = i < len ? samples[i] : 0f;
            float w = 0.5f * (1f - (float)Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
            _fftBuffer[i].X = s * w;
            _fftBuffer[i].Y = 0f;
        }

        FastFourierTransform.FFT(true, FftM, _fftBuffer);

        // Magnitude spectrum from complex FFT output
        for (int i = 0; i < MagCount; i++)
            _magnitudesBuffer[i] = (float)Math.Sqrt(
                _fftBuffer[i].X * _fftBuffer[i].X + _fftBuffer[i].Y * _fftBuffer[i].Y);

        // 64-band spectrum: average magnitude within each log-spaced bin range, normalised
        SpectrumBands spectrum = default;
        for (int b = 0; b < BandCount; b++)
        {
            float sum = 0f;
            int count = 0;
            for (int bin = _bandBinStart[b]; bin <= _bandBinEnd[b]; bin++)
            {
                sum += _magnitudesBuffer[bin];
                count++;
            }
            float val = count > 0 ? sum / count : 0f;
            // 0.5 is empirical normalisation scale — calibrated so full-scale sine ≈ 1.0
            spectrum[b] = Math.Clamp(val / 0.5f, 0f, 1f);
        }

        // 7 named band RMS values (SubBass through Air)
        float[] namedRms = new float[7];
        for (int i = 0; i < 7; i++)
            namedRms[i] = ComputeBandRms(_magnitudesBuffer, _namedBinStart[i], _namedBinEnd[i]);

        float overall = ComputeRms(samples);

        // Spectral flux: half-wave rectified sum of magnitude increases across all bins
        float flux = 0f;
        if (_hasFirst)
        {
            for (int i = 0; i < MagCount; i++)
                flux += Math.Max(0f, _magnitudesBuffer[i] - _prevMagnitudes[i]);
        }
        // Rolling peak tracks the signal level; +1e-9 prevents division by zero on dead silence
        _fluxMax  = Math.Max(_fluxMax * FluxMaxDecay, flux + 1e-9f);
        float normFlux = _hasFirst ? flux / _fluxMax : 0f;
        _hasFirst = true;

        Buffer.BlockCopy(_magnitudesBuffer, 0, _prevMagnitudes, 0, MagCount * sizeof(float));

        var transient = new TransientState
        {
            IsHit    = normFlux >= HitThreshold,
            Strength = Math.Clamp(normFlux, 0f, 1f),
        };

        zcrRate    = ComputeZcr(samples);
        magnitudes = _magnitudesBuffer;

        return new EnergyState
        {
            Spectrum  = spectrum,
            Overall   = overall,
            SubBass   = namedRms[0],
            Bass      = namedRms[1],
            LowMid    = namedRms[2],
            Mid       = namedRms[3],
            HighMid   = namedRms[4],
            High      = namedRms[5],
            Air       = namedRms[6],
            Transient = transient,
            // Percussion, BassRatio, MidRatio, HighRatio, EnergyDelta, Section — filled downstream
        };
    }

    private static float ComputeBandRms(float[] magnitudes, int start, int end)
    {
        if (start > end) return 0f;
        float sum   = 0f;
        int   count = end - start + 1;
        for (int i = start; i <= end; i++)
            sum += magnitudes[i] * magnitudes[i];
        // Same 0.5 normalisation scale as the spectrum bands
        return Math.Clamp((float)Math.Sqrt(sum / count) / 0.5f, 0f, 1f);
    }

    private static float ComputeRms(float[] samples)
    {
        if (samples.Length == 0) return 0f;
        float sum = 0f;
        foreach (float s in samples) sum += s * s;
        return Math.Clamp((float)Math.Sqrt(sum / samples.Length), 0f, 1f);
    }

    /// <summary>
    /// Zero-crossing rate: fraction of sample-to-sample sign changes in the hop [0, 1].
    /// High ZCR indicates noisy/high-frequency content (hi-hats, cymbals, noise).
    /// Low ZCR indicates bass-dominated or near-silent content.
    /// Used by <c>PercussionDetector</c> to gate kick vs snare vs hi-hat detection.
    /// </summary>
    public static float ComputeZcr(float[] samples)
    {
        if (samples.Length < 2) return 0f;
        int crossings = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if ((samples[i] >= 0f) != (samples[i - 1] >= 0f))
                crossings++;
        }
        return Math.Clamp((float)crossings / (samples.Length - 1), 0f, 1f);
    }
}
