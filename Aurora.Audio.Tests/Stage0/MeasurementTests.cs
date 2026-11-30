using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage0;

/// <summary>The measurement code itself, checked against hand-made inputs (never against detector output).</summary>
public class MeasurementTests
{
    [Fact]
    public void Match_PairsEachTruthWithAtMostOneDetection_InsideTheWindow()
    {
        var truth = new[] { 1.0, 2.0, 3.0, 4.0 };
        var det = new[] { 1.010, 2.090, 2.095, 3.5, 4.0 };    // 2.095 is a second hit on 2.0; 3.5 is far from 3.0
        var m = Metrics.Match(truth, det, 0.02, 0.10);
        m.TruePositives.Should().Be(3);                       // 1.0, 2.0, 4.0
        m.FalsePositives.Should().Be(2);                      // 2.095 and 3.5
        m.FalseNegatives.Should().Be(1);                      // 3.0
        m.Pairs.Select(p => p.Truth).Should().Equal(0, 1, 3);
    }

    [Fact]
    public void Match_AllowsEarlyDetectionsOnlyWithinThePreWindow()
    {
        var m = Metrics.Match(new[] { 1.0 }, new[] { 0.95 }, 0.02, 0.10);
        m.TruePositives.Should().Be(0);
        Metrics.Match(new[] { 1.0 }, new[] { 0.985 }, 0.02, 0.10).TruePositives.Should().Be(1);
    }

    [Fact]
    public void Match_HandlesEmptyInputs()
    {
        Metrics.Match(Array.Empty<double>(), new[] { 1.0 }).FalsePositives.Should().Be(1);
        Metrics.Match(new[] { 1.0 }, Array.Empty<double>()).FalseNegatives.Should().Be(1);
    }

    [Fact]
    public void Stats_PercentileMedianMadSlope()
    {
        var v = new List<double> { 1, 2, 3, 4, 5 };
        Stats.Percentile(v, 0.5).Should().Be(3);
        Stats.Percentile(v, 0.0).Should().Be(1);
        Stats.Percentile(v, 1.0).Should().Be(5);
        Stats.Percentile(v, 0.25).Should().Be(2);
        Stats.Median(new[] { 4.0, 1.0, 3.0, 2.0 }).Should().Be(2.5);
        Stats.Mad(new List<double> { 1, 1, 2, 2, 4, 6, 9 }).Should().Be(1);
        Stats.Slope(new List<double> { 0, 1, 2, 3 }, new List<double> { 1, 3, 5, 7 }).Should().BeApproximately(2, 1e-12);
    }

    [Fact]
    public void TempoMap_ConstantAndRamp_MatchClosedForms()
    {
        var c = new TempoMap().Constant(120, 16);
        c.TimeOfBeat(0).Should().Be(0);
        c.TimeOfBeat(4).Should().BeApproximately(2.0, 1e-12);
        c.BpmAtBeat(7).Should().Be(120);

        var r = new TempoMap().Ramp(120, 140, 64);
        r.TimeOfBeat(0).Should().Be(0);
        r.BpmAtBeat(0).Should().BeApproximately(120, 1e-9);
        r.BpmAtBeat(64).Should().BeApproximately(140, 1e-9);
        // numerical integral of 60/bpm(b) over the ramp equals the closed form
        double t = 0; const int n = 200000;
        for (int i = 0; i < n; i++) t += 60.0 / r.BpmAtBeat((i + 0.5) * 64.0 / n) * 64.0 / n;
        r.TimeOfBeat(64).Should().BeApproximately(t, 1e-5);
    }

    [Fact]
    public void TickTimes_AreDeterministic_Increasing_AndHonourStalls()
    {
        var p = ConsumerProfile.ShowStalls;
        var a = ConsumerSim.TickTimes(p, 30); var b = ConsumerSim.TickTimes(p, 30);
        a.Should().Equal(b);
        a.Zip(a.Skip(1), (x, y) => y > x).Should().OnlyContain(ok => ok);
        // during the 0.4 s stall that starts at t = 10 s no tick may occur except the catch-up at its end
        a.Count(t => t > 10.0 && t < 10.39).Should().Be(0);
        ConsumerSim.TickTimes(ConsumerProfile.Show30, 10).Count.Should().BeInRange(298, 300);
    }

    private static ReplayResult FakeRun(int frames, Func<int, AudioSnapshot> make)
    {
        var list = new List<ReplayFrame>();
        for (int i = 0; i < frames; i++)
        {
            double t = (i + 1) * 512.0 / 48000;
            list.Add(new ReplayFrame { Snapshot = make(i) with { CapturedAt = ReplayResult.T0 + TimeSpan.FromSeconds(t), FrameId = i }, ArrivalSeconds = t, SourceEndSeconds = t });
        }
        return new ReplayResult { ScenarioId = "fake", PlanName = "fake", SampleRate = 48000, SourceSeconds = frames * 512.0 / 48000, Frames = list };
    }

    [Fact]
    public void ConsumerSim_SeesAboutAThirdOfOneFrameFlags_AtThirtyHertz_AndAllOfThemFasterThanTheFrameRate()
    {
        // a flag on every 44th frame (about one per 0.47 s), each lasting exactly one 10.7 ms frame
        var run = FakeRun(5000, i => new AudioSnapshot
        {
            Rhythm = new RhythmState { Beat = new BeatState { IsBeat = i % 44 == 0, BeatCount = i / 44 + 1, Phase = (i % 44) / 44f } },
        });
        var slow = ConsumerSim.Observe(ConsumerProfile.Show30, run);
        var f = slow.Flags.First(x => x.Flag == "Beat.IsBeat");
        f.Produced.Should().BeGreaterThan(100);
        f.SeenPct.Should().BeInRange(0.2, 0.45, "a 30 Hz poller lands on a 10.7 ms flag about a third of the time");
        slow.BeatCountDeltaSeenPct.Should().BeGreaterThan(0.95, "differencing the cumulative counter loses nothing");

        var fast = ConsumerSim.Observe(new ConsumerProfile("200 Hz", 200), run);
        fast.Flags.First(x => x.Flag == "Beat.IsBeat").SeenPct.Should().BeGreaterThan(0.99);
        fast.Flags.First(x => x.Flag == "Beat.IsBeat").DuplicateObservations.Should().BeGreaterThan(0, "a faster poller sees the same flag more than once");
    }

    [Fact]
    public void Evaluate_ScoresAPerfectFakeDetectorPerfectly()
    {
        // Build snapshots straight from ground truth (a perfect, zero-latency "detector") and check the scorer says so.
        var s = Scenarios.FourOnFloor(120, full: false, seconds: 20);
        var kicks = new HashSet<int>(s.Truth.Events.Select(e => (int)(e.Sample / 512)));
        var beats = new HashSet<int>(s.Truth.Beats.Select(b => (int)(b / 512)));
        int frames = s.Samples.Length / 512;
        var run = FakeRun(frames, i => new AudioSnapshot
        {
            Energy = new EnergyState { Percussion = new PercussionState { IsKick = kicks.Contains(i) } },
            Rhythm = new RhythmState
            {
                Beat = new BeatState { IsBeat = beats.Contains(i) },
                Bpm = new BpmState { Bpm = 120, IsActive = true, Confidence = 1 },
                Tempo = i > 100 ? TempoState.Locked : TempoState.Locking,
                Reliability = RhythmReliability.Stable,
            },
        });
        var m = Metrics.Evaluate(s, run);
        m.Kinds[0].Recall.Should().BeGreaterThan(0.97);
        m.Kinds[0].Precision.Should().Be(1);
        m.Kinds[1].Detected.Should().Be(0);
        m.Bpm.ExactPct.Should().Be(1);
        m.Bpm.FirstSustainedExactS.Should().BeLessThan(3);
        m.Beat.Evaluated.Should().BeTrue();
        Math.Abs(m.Beat.BiasMs).Should().BeLessThan(11, "within one hop of quantisation");
        m.Beat.ResidualMadMs.Should().BeLessThan(6);
        m.Beat.AlignedPct.Should().BeGreaterThan(99);
        Math.Abs(m.Beat.DriftMsPerMin).Should().BeLessThan(30);
    }

    [Fact]
    public void Evaluate_ClassifiesHalfAndDoubleTempo()
    {
        var s = Scenarios.FourOnFloor(100, full: false, seconds: 25);
        int frames = s.Samples.Length / 512;
        BpmScore Run(double published) => Metrics.Evaluate(s, FakeRun(frames, i => new AudioSnapshot
        {
            Rhythm = new RhythmState { Bpm = new BpmState { Bpm = (float)published, IsActive = true }, Tempo = TempoState.Locked },
        })).Bpm;
        Run(100).ExactPct.Should().Be(1);
        Run(50).HalfPct.Should().Be(1);
        Run(200).DoublePct.Should().Be(1);
        Run(133).OtherPct.Should().Be(1);
        Run(0).InactivePct.Should().Be(1);
    }
}
