namespace Aurora.Show.Tests.Measurement;

/// <summary>
/// Provisional normalisers for the perceptual-change proxy. A component of 1.0 means "about as large as the placeholder says a glancing
/// observer might notice". <b>Every value here is a placeholder until calibrated against physical observation</b> — see the P0 results
/// document, "Limitations of the perceptual proxies".
/// </summary>
internal static class Thresholds
{
    /// <summary>OKLab distance of a ~30° hue step at mid chroma (2·0.12·sin 15° ≈ 0.062).</summary>
    public const float ColourDeltaE = 0.06f;
    /// <summary>Mean per-fixture lightness change in L* units.</summary>
    public const float LightnessL = 4f;
    /// <summary>Half the L1 distance between the two frames' luminance shares.</summary>
    public const float Spatial = 0.15f;
    /// <summary>Peak-to-peak of total luminance within a window, relative to its mean.</summary>
    public const float MotionRipple = 0.20f;
    /// <summary>Component below which a one-second change counts as "still".</summary>
    public const float StillFraction = 0.05f;
    public const double WindowSeconds = 20.0;
}

/// <summary>Everything measured from one run, as flat named numbers so they print, serialise and average the same way.</summary>
internal sealed class RunSummary
{
    public string Scenario = "", Audio = "";
    public int    Seed;
    public ulong  Hash;
    public SortedDictionary<string, double> M = new();
    public SortedDictionary<string, string> Text = new();
}

internal static class Analysis
{
    // ── Frame-pair components (the proxy) ───────────────────────────────────────────

    /// <summary>Colour, brightness and spatial change between two samples, each in its own units (unnormalised).</summary>
    internal static (float Colour, float Lightness, float Spatial) Components(RunRecord r, int a, int b)
    {
        int u = r.Units;
        const float eps = 1e-3f;
        float colourSum = 0, colourWeight = 0, lightSum = 0; int lightN = 0;
        float totA = 0, totB = 0;

        for (int k = 0; k < u; k++)
        {
            float ya = r.Y[a * u + k], yb = r.Y[b * u + k];
            totA += ya; totB += yb;
            bool litA = ya > eps, litB = yb > eps;
            if (litA || litB)
            {
                lightSum += MathF.Abs(Perceptual.LStar(ya) - Perceptual.LStar(yb));
                lightN++;
            }
            if (litA && litB)
            {
                int ia = (a * u + k) * 3, ib = (b * u + k) * 3;
                float w = MathF.Min(ya, yb);
                colourSum += w * Perceptual.DeltaE(r.Lab[ia], r.Lab[ia + 1], r.Lab[ia + 2], r.Lab[ib], r.Lab[ib + 1], r.Lab[ib + 2]);
                colourWeight += w;
            }
        }

        float colour = colourWeight > 0 ? colourSum / colourWeight : 0f;
        float light  = lightN > 0 ? lightSum / lightN : 0f;
        float spatial = 0f;
        if (totA > eps && totB > eps)
        {
            float s = 0f;
            for (int k = 0; k < u; k++) s += MathF.Abs(r.Y[a * u + k] / totA - r.Y[b * u + k] / totB);
            spatial = 0.5f * s;
        }
        return (colour, light, spatial);
    }

    internal static float Normalised(float colour, float lightness, float spatial) =>
        MathF.Max(colour / Thresholds.ColourDeltaE, MathF.Max(lightness / Thresholds.LightnessL, spatial / Thresholds.Spatial));

    /// <summary>Peak-to-peak of total luminance over samples [from, to], relative to its mean (0 when dark).</summary>
    internal static float Ripple(float[] total, int from, int to)
    {
        float min = float.MaxValue, max = float.MinValue, sum = 0;
        for (int i = from; i <= to; i++) { min = MathF.Min(min, total[i]); max = MathF.Max(max, total[i]); sum += total[i]; }
        float mean = sum / (to - from + 1);
        return mean > 1e-4f ? (max - min) / mean : 0f;
    }

    internal static float[] Totals(RunRecord r)
    {
        var t = new float[r.Samples];
        for (int s = 0; s < r.Samples; s++)
        {
            float sum = 0; for (int k = 0; k < r.Units; k++) sum += r.Y[s * r.Units + k];
            t[s] = sum;
        }
        return t;
    }

    // ── Sliding 20 s windows ────────────────────────────────────────────────────────

    /// <summary>
    /// For every start sample, the glance-pair score between the sample and the one 20 s later (max of the normalised colour / lightness /
    /// spatial components and of the window's luminance ripple), plus the same with the worst intermediate sample ("a watcher").
    /// </summary>
    internal static (float[] Glance, float[] Watcher, float[] Colour, float[] Light, float[] Spatial, float[] Motion) Windows(RunRecord r, int start, double windowSeconds)
    {
        int w = (int)Math.Round(windowSeconds / r.SampleInterval);
        int n = Math.Max(0, r.Samples - w - start);
        var glance = new float[n]; var watcher = new float[n]; var cs = new float[n]; var ls = new float[n]; var ss = new float[n]; var ms = new float[n];
        var total = Totals(r);

        for (int i = 0; i < n; i++)
        {
            int a = start + i, b = a + w;
            var (c, l, s) = Components(r, a, b);
            float m = Ripple(total, a, b) / Thresholds.MotionRipple;
            cs[i] = c / Thresholds.ColourDeltaE; ls[i] = l / Thresholds.LightnessL; ss[i] = s / Thresholds.Spatial; ms[i] = m;
            glance[i] = MathF.Max(Normalised(c, l, s), m);

            float worst = 0f;
            for (int j = a + 1; j <= b; j += 2)
            {
                var (c2, l2, s2) = Components(r, a, j);
                worst = MathF.Max(worst, Normalised(c2, l2, s2));
            }
            watcher[i] = MathF.Max(worst, m);
        }
        return (glance, watcher, cs, ls, ss, ms);
    }

    // ── Summaries ───────────────────────────────────────────────────────────────────

    internal static RunSummary Summarise(RunRecord r)
    {
        var sum = new RunSummary { Scenario = r.Scenario, Audio = r.Audio, Seed = r.Seed, Hash = r.Hash };
        var m = sum.M;
        int u = r.Units;
        int start = (int)Math.Ceiling(r.WarmupSeconds / r.SampleInterval);
        int n = r.Samples - start;
        double dtS = r.SampleInterval;
        double minutes = n * dtS / 60.0;
        var total = Totals(r);

        // ---- Brightness
        var tot = total.Skip(start).ToArray();
        m["bright.totalY.mean"] = Mean(tot); m["bright.totalY.min"] = tot.Min(); m["bright.totalY.max"] = tot.Max(); m["bright.totalY.std"] = Std(tot);
        var sorted = tot.OrderBy(x => x).ToArray();
        m["bright.peakValleyRel"] = Mean(tot) > 1e-5 ? (Pct(sorted, 95) - Pct(sorted, 5)) / Mean(tot) : 0;
        m["bright.totalY.maxOverMin"] = tot.Min() > 1e-5 ? tot.Max() / tot.Min() : 0;
        m["bright.lstarRange"] = Perceptual.LStar(Pct(sorted, 95)) - Perceptual.LStar(Pct(sorted, 5));
        m["bright.estimate.mean"] = Mean(r.Estimate.Skip(start).ToArray()); m["bright.estimate.max"] = r.MaxEstimate;
        double lVel = 0; for (int s = start + 1; s < r.Samples; s++) lVel += Math.Abs(Perceptual.LStar(total[s]) - Perceptual.LStar(total[s - 1]));
        m["bright.lstarPerSec"] = lVel / (n * dtS);
        for (int k = 0; k < u; k++)
        {
            double mean = 0, max = 0; for (int s = start; s < r.Samples; s++) { float y = r.Y[s * u + k]; mean += y; max = Math.Max(max, y); }
            mean /= n;
            if (max > 1e-3) { m[$"unit.{r.UnitNames[k]}.meanY"] = mean; m[$"unit.{r.UnitNames[k]}.maxY"] = max; }
        }

        // ---- Spatial
        var active = new HashSet<int>(); double activeSum = 0; int emphasis = 0; int dominant = -1; int barChanges = 0, barForward = 0, lastBar = -1;
        for (int s = start; s < r.Samples; s++)
        {
            int count = 0, argmax = -1; float best = 1e-3f, barBest = 1e-3f; int barArg = -1;
            for (int k = 0; k < u; k++)
            {
                float y = r.Y[s * u + k];
                if (y > 1e-3f) { active.Add(k); count++; }
                if (y > best) { best = y; argmax = k; }
                if (r.UnitNames[k].StartsWith("PB") && y > barBest) { barBest = y; barArg = k; }
            }
            activeSum += count;
            if (argmax >= 0 && dominant != argmax && (dominant < 0 || r.Y[s * u + argmax] > 1.1f * r.Y[s * u + dominant])) { if (dominant >= 0) emphasis++; dominant = argmax; }
            if (barArg >= 0 && barArg != lastBar) { if (lastBar >= 0) { barChanges++; if (barArg > lastBar) barForward++; } lastBar = barArg; }
        }
        m["spatial.activeUnitsMean"] = activeSum / n;
        sum.Text["spatial.participating"] = string.Join(",", active.OrderBy(x => x).Select(k => r.UnitNames[k]));
        m["spatial.emphasisChangesPerMin"] = emphasis / minutes;
        m["motion.barLeadChangesPerMin"] = barChanges / minutes;
        m["motion.barLeadForwardFraction"] = barChanges > 0 ? (double)barForward / barChanges : 0;

        // ---- Colour: lit-weighted mean hue, chroma, role separation
        var hue = new float[r.Samples]; var chroma = new float[r.Samples]; var sep = new float[r.Samples]; var lit = new bool[r.Samples];
        for (int s = 0; s < r.Samples; s++)
        {
            double x = 0, y = 0, w = 0, c = 0; int i1 = -1, i2 = -1; float y1 = 0, y2 = 0;
            for (int k = 0; k < u; k++)
            {
                float yy = r.Y[s * u + k]; if (yy <= 1e-3f) continue;
                float a = r.Lab[(s * u + k) * 3 + 1], b = r.Lab[(s * u + k) * 3 + 2];
                double h = Perceptual.HueDegrees(a, b) * Math.PI / 180.0;
                x += yy * Math.Cos(h); y += yy * Math.Sin(h); w += yy; c += yy * Math.Sqrt(a * a + b * b);
                if (yy > y1) { (i2, y2) = (i1, y1); (i1, y1) = (k, yy); } else if (yy > y2) { (i2, y2) = (k, yy); }
            }
            if (w > 0)
            {
                lit[s] = true;
                hue[s] = (float)(((Math.Atan2(y, x) * 180.0 / Math.PI) + 360.0) % 360.0);
                chroma[s] = (float)(c / w);
                if (i1 >= 0 && i2 >= 0)
                    sep[s] = Perceptual.HueDistance(
                        Perceptual.HueDegrees(r.Lab[(s * u + i1) * 3 + 1], r.Lab[(s * u + i1) * 3 + 2]),
                        Perceptual.HueDegrees(r.Lab[(s * u + i2) * 3 + 1], r.Lab[(s * u + i2) * 3 + 2]));
            }
        }
        double travel = 0, net = 0; var bins = new HashSet<int>();
        for (int s = start + 1; s < r.Samples; s++) if (lit[s] && lit[s - 1]) { float d = Perceptual.HueDelta(hue[s - 1], hue[s]); travel += Math.Abs(d); net += d; }
        for (int s = start; s < r.Samples; s++) if (lit[s]) bins.Add((int)(hue[s] / 30f) % 12);
        m["color.huePerMin"] = travel / minutes; m["color.netHueDegPerMin"] = net / minutes; m["color.hueBinsVisited"] = bins.Count;
        var ch = Enumerable.Range(start, n).Where(s => lit[s]).Select(s => chroma[s]).ToArray();
        m["color.chroma.mean"] = ch.Length > 0 ? Mean(ch) : 0; m["color.chroma.std"] = ch.Length > 0 ? Std(ch) : 0;
        var sp = Enumerable.Range(start, n).Where(s => lit[s] && sep[s] > 0).Select(s => sep[s]).ToArray();
        m["color.roleSeparationDeg.mean"] = sp.Length > 0 ? Mean(sp) : 0; m["color.roleSeparationDeg.std"] = sp.Length > 0 ? Std(sp) : 0;
        m["color.roleSeparationDeg.min"] = sp.Length > 0 ? sp.Min() : 0; m["color.roleSeparationDeg.max"] = sp.Length > 0 ? sp.Max() : 0;
        m["color.roleSepBuckets"] = sp.Select(x => (int)(x / 30f)).Distinct().Count();

        // palette signatures every 10 s (from the live palette's hues)
        var palSigs = new List<string>(); int sliceStep = (int)Math.Round(10.0 / dtS);
        for (int s = start; s < r.Samples; s += sliceStep)
            palSigs.Add($"{(int)(r.PrimaryHue[s] / 30f)}:{(int)(Perceptual.HueDelta(r.PrimaryHue[s], r.SecondaryHue[s]) / 30f)}");
        m["color.paletteDistinct"] = palSigs.Distinct().Count();
        int palRepeat = 0; for (int i = 6; i < palSigs.Count; i++) if (palSigs.Skip(i - 6).Take(6).Contains(palSigs[i]) && palSigs[i] != palSigs[i - 1]) palRepeat++;
        m["color.paletteRepeatFraction"] = palSigs.Count > 6 ? (double)palRepeat / (palSigs.Count - 6) : 0;

        // ---- Motion: ripple over 10 s, dominant period of the detrended total
        int w10 = (int)Math.Round(10.0 / dtS); double rip = 0; int ripN = 0;
        for (int s = start; s + w10 < r.Samples; s += w10 / 2) { rip += Ripple(total, s, s + w10); ripN++; }
        m["motion.ripple10s.mean"] = ripN > 0 ? rip / ripN : 0;
        var (period, strength) = DominantPeriod(Detrend(tot, (int)Math.Round(40.0 / dtS)), dtS, 3.0, 60.0);
        m["motion.dominantPeriodSec"] = period; m["motion.dominantPeriodStrength"] = strength;

        // ---- Transition: blend runs from the layers' own progress, and "stillness" from one-second change
        Runs(r.ColorProgress, start, dtS, out var cCount, out var cDur, out var cGap);
        Runs(r.StageProgress, start, dtS, out var sCount, out var sDur, out var sGap);
        m["transition.color.blends"] = cCount; m["transition.color.blendSec"] = cDur; m["transition.color.cadenceSec"] = cGap;
        m["transition.stage.blends"] = sCount; m["transition.stage.blendSec"] = sDur; m["transition.stage.cadenceSec"] = sGap;
        int w1 = (int)Math.Round(1.0 / dtS); int still = 0, longestStill = 0, run = 0, moving = 0; var oneSec = new List<float>();
        for (int s = start; s + w1 < r.Samples; s++)
        {
            var (c, l, spf) = Components(r, s, s + w1);
            float score = Normalised(c, l, spf); oneSec.Add(score);
            if (score < Thresholds.StillFraction) { still++; run++; longestStill = Math.Max(longestStill, run); } else { run = 0; moving++; }
        }
        m["transition.movingFraction"] = oneSec.Count > 0 ? (double)moving / oneSec.Count : 0;
        m["transition.longestStillSec"] = longestStill * dtS;
        var one = oneSec.OrderBy(x => x).ToArray();
        m["continuity.oneSecScore.p95"] = one.Length > 0 ? Pct(one, 95) : 0; m["continuity.oneSecScore.max"] = one.Length > 0 ? one[^1] : 0;

        // ---- The 20-second test
        var (glance, watcher, wc, wl, ws, wm) = Windows(r, start, Thresholds.WindowSeconds);
        m["window.count"] = glance.Length;
        if (glance.Length > 0)
        {
            var g = glance.OrderBy(x => x).ToArray();
            foreach (var p in new[] { 5, 10, 25, 50, 75, 90 }) m[$"window.score.p{p}"] = Pct(g, p);
            m["window.pctAbove1"] = 100.0 * glance.Count(x => x >= 1f) / glance.Length;
            m["window.pctAbove0.5"] = 100.0 * glance.Count(x => x >= 0.5f) / glance.Length;
            m["window.pctAbove2"] = 100.0 * glance.Count(x => x >= 2f) / glance.Length;
            m["window.watcher.pctAbove1"] = 100.0 * watcher.Count(x => x >= 1f) / watcher.Length;
            m["window.colour.pctAbove1"] = 100.0 * wc.Count(x => x >= 1f) / wc.Length;
            m["window.lightness.pctAbove1"] = 100.0 * wl.Count(x => x >= 1f) / wl.Length;
            m["window.spatial.pctAbove1"] = 100.0 * ws.Count(x => x >= 1f) / ws.Length;
            m["window.motion.pctAbove1"] = 100.0 * wm.Count(x => x >= 1f) / wm.Length;
            int longest = 0, cur = 0; foreach (var x in glance) { if (x < 1f) { cur++; longest = Math.Max(longest, cur); } else cur = 0; }
            m["window.longestLowSec"] = longest * dtS;
            var (sp2, ss2) = DominantPeriod(Detrend(glance, (int)Math.Round(120.0 / dtS)), dtS, 20.0, 300.0);
            m["window.scorePeriodSec"] = sp2; m["window.scorePeriodStrength"] = ss2;
        }

        // ---- Long-term variety: 10 s slices, discrete signatures; coverage at 5/10/15 min; repeats; revisits
        var sigs = new List<string>(); var sliceStarts = new List<int>();
        for (int s = start; s < r.Samples; s += sliceStep)
        {
            sigs.Add(Signature(r, s, hue, chroma, sep, lit)); sliceStarts.Add(s);
        }
        foreach (var minute in new[] { 5, 10, 15 })
        {
            int lim = (int)Math.Min(sigs.Count, minute * 60.0 / 10.0);
            m[$"variety.distinct@{minute}min"] = sigs.Take(lim).Distinct().Count();
        }
        int rep = 0; for (int i = 6; i < sigs.Count; i++) if (sigs.Skip(i - 6).Take(6).Contains(sigs[i]) && sigs[i] != sigs[i - 1]) rep++;
        m["variety.repeatWithin6Fraction"] = sigs.Count > 6 ? (double)rep / (sigs.Count - 6) : 0;
        int revisits = 0, considered = 0, minGap = (int)Math.Round(60.0 / dtS);
        for (int i = 0; i < sliceStarts.Count; i++)
        {
            double best = double.MaxValue;
            for (int j = 0; j < i; j++)
            {
                if (sliceStarts[i] - sliceStarts[j] < minGap) continue;
                var (c, l, spf) = Components(r, sliceStarts[j], sliceStarts[i]);
                best = Math.Min(best, Normalised(c, l, spf));
            }
            if (best < double.MaxValue) { considered++; if (best < 0.5) revisits++; }
        }
        m["variety.revisitFraction"] = considered > 0 ? (double)revisits / considered : 0;

        // ---- Compliance and continuity
        m["compliance.forbiddenActiveTicks"] = r.ForbiddenActiveTicks; m["compliance.effectTicks"] = r.EffectTicks;
        m["compliance.forcedBlendSamples"] = r.ForcedBlendSamples; m["compliance.maxDimmer"] = r.MaxDimmer;
        m["continuity.snapTicks"] = r.SnapTicks; m["continuity.maxTickDL"] = r.MaxTickDL; m["continuity.maxTickDE"] = r.MaxTickDE;
        return sum;
    }

    private static string Signature(RunRecord r, int s, float[] hue, float[] chroma, float[] sep, bool[] lit)
    {
        int u = r.Units; string mask = "";
        float tot = 0; for (int k = 0; k < u; k++) tot += r.Y[s * u + k];
        for (int k = 0; k < u; k++) mask += r.Y[s * u + k] > 1e-3f ? '1' : '0';
        if (!lit[s]) return "dark";
        return $"{(int)(hue[s] / 30f)}|{(int)(chroma[s] / 0.04f)}|{(int)(sep[s] / 30f)}|{(int)(tot / 0.05f)}|{mask}";
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────

    internal static double Mean(float[] x) => x.Length == 0 ? 0 : x.Average();
    internal static double Std(float[] x) { if (x.Length == 0) return 0; double m = x.Average(); return Math.Sqrt(x.Sum(v => (v - m) * (v - m)) / x.Length); }
    internal static float Pct(float[] sorted, int p) => sorted.Length == 0 ? 0 : sorted[(int)Math.Clamp(Math.Round((p / 100.0) * (sorted.Length - 1)), 0, sorted.Length - 1)];

    /// <summary>Subtracts a centred moving average of <paramref name="window"/> samples.</summary>
    internal static float[] Detrend(float[] x, int window)
    {
        var o = new float[x.Length]; int h = Math.Max(1, window / 2);
        double run = 0; int lo = 0, hi = -1;
        for (int i = 0; i < x.Length; i++)
        {
            int newHi = Math.Min(x.Length - 1, i + h), newLo = Math.Max(0, i - h);
            while (hi < newHi) { hi++; run += x[hi]; }
            while (lo < newLo) { run -= x[lo]; lo++; }
            o[i] = x[i] - (float)(run / (hi - lo + 1));
        }
        return o;
    }

    /// <summary>The lag (seconds) of the strongest autocorrelation peak between the bounds, and its normalised strength; (0, 0) if none exceeds 0.3.</summary>
    internal static (double Period, double Strength) DominantPeriod(float[] x, double sampleSeconds, double minSec, double maxSec)
    {
        int lo = Math.Max(1, (int)(minSec / sampleSeconds)), hi = Math.Min(x.Length / 2, (int)(maxSec / sampleSeconds));
        double denom = 0; for (int i = 0; i < x.Length; i++) denom += x[i] * x[i];
        if (denom < 1e-12 || hi <= lo) return (0, 0);
        double best = 0; int bestLag = 0; var ac = new double[hi + 2];
        for (int lag = lo - 1; lag <= hi + 1; lag++)
        {
            double sum = 0; for (int i = 0; i + lag < x.Length; i++) sum += x[i] * x[i + lag];
            ac[Math.Min(lag, ac.Length - 1)] = sum / denom;
        }
        for (int lag = lo; lag <= hi; lag++)
            if (ac[lag] > ac[lag - 1] && ac[lag] >= ac[lag + 1] && ac[lag] > best) { best = ac[lag]; bestLag = lag; }
        return best > 0.3 ? (bestLag * sampleSeconds, best) : (0, 0);
    }

    /// <summary>Blend runs (progress &gt; 0): how many, their mean length, and the mean start-to-start interval.</summary>
    internal static void Runs(float[] progress, int start, double dtS, out int count, out double meanDur, out double meanGap)
    {
        var starts = new List<int>(); var lens = new List<int>(); int cur = 0; bool inRun = false;
        for (int s = start; s < progress.Length; s++)
        {
            if (progress[s] > 0f) { if (!inRun) { starts.Add(s); inRun = true; cur = 0; } cur++; }
            else if (inRun) { lens.Add(cur); inRun = false; }
        }
        if (inRun) lens.Add(cur);
        count = starts.Count;
        meanDur = lens.Count > 0 ? lens.Average() * dtS : 0;
        meanGap = starts.Count > 1 ? (starts[^1] - starts[0]) * dtS / (starts.Count - 1) : 0;
    }
}
