namespace Aurora.Audio.Bench.Measure;

public static class Stats
{
    public static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) return double.NaN;
        double idx = p * (sorted.Count - 1);
        int lo = (int)Math.Floor(idx), hi = (int)Math.Ceiling(idx);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (idx - lo);
    }

    public static double Median(IEnumerable<double> values)
    {
        var s = values.OrderBy(x => x).ToList();
        return Percentile(s, 0.5);
    }

    public static double Mean(IEnumerable<double> values)
    {
        var l = values as IList<double> ?? values.ToList();
        return l.Count == 0 ? double.NaN : l.Average();
    }

    /// <summary>Median absolute deviation about the median.</summary>
    public static double Mad(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return double.NaN;
        double m = Median(values);
        return Median(values.Select(v => Math.Abs(v - m)));
    }

    /// <summary>Least-squares slope of y against x.</summary>
    public static double Slope(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        int n = x.Count;
        if (n < 3) return double.NaN;
        double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0;
        for (int i = 0; i < n; i++) { sxy += (x[i] - mx) * (y[i] - my); sxx += (x[i] - mx) * (x[i] - mx); }
        return sxx > 0 ? sxy / sxx : double.NaN;
    }

    public static string S(double v, string fmt = "0.0") => F(v, fmt);
    public static string F(double v, string fmt = "0.0") => double.IsNaN(v) ? "–" : v.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture);
    public static string Pct(double v) => double.IsNaN(v) ? "–" : (v * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";
}
