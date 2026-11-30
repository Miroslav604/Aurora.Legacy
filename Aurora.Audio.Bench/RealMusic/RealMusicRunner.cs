using System.Text;
using System.Text.Json;
using NAudio.Wave;
using Aurora.Audio.Bench.Measure;
using Aurora.Audio.Bench.Replay;
using Aurora.Audio.Bench.Signals;
using static Aurora.Audio.Bench.Measure.Stats;

namespace Aurora.Audio.Bench.RealMusic;

/// <summary>
/// Benchmarks locally supplied music against human annotations. Audio lives in an ignored directory and is never
/// committed; ground truth comes only from annotation files (see README.md) — never from the detectors under test.
/// </summary>
public static class RealMusicRunner
{
    private sealed class Annotation
    {
        public double? Bpm { get; set; }
        public double FirstBeatSeconds { get; set; }
        public List<double>? Beats { get; set; }
        public List<TempoChange>? TempoChanges { get; set; }
        public string? Notes { get; set; }
    }
    private sealed class TempoChange { public double AtSeconds { get; set; } public double Bpm { get; set; } }

    public static string DefaultRoot()
    {
        // Run from the repo or from bin/: walk up to find the project's RealMusic directory.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "Aurora.Audio.Bench", "RealMusic");
            if (Directory.Exists(candidate)) return candidate;
            candidate = Path.Combine(dir.FullName, "RealMusic");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(dir.FullName, "Aurora.Audio.Bench.csproj"))) return candidate;
            dir = dir.Parent;
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "RealMusic");
    }

    public static string Run(string root)
    {
        var sb = new StringBuilder();
        string audioDir = Path.Combine(root, "audio"), annDir = Path.Combine(root, "annotations");
        sb.AppendLine($"## Real-music benchmark ({DateTime.Now:yyyy-MM-dd HH:mm})\n");
        if (!Directory.Exists(audioDir) || !Directory.EnumerateFiles(audioDir, "*.wav").Any())
        {
            sb.AppendLine($"No WAV files found in `{audioDir}`. See `RealMusic/README.md` for how to add and annotate a track.");
            return sb.ToString();
        }

        foreach (var wav in Directory.EnumerateFiles(audioDir, "*.wav").OrderBy(f => f))
        {
            string name = Path.GetFileNameWithoutExtension(wav);
            sb.AppendLine($"### {name}\n");
            var (samples, fs) = ReadMono(wav);
            double seconds = samples.Length / (double)fs;
            var truth = LoadTruth(annDir, name, fs, samples.Length, out string problem);
            if (truth == null) { sb.AppendLine($"Skipped: {problem}\n"); continue; }
            sb.AppendLine($"{seconds:0.0} s at {fs} Hz; reference beats {truth.Beats.Count}; annotated kicks/snares/hats {truth.Events.Count(e => e.Kind == DrumKind.Kick)}/{truth.Events.Count(e => e.Kind == DrumKind.Snare)}/{truth.Events.Count(e => e.Kind == DrumKind.Hat)}.\n");

            var rows = new List<string[]>();
            foreach (var plan in new[] { PacketPlan.Ideal, PacketPlan.Wasapi10ms })
            {
                var run = ReplayRunner.Run(name, samples, fs, plan);
                var m = Metrics.Evaluate(name, "real", truth, run);
                rows.Add(new[] { plan.Name, S(m.Bpm.FirstSustainedExactS), S(m.Bpm.FirstTempoLockedS), Pct(m.Bpm.ExactPct), Pct(m.Bpm.HalfPct), Pct(m.Bpm.DoublePct), Pct(m.Bpm.OtherPct), Pct(m.Bpm.InactivePct),
                    m.Beat.Evaluated ? $"{S(m.Beat.BiasMs)} / {S(m.Beat.ResidualMadMs)} / {S(m.Beat.AlignedPct, "0")}% / {S(m.Beat.DriftMsPerMin)}" : m.Beat.Note, S(m.Perf.RealtimeFactor, "0") + "×" });
                if (plan == PacketPlan.Ideal)
                    foreach (var k in m.Kinds.Where(k => k.Truth > 0))
                        sb.AppendLine($"- {k.Kind}: precision {Pct(k.Precision)}, recall {Pct(k.Recall)} (TP {k.TruePositives}, FP {k.FalsePositives}, FN {k.FalseNegatives}); delay median {S(k.TotalDelayMedianMs)} ms");
            }
            sb.AppendLine();
            sb.AppendLine(BenchReport.Table(new[] { "Capture", "First exact BPM (s)", "First Locked (s)", "Exact", "Half", "Double", "Other", "Inactive", "Beat bias / MAD ms / aligned / drift ms·min⁻¹", "Speed" }, rows));
        }
        return sb.ToString();
    }

    private static (float[] Samples, int SampleRate) ReadMono(string path)
    {
        using var reader = new WaveFileReader(path);
        var sp = reader.ToSampleProvider();
        int ch = reader.WaveFormat.Channels;
        var all = new List<float>((int)(reader.Length / (reader.WaveFormat.BitsPerSample / 8)));
        var buf = new float[4096 * ch];
        int n;
        while ((n = sp.Read(buf, 0, buf.Length)) > 0)
            for (int i = 0; i + ch <= n; i += ch)
            {
                float sum = 0; for (int c = 0; c < ch; c++) sum += buf[i + c];
                all.Add(sum / ch);
            }
        return (all.ToArray(), reader.WaveFormat.SampleRate);
    }

    private static List<double> ReadTimes(string path)
    {
        var list = new List<double>();
        foreach (var line in File.ReadLines(path))
        {
            var first = line.Split('\t', ' ', ',')[0].Trim();
            if (double.TryParse(first, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)) list.Add(t);
        }
        list.Sort();
        return list;
    }

    private static GroundTruth? LoadTruth(string annDir, string name, int fs, int totalSamples, out string problem)
    {
        problem = "";
        var truth = new GroundTruth { SampleRate = fs, TotalSamples = totalSamples };
        double seconds = totalSamples / (double)fs;

        List<double>? beats = null;
        string beatsTxt = Path.Combine(annDir, name + ".beats.txt"), json = Path.Combine(annDir, name + ".json");
        if (File.Exists(beatsTxt)) beats = ReadTimes(beatsTxt);
        else if (File.Exists(json))
        {
            var a = JsonSerializer.Deserialize<Annotation>(File.ReadAllText(json), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (a?.Beats is { Count: > 1 }) beats = a.Beats.OrderBy(x => x).ToList();
            else if (a?.Bpm is { } bpm && bpm > 0)
            {
                beats = new List<double>();
                var changes = (a.TempoChanges ?? new()).OrderBy(c => c.AtSeconds).ToList();
                double t = a.FirstBeatSeconds, cur = bpm; int ci = 0;
                while (t < seconds)
                {
                    beats.Add(t);
                    while (ci < changes.Count && changes[ci].AtSeconds <= t) cur = changes[ci++].Bpm;
                    t += 60.0 / cur;
                }
            }
        }
        if (beats == null || beats.Count < 4) { problem = $"needs annotations/{name}.beats.txt (beat times, seconds) or annotations/{name}.json with \"bpm\" and \"firstBeatSeconds\""; return null; }

        for (int i = 0; i < beats.Count; i++)
        {
            truth.Beats.Add((long)Math.Round(beats[i] * fs));
            double period = i + 1 < beats.Count ? beats[i + 1] - beats[i] : (i > 0 ? beats[i] - beats[i - 1] : 0.5);
            truth.BeatBpm.Add(60.0 / period);
        }
        string downbeats = Path.Combine(annDir, name + ".downbeats.txt");
        if (File.Exists(downbeats)) foreach (var t in ReadTimes(downbeats)) truth.Downbeats.Add((long)Math.Round(t * fs));

        foreach (var (kind, suffix) in new[] { (DrumKind.Kick, "kick"), (DrumKind.Snare, "snare"), (DrumKind.Hat, "hat") })
        {
            string p = Path.Combine(annDir, $"{name}.{suffix}.txt");
            if (File.Exists(p)) foreach (var t in ReadTimes(p)) truth.Events.Add(new TruthEvent(kind, (long)Math.Round(t * fs), 1f));
        }
        truth.Events.Sort((a, b) => a.Sample.CompareTo(b.Sample));
        return truth;
    }
}
