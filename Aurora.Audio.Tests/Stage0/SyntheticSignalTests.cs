using System.Reflection;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage0;

/// <summary>The synthetic reference signals and their ground truth: deterministic, sample-accurate, detector-independent.</summary>
public class SyntheticSignalTests
{
    private static long Hash(float[] s)
    {
        unchecked
        {
            long h = 1469598103934665603L;
            foreach (var x in s) h = (h ^ BitConverter.SingleToInt32Bits(x)) * 1099511628211L;
            return h;
        }
    }

    [Fact]
    public void Generation_IsDeterministic()
    {
        Hash(Scenarios.FourOnFloor(128, full: true, seconds: 10).Samples)
            .Should().Be(Hash(Scenarios.FourOnFloor(128, full: true, seconds: 10).Samples));
        Hash(Scenarios.Noise(3).Samples).Should().Be(Hash(Scenarios.Noise(3).Samples));
        Hash(Scenarios.DjTransition(126, 132).Samples).Should().Be(Hash(Scenarios.DjTransition(126, 132).Samples));
    }

    [Fact]
    public void Prng_ProducesTheSameSequenceForTheSameSeed()
    {
        var a = new Prng(42); var b = new Prng(42);
        for (int i = 0; i < 100; i++) a.NextU64().Should().Be(b.NextU64());
        new Prng(43).NextU64().Should().NotBe(new Prng(42).NextU64());
    }

    [Theory]
    [InlineData(100)] [InlineData(128)] [InlineData(174)]
    public void SteadyGrid_HasExactlyTheStatedBeatSpacing(double bpm)
    {
        var t = Scenarios.FourOnFloor(bpm, full: false, seconds: 20).Truth;
        double period = 60.0 * t.SampleRate / bpm;
        for (int i = 1; i < t.Beats.Count; i++)
            (t.Beats[i] - t.Beats[i - 1]).Should().BeCloseTo((long)Math.Round(period), 1, $"beat {i}");
        t.Beats.Zip(t.BeatBpm).Should().OnlyContain(p => Math.Abs(p.Second - bpm) < 1e-6);
    }

    [Fact]
    public void KickOnly_HasOneKickPerBeat_AndNothingElse()
    {
        var t = Scenarios.FourOnFloor(128, full: false, seconds: 20).Truth;
        t.Events.Count(e => e.Kind == DrumKind.Kick).Should().Be(t.Beats.Count);
        t.Events.Should().OnlyContain(e => e.Kind == DrumKind.Kick);
        t.Events.Select(e => e.Sample).Should().BeEquivalentTo(t.Beats, o => o.WithStrictOrdering());
    }

    [Fact]
    public void FullPattern_HasTheExpectedHitCounts()
    {
        var t = Scenarios.FourOnFloor(120, full: true, seconds: 20).Truth;
        int bars = t.Beats.Count / 4;
        t.Events.Count(e => e.Kind == DrumKind.Kick).Should().Be(bars * 4);
        t.Events.Count(e => e.Kind == DrumKind.Snare).Should().Be(bars * 2);
        t.Events.Count(e => e.Kind == DrumKind.Hat).Should().Be(bars * 4);
        t.Downbeats.Count.Should().Be(bars);
    }

    [Fact]
    public void Ramp_ShortensBeatSpacingMonotonically_ThroughTheStatedTempos()
    {
        var t = Scenarios.Ramp(120, 140).Truth;
        t.BpmAt(0).Should().BeApproximately(120, 0.5);
        t.BpmAt(t.TotalSamples - 1).Should().BeApproximately(140, 0.5);
        for (int i = 1; i < t.BeatBpm.Count; i++) t.BeatBpm[i].Should().BeGreaterThanOrEqualTo(t.BeatBpm[i - 1] - 1e-9);
        var spacing = t.Beats.Zip(t.Beats.Skip(1), (a, b) => b - a).ToList();
        spacing.First().Should().BeGreaterThan(spacing.Last());
    }

    [Fact]
    public void Step_RecordsTheAbruptChange_AndTheGridFollowsIt()
    {
        var t = Scenarios.Step(120, 150).Truth;
        t.TempoSteps.Should().ContainSingle();
        var step = t.TempoSteps[0];
        step.FromBpm.Should().Be(120); step.ToBpm.Should().Be(150);
        t.BpmAt(step.Sample - t.SampleRate).Should().BeApproximately(120, 0.01);
        t.BpmAt(step.Sample + t.SampleRate).Should().BeApproximately(150, 0.01);
        var after = t.Beats.Where(b => b > step.Sample).Take(5).ToList();
        (after[1] - after[0]).Should().BeCloseTo((long)(60.0 * t.SampleRate / 150), 1);
    }

    [Fact]
    public void Breakdown_RecordsTheKicklessSpan_AndPlacesNoDrumsInIt()
    {
        var t = Scenarios.Breakdown(hatsContinue: false).Truth;
        t.KicklessSpans.Should().ContainSingle();
        var span = t.KicklessSpans[0];
        t.Events.Where(e => e.Sample >= span.Start && e.Sample < span.End).Should().BeEmpty();
        t.Beats.Count(b => span.Contains(b)).Should().BeGreaterThan(20, "the grid continues through a breakdown");
    }

    [Fact]
    public void DjTransition_HasBothDecksAudible_AndSwitchesTheReferenceGridAtTheMidpoint()
    {
        var t = Scenarios.DjTransition(126, 132).Truth;
        t.Transitions.Should().ContainSingle();
        t.TempoSteps.Should().ContainSingle();
        t.BpmAt(0).Should().BeApproximately(126, 0.01);
        t.BpmAt(t.TotalSamples - 1).Should().BeApproximately(132, 0.01);
        int inTransition = t.Events.Count(e => t.Transitions[0].Contains(e.Sample));
        inTransition.Should().BeGreaterThan(40, "both decks play during the cross-fade");
    }

    [Fact]
    public void Silence_NoiseAndPad_AreMarkedAsHavingNoRhythm()
    {
        var silence = Scenarios.DigitalSilence();
        silence.Samples.Should().OnlyContain(x => x == 0f);
        silence.Truth.NoRhythm.Should().BeTrue();
        silence.Truth.Events.Should().BeEmpty();
        Scenarios.Noise().Truth.Beats.Should().BeEmpty();
        Scenarios.PadOnly().Truth.NoRhythm.Should().BeTrue();
    }

    [Fact]
    public void LowVolume_IsTheSamePatternMuchQuieter()
    {
        var loud = Scenarios.FourOnFloor(128, full: true);
        var quiet = Scenarios.LowVolume();
        double Rms(float[] s) => Math.Sqrt(s.Average(x => (double)x * x));
        (Rms(loud.Samples) / Rms(quiet.Samples)).Should().BeGreaterThan(30);
        quiet.Truth.Events.Count.Should().Be(loud.Truth.Events.Count);
    }

    [Fact]
    public void Signals_AreGeneratedAtAnyRequestedSampleRate()
    {
        var s = Scenarios.FourOnFloor(128, full: true, seconds: 8, fs: 44100);
        s.SampleRate.Should().Be(44100);
        s.Samples.Length.Should().BeCloseTo((int)(s.Truth.TotalSamples), 1);
        s.Truth.Beats[1].Should().BeCloseTo((long)Math.Round(44100 * 60.0 / 128), 1);
    }

    [Fact]
    public void Generators_DoNotDependOnTheAudioAlgorithmsUnderTest()
    {
        // Every type in the Signals namespace must be free of any reference to Aurora.Audio's own types.
        var offending = new List<string>();
        foreach (var type in typeof(Scenarios).Assembly.GetTypes().Where(t => t.Namespace == "Aurora.Audio.Bench.Signals"))
        {
            var used = new List<Type>();
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            used.AddRange(type.GetFields(all).Select(f => f.FieldType));
            used.AddRange(type.GetProperties(all).Select(p => p.PropertyType));
            foreach (var m in type.GetMethods(all)) { used.Add(m.ReturnType); used.AddRange(m.GetParameters().Select(p => p.ParameterType)); }
            offending.AddRange(used.Where(u => u.Namespace is { } ns && (ns == "Aurora.Audio" || ns.StartsWith("Aurora.Audio.Processing"))).Select(u => $"{type.Name} → {u.Name}"));
        }
        offending.Should().BeEmpty();
    }
}
