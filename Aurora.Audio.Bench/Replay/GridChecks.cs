namespace Aurora.Audio.Bench.Replay;

/// <summary>
/// The adapter's fidelity contract, checkable on any replay whatever the detector gets wrong: the grid may be at the wrong
/// tempo, but it must be faithful to the pulses it was given.
/// </summary>
public static class GridChecks
{
    public sealed record Report(int Beats, int Confirmed, int Bridged, int Unexplained, int Pulses, int PulsesAnswered, int GridEpochs, IReadOnlyList<string> Violations);

    /// <param name="pulses">Observed beat times (seconds, AudioTime domain), ascending.</param>
    /// <param name="crossings">Beats delivered to one consumer, in delivery order.</param>
    public static Report Verify(IReadOnlyList<double> pulses, IReadOnlyList<BeatCrossing> crossings)
    {
        const double Tolerance = 0.30;       // the adapter's own on-grid limit, in periods
        const double BridgeBeats = 1.6;      // a grid predicts this far past its last evidence before it counts as Holding
        var violations = new List<string>();
        var beats = crossings.Where(c => !c.IsExtrapolated && !c.IsStale).ToList();
        var times = beats.Select(c => c.Time.Seconds).ToList();
        int confirmed = 0, bridged = 0, unexplained = 0;

        double Local(int i) => i > 0 && beats[i].GridEpoch == beats[i - 1].GridEpoch ? times[i] - times[i - 1]
                             : i + 1 < times.Count && beats[i + 1].GridEpoch == beats[i].GridEpoch ? times[i + 1] - times[i] : 0.5;

        for (int i = 0; i < beats.Count; i++)
        {
            double t = times[i], p = Local(i);
            // newest pulse not later than this beat (plus tolerance): the evidence this beat is predicted from
            int j = pulses.ToList().FindLastIndex(u => u <= t + Tolerance * p);
            if (j < 0) { unexplained++; violations.Add($"beat {beats[i].Beat} at {t:0.000}: no pulse before it"); continue; }
            double lag = (t - pulses[j]) / p, whole = Math.Round(lag);
            if (whole <= 0 && Math.Abs(lag) <= Tolerance) confirmed++;
            else if (whole >= 1 && whole <= 2 && lag <= BridgeBeats + Tolerance && Math.Abs(lag - whole) <= Tolerance) bridged++;
            else { unexplained++; violations.Add($"beat {beats[i].Beat} (epoch {beats[i].GridEpoch}) at {t:0.000}: {lag:0.00} periods after the newest pulse"); }
        }

        int answered = 0, counted = 0;
        foreach (double u in pulses.Skip(4))
        {
            counted++;
            int k = times.FindLastIndex(x => x <= u + 0.5);
            double p = k >= 0 ? Local(k) : 0.5;
            if (times.Any(x => Math.Abs(x - u) <= Tolerance * Math.Max(0.3, p))) answered++;
        }
        return new Report(beats.Count, confirmed, bridged, unexplained, counted, answered, crossings.Select(c => c.GridEpoch).Distinct().Count(), violations);
    }
}
