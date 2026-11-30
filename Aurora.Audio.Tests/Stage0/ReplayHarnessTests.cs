using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;
using Aurora.Audio.Tests.Helpers;

namespace Aurora.Audio.Tests.Stage0;

/// <summary>The replay harness: it must drive the production pipeline, deterministically, with realistic capture behaviour.</summary>
public class ReplayHarnessTests
{
    [Fact]
    public void Replay_ProducesOneSnapshotPerCompleteHop()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 10);
        var r = ReplayRunner.Run(s, PacketPlan.Ideal);
        r.Frames.Count.Should().Be(s.Samples.Length / 512);
        r.Frames.Select(f => f.Snapshot.FrameId).Should().BeEquivalentTo(Enumerable.Range(0, r.Frames.Count).Select(i => (long)i), o => o.WithStrictOrdering());
    }

    [Fact]
    public void Replay_IsDeterministic()
    {
        var s = Scenarios.FourOnFloor(140, full: true, seconds: 12);
        var a = ReplayRunner.Run(s, PacketPlan.Jittery);
        var b = ReplayRunner.Run(s, PacketPlan.Jittery);
        a.Frames.Count.Should().Be(b.Frames.Count);
        for (int i = 0; i < a.Frames.Count; i++)
        {
            a.Frames[i].Snapshot.CapturedAt.Should().Be(b.Frames[i].Snapshot.CapturedAt);
            a.Frames[i].Snapshot.Rhythm.Bpm.Bpm.Should().Be(b.Frames[i].Snapshot.Rhythm.Bpm.Bpm);
            a.Frames[i].Snapshot.Rhythm.Beat.IsBeat.Should().Be(b.Frames[i].Snapshot.Rhythm.Beat.IsBeat);
            a.Frames[i].Snapshot.Energy.Overall.Should().Be(b.Frames[i].Snapshot.Energy.Overall);
        }
    }

    [Fact]
    public void Replay_ThroughTheExtractedPipeline_MatchesTheOriginalProcessingChain()
    {
        // PipelineHarness is the pre-extraction copy of AudioService.ProcessFrame kept by the existing tests. With the
        // same hops and the same relative timestamps, the extracted AudioPipeline must produce identical results.
        const int fs = 44100;
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 14, fs: fs);
        var run = ReplayRunner.Run(s, PacketPlan.Ideal);

        var legacy = new PipelineHarness();
        var legacySnaps = new List<AudioSnapshot>();
        int hops = s.Samples.Length / 512;
        for (int i = 0; i < hops; i++)
        {
            var hop = new float[512];
            Array.Copy(s.Samples, i * 512, hop, 0, 512);
            legacySnaps.Add(legacy.ProcessFrame(hop, SignalFactory.FrameTime(i)));
        }

        run.Frames.Count.Should().Be(legacySnaps.Count);
        for (int i = 0; i < legacySnaps.Count; i++)
        {
            var a = run.Frames[i].Snapshot; var b = legacySnaps[i];
            a.Rhythm.Beat.IsBeat.Should().Be(b.Rhythm.Beat.IsBeat, $"frame {i}");
            a.Rhythm.Beat.BeatCount.Should().Be(b.Rhythm.Beat.BeatCount, $"frame {i}");
            a.Rhythm.Beat.Phase.Should().BeApproximately(b.Rhythm.Beat.Phase, 1e-4f, $"frame {i}");
            a.Rhythm.Bpm.Bpm.Should().BeApproximately(b.Rhythm.Bpm.Bpm, 1e-3f, $"frame {i}");
            a.Rhythm.Reliability.Should().Be(b.Rhythm.Reliability, $"frame {i}");
            // (Tempo is not compared: the test-side copy discards it - `var (beat, bpm, reliability, _) = ...` - which shows how a copy drifts.)
            a.Energy.Overall.Should().Be(b.Energy.Overall, $"frame {i}");
            a.Energy.Transient.IsHit.Should().Be(b.Energy.Transient.IsHit, $"frame {i}");
            (a.Energy.Percussion?.IsKick).Should().Be(b.Energy.Percussion?.IsKick, $"frame {i}");
            a.Quiet.IsSilent.Should().Be(b.Quiet.IsSilent, $"frame {i}");
        }
    }

    [Fact]
    public void IdealPlan_StampsEachHopAtTheMomentItsLastSampleExists()
    {
        var s = Scenarios.FourOnFloor(128, full: false, seconds: 6);
        var r = ReplayRunner.Run(s, PacketPlan.Ideal);
        for (int i = 0; i < r.Frames.Count; i++)
        {
            r.Frames[i].ArrivalSeconds.Should().BeApproximately((i + 1) * 512.0 / s.SampleRate, 1e-9);
            r.Frames[i].SourceEndSeconds.Should().BeApproximately(r.Frames[i].ArrivalSeconds, 1e-9);
            (r.Frames[i].Snapshot.CapturedAt - ReplayResult.T0).TotalSeconds.Should().BeApproximately(r.Frames[i].ArrivalSeconds, 1e-6);
        }
    }

    [Fact]
    public void BatchedCapture_GivesEveryHopOfACallbackTheSameTimestamp()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 8);
        var r = ReplayRunner.Run(s, PacketPlan.NaudioDefault);
        var groups = r.Frames.GroupBy(f => f.Snapshot.CapturedAt).ToList();
        groups.Count.Should().BeLessThan(r.Frames.Count / 4, "several hops share one callback timestamp");
        groups.Max(g => g.Count()).Should().BeGreaterThanOrEqualTo(5);
        r.PacketCount.Should().BeLessThan(r.Frames.Count / 4);
    }

    [Fact]
    public void ArrivalTimes_NeverGoBackwards_AndNeverPrecedeTheirData()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 10);
        foreach (var plan in new[] { PacketPlan.Ideal, PacketPlan.Wasapi10ms, PacketPlan.Jittery, PacketPlan.NaudioDefault, PacketPlan.Polled100ms })
        {
            var r = ReplayRunner.Run(s, plan);
            double prev = 0;
            foreach (var f in r.Frames)
            {
                f.ArrivalSeconds.Should().BeGreaterThanOrEqualTo(prev, plan.Name);
                f.ArrivalSeconds.Should().BeGreaterThanOrEqualTo(f.SourceEndSeconds - 1e-9, plan.Name);
                prev = f.ArrivalSeconds;
            }
        }
    }

    [Fact]
    public void ChannelCountAndEncoding_AreConvertedByTheProductionPath()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 6);
        var mono = ReplayRunner.Run(s, PacketPlan.Wasapi10ms, new CaptureFormat(s.SampleRate, 1, true));
        var stereo = ReplayRunner.Run(s, PacketPlan.Wasapi10ms, new CaptureFormat(s.SampleRate, 2, true));
        var six = ReplayRunner.Run(s, PacketPlan.Wasapi10ms, new CaptureFormat(s.SampleRate, 6, true));
        var pcm16 = ReplayRunner.Run(s, PacketPlan.Wasapi10ms, new CaptureFormat(s.SampleRate, 2, false));

        for (int i = 0; i < mono.Frames.Count; i++)
        {
            float expect = mono.Frames[i].Snapshot.Energy.Overall;
            stereo.Frames[i].Snapshot.Energy.Overall.Should().BeApproximately(expect, 1e-5f);
            six.Frames[i].Snapshot.Energy.Overall.Should().BeApproximately(expect, 1e-5f);
            pcm16.Frames[i].Snapshot.Energy.Overall.Should().BeApproximately(expect, 2e-4f, "16-bit quantisation only");
        }
    }

    [Fact]
    public void SampleRates_Other_Than48k_AreSupported()
    {
        foreach (int fs in new[] { 44100, 48000, 96000 })
        {
            var s = Scenarios.FourOnFloor(128, full: false, seconds: 12, fs: fs);
            var r = ReplayRunner.Run(s, PacketPlan.Wasapi10ms, CaptureFormat.Default(fs));
            r.Frames.Count.Should().Be(s.Samples.Length / 512);
            r.Frames.Last().Snapshot.Rhythm.Bpm.Bpm.Should().BeGreaterThan(0, $"{fs} Hz");
        }
    }

    [Fact]
    public void Interruption_RemovesTheSamplesInsideIt_AndKeepsLaterSourceTimeAligned()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 30);
        var plan = PacketPlan.Wasapi10ms.WithInterruptions(new Interruption(10, 3));
        var r = ReplayRunner.Run(s, plan);

        r.Frames.Should().NotContain(f => f.ArrivalSeconds > 10.05 && f.ArrivalSeconds < 13.0, "the device delivered nothing for 3 s");
        var before = r.Frames.Last(f => f.ArrivalSeconds <= 10.05);
        var after = r.Frames.First(f => f.ArrivalSeconds > 13.0);
        (after.ArrivalSeconds - before.ArrivalSeconds).Should().BeGreaterThan(2.9);
        // after the gap the hops are source samples from after the gap, not from inside it
        after.SourceEndSeconds.Should().BeGreaterThanOrEqualTo(13.0);
        r.Frames.Count.Should().BeLessThan(s.Samples.Length / 512 - 200);
    }

    [Fact]
    public void ReplayCostIsMeasuredPerHop()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 10);
        var r = ReplayRunner.Run(s, PacketPlan.Ideal);
        r.PerHopMicros.Count.Should().BeGreaterThan(r.Frames.Count / 2);
        r.AllocatedBytes.Should().BeGreaterThan(0);
        r.RealtimeFactor.Should().BeGreaterThan(1, "the production pipeline runs faster than real time");
    }
}
