using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Bench.Measure;

/// <summary>A periodic consumer: a nominal tick rate, scheduling jitter, randomly skipped ticks and periodic stalls.</summary>
public sealed record ConsumerProfile(
    string Name, double Hz, double JitterSigmaMs = 0, double DropProbability = 0,
    double StallEverySeconds = 0, double StallSeconds = 0, ulong Seed = 7)
{
    public static ConsumerProfile Show30 { get; } = new("Show 30 Hz", 30);
    public static ConsumerProfile Dmx44 { get; } = new("DMX 44 Hz", 44);
    public static ConsumerProfile ShowJittery { get; } = new("Show 30 Hz, jitter 6 ms, 10% dropped", 30, 6, 0.10);
    public static ConsumerProfile ShowStalls { get; } = new("Show 30 Hz, 400 ms stall every 5 s", 30, 2, 0, 5, 0.4);
}

public sealed record FlagObservation(
    string Flag, int Produced, int SeenDistinct, int SeenTicks, double SeenPct, int DuplicateObservations);

public sealed record ConsumerResult(
    string Consumer, string Plan, string Scenario, int Ticks, double MedianObservationDelayMs, double MaxSnapshotAgeMs,
    IReadOnlyList<FlagObservation> Flags, double BeatCountDeltaSeenPct, double PhaseWrapSeenPct);

/// <summary>
/// Replays a recorded stream of published snapshots to a simulated polling consumer and counts what it sees.
/// A consumer at tick time <c>t</c> reads whatever snapshot was latest at <c>t</c> — exactly what Show's
/// <c>ShowContext.Audio = Latest</c> does. Production time of a snapshot is its callback's arrival time; analysis is
/// treated as instantaneous (measured separately: tens of microseconds per hop).
/// </summary>
public static class ConsumerSim
{
    private static readonly (string Name, Func<AudioSnapshot, bool> Flag)[] Flags =
    {
        ("Beat.IsBeat",         s => s.Rhythm.Beat.IsBeat),
        ("Beat.IsBarBoundary",  s => s.Rhythm.Beat.IsBarBoundary),
        ("Percussion.IsKick",   s => s.Energy.Percussion?.IsKick == true),
        ("Percussion.IsSnare",  s => s.Energy.Percussion?.IsSnare == true),
        ("Percussion.IsHiHat",  s => s.Energy.Percussion?.IsHiHat == true),
        ("Transient.IsHit",     s => s.Energy.Transient.IsHit),
    };

    public static List<double> TickTimes(ConsumerProfile p, double duration)
    {
        var rng = new Prng(p.Seed);
        var ticks = new List<double>();
        double period = 1.0 / p.Hz, last = -1;
        for (int k = 1; ; k++)
        {
            double t = k * period + rng.NextGaussian() * p.JitterSigmaMs / 1000.0;
            if (t > duration) break;
            if (p.DropProbability > 0 && rng.NextDouble() < p.DropProbability) continue;
            if (p.StallEverySeconds > 0)
            {
                double phase = t % p.StallEverySeconds;
                if (t > p.StallEverySeconds && phase < p.StallSeconds)
                {
                    // the thread is blocked: no ticks until the stall ends, then one catch-up tick
                    double resume = t - phase + p.StallSeconds;
                    if (last < resume) { t = resume; } else continue;
                }
            }
            if (t <= last) continue;
            ticks.Add(t);
            last = t;
        }
        return ticks;
    }

    public static ConsumerResult Observe(ConsumerProfile profile, ReplayResult run)
    {
        var frames = run.Frames;
        var arrivals = frames.Select(f => f.AvailableSeconds).ToArray();
        var ticks = TickTimes(profile, run.SourceSeconds);

        // index of the latest frame with Arrival <= t
        int Latest(double t)
        {
            int lo = 0, hi = arrivals.Length - 1, ans = -1;
            while (lo <= hi) { int mid = (lo + hi) / 2; if (arrivals[mid] <= t) { ans = mid; lo = mid + 1; } else hi = mid - 1; }
            return ans;
        }

        var seen = Flags.Select(_ => new HashSet<int>()).ToArray();
        var seenTicks = new int[Flags.Length];
        var delays = new List<double>();
        double maxAge = 0;
        long lastBeatCount = -1, beatCountSeen = 0;
        float lastPhase = -1; int wrapsSeen = 0;
        int lastFrame = -1;

        foreach (double t in ticks)
        {
            int fi = Latest(t);
            if (fi < 0) continue;
            var s = frames[fi].Snapshot;
            delays.Add((t - frames[fi].AvailableSeconds) * 1000);
            maxAge = Math.Max(maxAge, (t - frames[fi].AvailableSeconds) * 1000);
            for (int k = 0; k < Flags.Length; k++)
                if (Flags[k].Flag(s)) { seenTicks[k]++; seen[k].Add(fi); }

            // cumulative counter: BeatCount increments between consecutive observations (lossless by construction)
            if (lastBeatCount >= 0 && s.Rhythm.Beat.BeatCount > lastBeatCount) beatCountSeen += s.Rhythm.Beat.BeatCount - lastBeatCount;
            lastBeatCount = s.Rhythm.Beat.BeatCount;

            // Show's MusicalClock approach: a phase decrease between consecutive observed ticks
            if (s.Rhythm.Reliability >= RhythmReliability.Approximate)
            {
                if (lastPhase >= 0 && s.Rhythm.Beat.Phase < lastPhase && fi != lastFrame) wrapsSeen++;
                lastPhase = s.Rhythm.Beat.Phase;
            }
            else lastPhase = -1;
            lastFrame = fi;
        }

        var flagResults = new List<FlagObservation>();
        for (int k = 0; k < Flags.Length; k++)
        {
            int produced = frames.Count(f => Flags[k].Flag(f.Snapshot));
            flagResults.Add(new FlagObservation(Flags[k].Name, produced, seen[k].Count, seenTicks[k],
                produced == 0 ? double.NaN : seen[k].Count / (double)produced, seenTicks[k] - seen[k].Count));
        }
        int beatsProduced = frames.Count(f => f.Snapshot.Rhythm.Beat.IsBeat);
        long totalBeatCount = frames.Count == 0 ? 0 : frames[^1].Snapshot.Rhythm.Beat.BeatCount;
        // BeatCount counts from the first observation, so compare to the increase across the observed span
        double countPct = totalBeatCount == 0 ? double.NaN : beatCountSeen / (double)Math.Max(1, totalBeatCount - (frames.Count > 0 ? frames[0].Snapshot.Rhythm.Beat.BeatCount : 0));
        double wrapPct = beatsProduced == 0 ? double.NaN : wrapsSeen / (double)beatsProduced;

        delays.Sort();
        return new ConsumerResult(profile.Name, run.PlanName, run.ScenarioId, ticks.Count, Stats.Percentile(delays, 0.5), maxAge, flagResults, countPct, wrapPct);
    }
}
