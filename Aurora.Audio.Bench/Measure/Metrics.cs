using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Bench.Measure;

public sealed record MatchResult(int TruePositives, int FalsePositives, int FalseNegatives, IReadOnlyList<(int Truth, int Detection)> Pairs);

/// <summary>Precision/recall of one event kind plus the decomposed timing of its matched events (milliseconds).</summary>
public sealed record KindScore(
    string Kind, int Truth, int Detected, int TruePositives, int FalsePositives, int FalseNegatives,
    double Precision, double Recall,
    double TotalDelayMedianMs, double TotalDelayP95Ms,
    double AlgorithmDelayMedianMs, double TimestampOffsetMedianMs);

public sealed record BeatScore(
    bool Evaluated, string Note, int TruthBeats, int Detections, double RecallPct,
    double BiasMs, double BiasPeriodFraction, double ResidualMadMs, double ResidualP95Ms,
    double AlignedPct, double DriftMsPerMin);

public sealed record BpmScore(
    double FirstSustainedExactS, double FirstTempoLockedS,
    double ExactPct, double HalfPct, double DoublePct, double OtherPct, double InactivePct,
    double LockedWrongPct, double MedianAbsErrorPct,
    IReadOnlyList<(double AtS, double? ReacquireS)> Reacquisition,
    double ImpliedVsPublishedMismatchPct, int PhaseWrapsWithoutBeat, int Beats);

public sealed record BreakdownScore(
    int BeatsInsideBreak, double ReliabilityNonePct, double ReliabilityApproxOrBetterPct,
    double ReturnFirstBeatErrorMs, double ReturnRealignedAfterBeats, double ReliabilityRestoredAfterS);

public sealed record QuietScore(
    int Beats, int Kicks, int Snares, int Hats, int Impacts, double TransientDutyPct,
    double ReliabilityApproxOrBetterPct, double FirstSilentS, double BpmActivePct);

public sealed record PerfScore(double RealtimeFactor, double CpuPctOneCore, double HopP50Us, double HopP99Us, double HopMaxUs, double AllocBytesPerAudioSecond, int Frames);

public sealed record ScenarioMetrics(
    string ScenarioId, string Category, string Plan,
    IReadOnlyList<KindScore> Kinds, KindScore TransientVsAnyDrum, BeatScore Beat, BpmScore Bpm,
    BreakdownScore? Breakdown, QuietScore? Quiet, PerfScore Perf);

/// <summary>
/// Compares the output of a <see cref="ReplayResult"/> to <see cref="GroundTruth"/>. Pure functions of those two
/// inputs. Tolerances are parameters, fixed in <see cref="Config"/> for the baseline and never tuned to a result.
/// </summary>
public static class Metrics
{
    public static class Config
    {
        /// <summary>A detection counts for a truth event if it is reported from <c>PreS</c> before to <c>PostS</c> after it.</summary>
        public const double PreS = 0.020, PostS = 0.100;
        public const double WarmupS = 10;
        public const double BpmTolerance = 0.03;
        public const double SustainS = 2;
    }

    // ── matching ───────────────────────────────────────────────────────────

    /// <summary>Greedy one-to-one matching of ascending truth and detection times within [−pre, +post] of the truth time.</summary>
    public static MatchResult Match(IReadOnlyList<double> truth, IReadOnlyList<double> det, double preS = Config.PreS, double postS = Config.PostS)
    {
        var pairs = new List<(int, int)>();
        int di = 0, fn = 0;
        for (int ti = 0; ti < truth.Count; ti++)
        {
            double t = truth[ti];
            while (di < det.Count && det[di] < t - preS) di++;
            if (di < det.Count && det[di] <= t + postS) { pairs.Add((ti, di)); di++; }
            else fn++;
        }
        int tp = pairs.Count;
        return new MatchResult(tp, det.Count - tp, fn, pairs);
    }

    private static List<ReplayFrame> FramesWhere(ReplayResult r, Func<AudioSnapshot, bool> flag) =>
        r.Frames.Where(f => flag(f.Snapshot)).ToList();

    private static KindScore ScoreKind(string name, IReadOnlyList<double> truth, List<ReplayFrame> detFrames)
    {
        var det = detFrames.Select(f => f.ArrivalSeconds).ToList();
        var m = Match(truth, det);
        var total = new List<double>(); var alg = new List<double>(); var stamp = new List<double>();
        foreach (var (ti, di) in m.Pairs)
        {
            var f = detFrames[di];
            total.Add((f.ArrivalSeconds - truth[ti]) * 1000);
            alg.Add((f.SourceEndSeconds - truth[ti]) * 1000);
            stamp.Add((f.ArrivalSeconds - f.SourceEndSeconds) * 1000);
        }
        total.Sort();
        double prec = det.Count > 0 ? (double)m.TruePositives / det.Count : double.NaN;
        double rec  = truth.Count > 0 ? (double)m.TruePositives / truth.Count : double.NaN;
        return new KindScore(name, truth.Count, det.Count, m.TruePositives, m.FalsePositives, m.FalseNegatives, prec, rec,
            Stats.Percentile(total, 0.5), Stats.Percentile(total, 0.95), Stats.Median(alg), Stats.Median(stamp));
    }

    // ── per scenario ───────────────────────────────────────────────────────

    public static ScenarioMetrics Evaluate(Scenario s, ReplayResult r) => Evaluate(s.Id, s.Category, s.Truth, r);

    public static ScenarioMetrics Evaluate(string id, string category, GroundTruth truth, ReplayResult r)
    {
        var kinds = new List<KindScore>
        {
            ScoreKind("kick",   truth.EventSeconds(DrumKind.Kick).ToList(),  FramesWhere(r, s => s.Energy.Percussion?.IsKick == true)),
            ScoreKind("snare",  truth.EventSeconds(DrumKind.Snare).ToList(), FramesWhere(r, s => s.Energy.Percussion?.IsSnare == true)),
            ScoreKind("hat",    truth.EventSeconds(DrumKind.Hat).ToList(),   FramesWhere(r, s => s.Energy.Percussion?.IsHiHat == true)),
        };
        var anyDrum = truth.Events.Where(e => e.Gain >= 0.15f).Select(e => truth.Seconds(e.Sample)).OrderBy(x => x).ToList();
        var transient = ScoreKind("transient(IsHit)", anyDrum, FramesWhere(r, s => s.Energy.Transient.IsHit));

        var bpm   = ScoreBpm(truth, r);
        var beat  = ScoreBeats(truth, r, bpm);
        var bpm2  = bpm with { };
        return new ScenarioMetrics(id, category, r.PlanName, kinds, transient, beat, bpm2,
            truth.KicklessSpans.Count > 0 ? ScoreBreakdown(truth, r, beat) : null,
            truth.NoRhythm ? ScoreQuiet(truth, r) : null,
            ScorePerf(r));
    }

    // ── BPM ────────────────────────────────────────────────────────────────

    private enum BpmClass { Exact, Half, Double, Other, Inactive }

    private static BpmClass Classify(double published, double truthBpm)
    {
        if (published <= 0) return BpmClass.Inactive;
        double ratio = published / truthBpm;
        if (Math.Abs(ratio - 1) <= Config.BpmTolerance) return BpmClass.Exact;
        if (Math.Abs(ratio / 0.5 - 1) <= Config.BpmTolerance) return BpmClass.Half;
        if (Math.Abs(ratio / 2 - 1) <= Config.BpmTolerance) return BpmClass.Double;
        return BpmClass.Other;
    }

    private static double Published(AudioSnapshot s) => s.Rhythm.Bpm.IsActive ? s.Rhythm.Bpm.Bpm : 0;

    private static BpmScore ScoreBpm(GroundTruth truth, ReplayResult r)
    {
        var rows = r.Frames.Select(f =>
        {
            long srcSample = (long)(f.SourceEndSeconds * truth.SampleRate);
            return (F: f, Truth: truth.BpmAt(srcSample), T: f.ArrivalSeconds);
        }).Where(x => x.Truth > 0).ToList();

        double firstExact = FirstSustained(rows.Select(x => (x.T, Classify(Published(x.F.Snapshot), x.Truth) == BpmClass.Exact)), 0);
        double firstLocked = r.Frames.Where(f => f.Snapshot.Rhythm.Tempo == TempoState.Locked).Select(f => f.ArrivalSeconds).DefaultIfEmpty(double.NaN).First();

        var scored = rows.Where(x => x.T >= Config.WarmupS).ToList();
        double Share(BpmClass c) => scored.Count == 0 ? double.NaN : scored.Count(x => Classify(Published(x.F.Snapshot), x.Truth) == c) / (double)scored.Count;

        var lockedRows = rows.Where(x => x.F.Snapshot.Rhythm.Tempo == TempoState.Locked).ToList();
        double lockedWrong = lockedRows.Count == 0 ? double.NaN
            : lockedRows.Count(x => Classify(Published(x.F.Snapshot), x.Truth) != BpmClass.Exact) / (double)lockedRows.Count;

        var errs = scored.Where(x => Published(x.F.Snapshot) > 0).Select(x => Math.Abs(Published(x.F.Snapshot) / x.Truth - 1) * 100).ToList();

        var reacq = new List<(double, double?)>();
        foreach (var step in truth.TempoSteps)
        {
            double c = truth.Seconds(step.Sample);
            double t = FirstSustained(rows.Where(x => x.T >= c).Select(x => (x.T, Classify(Published(x.F.Snapshot), x.Truth) == BpmClass.Exact)), 0);
            reacq.Add((c, double.IsNaN(t) ? null : t - c));
        }

        // BPM published vs the beat grid actually emitted
        var beatFrames = r.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat).ToList();
        int mismatch = 0, considered = 0;
        for (int i = 3; i < beatFrames.Count; i++)
        {
            var s = beatFrames[i].Snapshot;
            if (s.Rhythm.Reliability < RhythmReliability.Approximate || !s.Rhythm.Bpm.IsActive) continue;
            var iv = new[] { beatFrames[i].ArrivalSeconds - beatFrames[i - 1].ArrivalSeconds,
                             beatFrames[i - 1].ArrivalSeconds - beatFrames[i - 2].ArrivalSeconds,
                             beatFrames[i - 2].ArrivalSeconds - beatFrames[i - 3].ArrivalSeconds };
            double implied = 60.0 / Stats.Median(iv);
            considered++;
            if (Math.Abs(implied / s.Rhythm.Bpm.Bpm - 1) > 0.04) mismatch++;
        }

        // Show's MusicalClock fires a beat on every phase decrease while Reliability >= Approximate
        // (Phase is still ~1 on the IsBeat frame and wraps on the next, so a wrap is only "phantom" if no IsBeat in the 3 frames before it.)
        int wrapsNoBeat = 0, sinceBeat = 99; float lastPhase = -1;
        foreach (var f in r.Frames)
        {
            var s = f.Snapshot;
            sinceBeat = s.Rhythm.Beat.IsBeat ? 0 : sinceBeat + 1;
            if (s.Rhythm.Reliability >= RhythmReliability.Approximate)
            {
                if (lastPhase >= 0 && s.Rhythm.Beat.Phase < lastPhase && sinceBeat > 3) wrapsNoBeat++;
                lastPhase = s.Rhythm.Beat.Phase;
            }
            else lastPhase = -1;
        }

        return new BpmScore(firstExact, firstLocked, Share(BpmClass.Exact), Share(BpmClass.Half), Share(BpmClass.Double),
            Share(BpmClass.Other), Share(BpmClass.Inactive), lockedWrong, Stats.Median(errs), reacq,
            considered == 0 ? double.NaN : mismatch / (double)considered, wrapsNoBeat, beatFrames.Count);
    }

    /// <summary>Start time of the first run of <c>true</c> lasting at least <see cref="Config.SustainS"/>, or NaN.</summary>
    private static double FirstSustained(IEnumerable<(double T, bool Ok)> series, double from)
    {
        double? runStart = null;
        foreach (var (t, ok) in series)
        {
            if (t < from) continue;
            if (ok) { runStart ??= t; if (t - runStart.Value >= Config.SustainS) return runStart.Value; }
            else runStart = null;
        }
        return double.NaN;
    }

    // ── beat timing ────────────────────────────────────────────────────────

    private static BeatScore ScoreBeats(GroundTruth truth, ReplayResult r, BpmScore bpm)
    {
        var truthBeats = truth.Beats.Select(truth.Seconds).ToList();
        if (truthBeats.Count < 4) return new BeatScore(false, "no reference beat grid", 0, 0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);

        // Evaluate from the first moment Audio claims a tempo lock (a claim, not a correctness judgement).
        double from = bpm.FirstTempoLockedS;
        if (double.IsNaN(from)) return new BeatScore(false, "never reported Tempo=Locked", truthBeats.Count, r.Frames.Count(f => f.Snapshot.Rhythm.Beat.IsBeat), 0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);

        var det = r.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat && f.ArrivalSeconds >= from).Select(f => f.ArrivalSeconds).ToList();
        if (det.Count < 4) return new BeatScore(false, "fewer than 4 beats after lock", truthBeats.Count, det.Count, 0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);

        var err = new List<double>(); var periods = new List<double>(); var times = new List<double>();
        foreach (double d in det)
        {
            int i = truthBeats.BinarySearch(d);
            if (i < 0) i = ~i;
            int a = Math.Max(0, i - 1), b = Math.Min(truthBeats.Count - 1, i);
            int nearest = Math.Abs(truthBeats[a] - d) <= Math.Abs(truthBeats[b] - d) ? a : b;
            int pi = Math.Clamp(nearest, 0, truthBeats.Count - 2);
            err.Add((d - truthBeats[nearest]) * 1000);
            periods.Add((truthBeats[pi + 1] - truthBeats[pi]) * 1000);
            times.Add(d);
        }
        double bias = Stats.Median(err);
        var resid = err.Select(e => e - bias).ToList();
        double medPeriod = Stats.Median(periods);
        var absSorted = resid.Select(Math.Abs).OrderBy(x => x).ToList();
        int aligned = 0;
        var xs = new List<double>(); var ys = new List<double>();
        for (int k = 0; k < resid.Count; k++)
        {
            if (Math.Abs(resid[k]) < periods[k] / 8) aligned++;
            if (Math.Abs(resid[k]) < periods[k] / 4) { xs.Add(times[k]); ys.Add(err[k]); }
        }
        double driftPerS = Stats.Slope(xs, ys);                       // ms per second
        // recall: truth beats (after lock) that have an aligned detection within ±period/4 of truth + bias
        var evalTruth = truthBeats.Where(t => t >= from).ToList();
        int hit = 0;
        foreach (double t in evalTruth)
        {
            double target = t + bias / 1000;
            int i = det.BinarySearch(target); if (i < 0) i = ~i;
            bool ok = (i < det.Count && Math.Abs(det[i] - target) < medPeriod / 4000)
                   || (i > 0 && Math.Abs(det[i - 1] - target) < medPeriod / 4000);
            if (ok) hit++;
        }
        return new BeatScore(true, "", evalTruth.Count, det.Count, evalTruth.Count == 0 ? double.NaN : hit / (double)evalTruth.Count * 100,
            bias, bias / medPeriod, Stats.Mad(resid), Stats.Percentile(absSorted, 0.95), aligned / (double)resid.Count * 100, driftPerS * 60);
    }

    // ── breakdown, quiet, perf ─────────────────────────────────────────────

    private static BreakdownScore ScoreBreakdown(GroundTruth truth, ReplayResult r, BeatScore beat)
    {
        var span = truth.KicklessSpans[0];
        double s0 = truth.Seconds(span.Start), s1 = truth.Seconds(span.End);
        var inside = r.Frames.Where(f => f.ArrivalSeconds >= s0 && f.ArrivalSeconds < s1).ToList();
        int beatsInside = inside.Count(f => f.Snapshot.Rhythm.Beat.IsBeat);
        double none = inside.Count == 0 ? double.NaN : inside.Count(f => f.Snapshot.Rhythm.Reliability == RhythmReliability.None) / (double)inside.Count;
        double ok   = inside.Count == 0 ? double.NaN : inside.Count(f => f.Snapshot.Rhythm.Reliability >= RhythmReliability.Approximate) / (double)inside.Count;

        // Bias from the groove before the break, then the first beats after the return
        var truthBeats = truth.Beats.Select(truth.Seconds).ToList();
        double Err(double d)
        {
            int i = truthBeats.BinarySearch(d); if (i < 0) i = ~i;
            int a = Math.Max(0, i - 1), b = Math.Min(truthBeats.Count - 1, i);
            double tb = Math.Abs(truthBeats[a] - d) <= Math.Abs(truthBeats[b] - d) ? truthBeats[a] : truthBeats[b];
            return (d - tb) * 1000;
        }
        var pre = r.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat && f.ArrivalSeconds < s0 && f.ArrivalSeconds > s0 - 8).Select(f => Err(f.ArrivalSeconds)).ToList();
        double bias = pre.Count > 0 ? Stats.Median(pre) : double.NaN;
        var post = r.Frames.Where(f => f.Snapshot.Rhythm.Beat.IsBeat && f.ArrivalSeconds >= s1).Take(16).Select(f => Err(f.ArrivalSeconds)).ToList();
        double firstErr = post.Count > 0 && !double.IsNaN(bias) ? post[0] - bias : double.NaN;
        double period = Stats.Median(truth.BeatBpm.Select(b => 60000.0 / b));
        double realign = double.NaN;
        for (int i = 0; i < post.Count && !double.IsNaN(bias); i++)
            if (Math.Abs(post[i] - bias) < period / 8) { realign = i; break; }
        var restored = r.Frames.FirstOrDefault(f => f.ArrivalSeconds >= s1 && f.Snapshot.Rhythm.Reliability >= RhythmReliability.Approximate);
        return new BreakdownScore(beatsInside, none, ok, firstErr, realign, restored == null ? double.NaN : restored.ArrivalSeconds - s1);
    }

    private static QuietScore ScoreQuiet(GroundTruth truth, ReplayResult r)
    {
        int Count(Func<AudioSnapshot, bool> f) => r.Frames.Count(x => f(x.Snapshot));
        int n = Math.Max(1, r.Frames.Count);
        var firstSilent = r.Frames.FirstOrDefault(f => f.Snapshot.Quiet.IsSilent);
        return new QuietScore(
            Count(s => s.Rhythm.Beat.IsBeat), Count(s => s.Energy.Percussion?.IsKick == true), Count(s => s.Energy.Percussion?.IsSnare == true),
            Count(s => s.Energy.Percussion?.IsHiHat == true), Count(s => s.Energy.Percussion?.IsImpact == true),
            Count(s => s.Energy.Transient.IsHit) * 100.0 / n,
            Count(s => s.Rhythm.Reliability >= RhythmReliability.Approximate) * 100.0 / n,
            firstSilent?.ArrivalSeconds ?? double.NaN,
            Count(s => s.Rhythm.Bpm.IsActive) * 100.0 / n);
    }

    private static PerfScore ScorePerf(ReplayResult r)
    {
        var us = r.PerHopMicros.OrderBy(x => x).ToList();
        double rtf = r.RealtimeFactor;
        return new PerfScore(rtf, 100.0 / rtf, Stats.Percentile(us, 0.5), Stats.Percentile(us, 0.99), us.Count == 0 ? double.NaN : us[^1],
            r.SourceSeconds > 0 ? r.AllocatedBytes / r.SourceSeconds : double.NaN, r.Frames.Count);
    }
}
