using NAudio.Wave;
using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.RealMusic;
using Aurora.Audio.Bench.Signals;

namespace Aurora.Audio.Tests.Stage0;

/// <summary>The benchmark runner and the real-music path work end to end on this machine.</summary>
public class ToolingSmokeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "aurora-realmusic-" + Guid.NewGuid().ToString("N"));

    public ToolingSmokeTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "audio"));
        Directory.CreateDirectory(Path.Combine(_root, "annotations"));
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { /* best effort */ } }

    private void WriteWav(string name, Scenario s, int channels = 2)
    {
        using var w = new WaveFileWriter(Path.Combine(_root, "audio", name + ".wav"), new WaveFormat(s.SampleRate, 16, channels));
        var buf = new short[s.Samples.Length * channels];
        for (int i = 0; i < s.Samples.Length; i++)
            for (int c = 0; c < channels; c++) buf[i * channels + c] = (short)Math.Clamp((int)Math.Round(s.Samples[i] * 32767f), -32768, 32767);
        w.WriteSamples(buf, 0, buf.Length);
    }

    [Fact]
    public void BenchReport_QuickSuite_ProducesEverySection()
    {
        var report = BenchReport.Generate(Scenarios.Quick(), quick: true);
        foreach (var heading in new[] { "Scenario catalogue", "Percussion detection", "Tempo (published", "Tempo changes: time to re-acquire", "Beat timing", "Published BPM versus the beat grid", "Throughput" })
            report.Should().Contain(heading);
        report.Should().Contain("kick-128").And.Contain("silence-digital");
    }

    [Fact]
    public void ContractSection_ReportsBothStrategies()
    {
        var s = BenchReport.ContractSection(new[] { Scenarios.FourOnFloor(128, full: true, seconds: 20) });
        s.Should().Contain("time window").And.Contain("beat-number cursor").And.Contain("holds");
        s.Should().NotContain("VIOLATED");
    }

    [Fact]
    public void RealMusic_WithNoAudio_SaysHowToAddSome()
    {
        var empty = Path.Combine(_root, "empty"); Directory.CreateDirectory(empty);
        RealMusicRunner.Run(empty).Should().Contain("README");
    }

    [Fact]
    public void RealMusic_WithoutAnnotations_IsSkippedWithAnExplanation_NotInventedFromTheDetectors()
    {
        WriteWav("unannotated", Scenarios.FourOnFloor(128, full: false, seconds: 10));
        var report = RealMusicRunner.Run(_root);
        report.Should().Contain("unannotated").And.Contain("Skipped").And.Contain("beats.txt");
    }

    [Fact]
    public void RealMusic_WithAConstantTempoAnnotation_IsBenchmarkedAgainstThatAnnotation()
    {
        var s = Scenarios.FourOnFloor(128, full: false, seconds: 25);
        WriteWav("synthetic-track", s, channels: 2);
        File.WriteAllText(Path.Combine(_root, "annotations", "synthetic-track.json"), """{ "bpm": 128.0, "firstBeatSeconds": 0.0, "notes": "annotation written by hand from the generator's score" }""");
        File.WriteAllText(Path.Combine(_root, "annotations", "synthetic-track.kick.txt"),
            string.Join("\n", s.Truth.Events.Select(e => (e.Sample / (double)s.SampleRate).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))));

        var report = RealMusicRunner.Run(_root);
        report.Should().Contain("### synthetic-track");
        report.Should().Contain("kick: precision");
        report.Should().Contain("ideal-512").And.Contain("event-10ms");
        report.Should().NotContain("Skipped");
    }

    [Fact]
    public void RealMusic_ExplicitBeatTimes_TakePrecedence_AndAudacityLabelFormatIsAccepted()
    {
        var s = Scenarios.FourOnFloor(120, full: false, seconds: 20);
        WriteWav("labels", s, channels: 1);
        var lines = s.Truth.Beats.Select(b => $"{(b / (double)s.SampleRate).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture)}\t{(b / (double)s.SampleRate + 0.01).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture)}\tbeat");
        File.WriteAllLines(Path.Combine(_root, "annotations", "labels.beats.txt"), lines);
        File.WriteAllText(Path.Combine(_root, "annotations", "labels.json"), """{ "bpm": 999, "firstBeatSeconds": 0 }""");
        var report = RealMusicRunner.Run(_root);
        report.Should().Contain("reference beats " + s.Truth.Beats.Count);
    }
}
