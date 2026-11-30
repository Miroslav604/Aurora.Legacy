using Aurora.Audio.Processing;
using NAudio.Dsp;

namespace Aurora.Audio.Bench.Measure;

/// <summary>
/// Measures what the production <see cref="EnergyAnalyser"/> actually resolves, and compares it with a plain
/// 2048-sample Hann FFT computed independently here (reference only — never used by production).
/// </summary>
public static class FftProbe
{
    public sealed record Result(
        double ProductionPeakWidthHz, double ReferencePeakWidthHz, double ProductionBinHz,
        int ProductionPeaksFor100And160Hz, int ReferencePeaksFor100And160Hz,
        double Production40HzSubBass, double Production40HzBass, double Production80HzSubBass, double Production80HzBass,
        double Production1kHzMid, double Production1kHzOverallRms);

    public static Result Measure(int sampleRate = 48000)
    {
        double binHz = (double)sampleRate / 2048;
        double prodWidth = Width(ProductionMagnitudes(sampleRate, new[] { 500.0 }), binHz, 500.0);
        double refWidth  = Width(ReferenceMagnitudes(sampleRate, new[] { 500.0 }), binHz, 500.0);
        int prodPeaks = Peaks(ProductionMagnitudes(sampleRate, new[] { 100.0, 160.0 }));
        int refPeaks  = Peaks(ReferenceMagnitudes(sampleRate, new[] { 100.0, 160.0 }));

        (double sub, double bass) Bands(double f)
        {
            var a = new EnergyAnalyser(sampleRate);
            EnergyState e = default;
            for (int h = 0; h < 6; h++) e = a.Analyse(Tone(sampleRate, new[] { f }, h * 512, 512), out _, out _);
            return (e.SubBass, e.Bass);
        }
        var b40 = Bands(40); var b80 = Bands(80);
        var a1k = new EnergyAnalyser(sampleRate);
        EnergyState e1k = default;
        for (int h = 0; h < 6; h++) e1k = a1k.Analyse(Tone(sampleRate, new[] { 1000.0 }, h * 512, 512), out _, out _);
        return new Result(prodWidth, refWidth, binHz, prodPeaks, refPeaks, b40.sub, b40.bass, b80.sub, b80.bass, e1k.Mid, e1k.Overall);
    }

    private static float[] Tone(int fs, double[] freqs, int start, int length)
    {
        var s = new float[length];
        for (int i = 0; i < length; i++)
        {
            double t = (double)(start + i) / fs, v = 0;
            foreach (var f in freqs) v += Math.Sin(2 * Math.PI * f * t) / freqs.Length;
            s[i] = (float)(0.8 * v);
        }
        return s;
    }

    private static float[] ProductionMagnitudes(int fs, double[] freqs)
    {
        var a = new EnergyAnalyser(fs);
        float[] mags = Array.Empty<float>();
        for (int h = 0; h < 8; h++)
        {
            a.Analyse(Tone(fs, freqs, h * 512, 512), out var m, out _);
            mags = (float[])m.Clone();
        }
        return mags;
    }

    private static float[] ReferenceMagnitudes(int fs, double[] freqs)
    {
        var buf = new Complex[2048];
        var x = Tone(fs, freqs, 0, 2048);
        for (int i = 0; i < 2048; i++) { buf[i].X = x[i] * (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / 2047))); buf[i].Y = 0; }
        FastFourierTransform.FFT(true, 11, buf);
        var m = new float[1024];
        for (int i = 0; i < 1024; i++) m[i] = (float)Math.Sqrt(buf[i].X * buf[i].X + buf[i].Y * buf[i].Y);
        return m;
    }

    /// <summary>−3 dB (half-power) width in Hz of the strongest peak, by linear interpolation of the magnitude spectrum.</summary>
    private static double Width(float[] mags, double binHz, double nearHz)
    {
        int peak = (int)Math.Round(nearHz / binHz);
        for (int i = Math.Max(1, peak - 3); i <= Math.Min(mags.Length - 2, peak + 3); i++) if (mags[i] > mags[peak]) peak = i;
        double half = mags[peak] / Math.Sqrt(2);
        double lo = peak, hi = peak;
        for (int i = peak; i > 0; i--) { if (mags[i] < half) { lo = i + (half - mags[i]) / (mags[i + 1] - mags[i]); break; } lo = i; }
        for (int i = peak; i < mags.Length - 1; i++) { if (mags[i] < half) { hi = i - 1 + (mags[i - 1] - half) / (mags[i - 1] - mags[i]); break; } hi = i; }
        return (hi - lo) * binHz;
    }

    /// <summary>Local maxima of the low-frequency spectrum (about 23-400 Hz) at least half the strongest peak: how many tones are visibly separate.</summary>
    private static int Peaks(float[] mags)
    {
        int lo = 1, hi = 17;                                   // about 23-400 Hz at 23.4 Hz per bin
        float max = 0;
        for (int i = lo; i <= hi; i++) max = Math.Max(max, mags[i]);
        int n = 0;
        for (int i = lo + 1; i < hi; i++)
            if (mags[i] > mags[i - 1] && mags[i] >= mags[i + 1] && mags[i] >= 0.5f * max) n++;
        return n;
    }
}
