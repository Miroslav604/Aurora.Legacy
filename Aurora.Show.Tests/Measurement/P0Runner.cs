using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Aurora.Show.Tests.Measurement;

/// <summary>
/// The P0 experiment. Off by default: set <c>AURORA_P0=1</c> and run
/// <c>dotnet test Aurora.Show.Tests --filter FullyQualifiedName~P0Runner</c>. Writes raw output to <c>artifacts/p0/</c> at the repository root
/// (git-ignored, like <c>Specs.Reference/Screenshots/</c>); nothing under a source directory is written. A normal test run does nothing here.
/// </summary>
public sealed class P0Runner
{
    private static readonly AudioCondition[] AllAudio =
        [AudioCondition.None, AudioCondition.Silent, AudioCondition.Steady120, AudioCondition.LockLostRegained, AudioCondition.VariableEnergy];

    private static readonly int[] Seeds = [1, 2, 3];

    [Fact]
    public void RunMeasurement()
    {
        if (Environment.GetEnvironmentVariable("AURORA_P0") != "1") return;

        string outDir = OutputDirectory();
        Directory.CreateDirectory(outDir);
        var log = new StringBuilder();
        void Say(string s) { Console.WriteLine(s); log.AppendLine(s); }
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // ── 1. Determinism and cost ─────────────────────────────────────────────
        var d1 = Recorder.Run(Scenarios.ImmersiveGlow, AudioCondition.Steady120, 1);
        var d2 = Recorder.Run(Scenarios.ImmersiveGlow, AudioCondition.Steady120, 1);
        var d3 = Recorder.Run(Scenarios.ImmersiveGlow, AudioCondition.Steady120, 2);
        Say($"determinism: seed1 run1 {d1.Hash:x16}  run2 {d2.Hash:x16}  identical={d1.Hash == d2.Hash};  seed2 {d3.Hash:x16}  differs={d1.Hash != d3.Hash}");
        Say($"one 960 s run ≈ {sw.Elapsed.TotalSeconds / 3:0.0} s wall time (3 runs, includes analysis-free recording)");

        // ── 2. Screening the fixed-profile control candidates ───────────────────
        var screening = new List<(ControlConfig Config, RunSummary None, RunSummary Steady)>();
        foreach (var c in Scenarios.Candidates)
        {
            var sc = c.ToScenario("control " + c.Id, "Control", c.ToString());
            screening.Add((c,
                Analysis.Summarise(Recorder.Run(sc, AudioCondition.None, 1)),
                Analysis.Summarise(Recorder.Run(sc, AudioCondition.Steady120, 1))));
        }
        var chosen = ChooseControl(screening, out var screeningMd);
        File.WriteAllText(Path.Combine(outDir, "screening.md"), screeningMd);
        Say($"chosen control: {chosen.Id} — {chosen}");

        // ── 3. The full matrix ──────────────────────────────────────────────────
        var scenarios = new List<Scenario>
        {
            Scenarios.ImmersiveGlow,
            chosen.ToScenario("Fixed-profile WL/WR control", "Control", "Optimised fixed-profile control; " + chosen, id: "B"),
            (chosen with { Id = "control-music", Motion = ControlMotion.MusicBreath, Depth = 0.20f }).ToScenario("Control + music breath", "Control", "Chosen control with the music-reactive breath instead of the incommensurate breath", id: "B2"),
            Scenarios.LivingGradient, Scenarios.CurtainSerenity, Scenarios.MusicalUndercurrent, Scenarios.PathWave, Scenarios.PathConverge, Scenarios.PathRhythmic,
        };
        var all = new List<RunSummary>();
        RunRecord? timelineSource = null;
        foreach (var sc in scenarios)
        foreach (var audio in AllAudio)
        foreach (var seed in Seeds)
        {
            var rec = Recorder.Run(sc, audio, seed);
            if (sc.Id == "B" && audio == AudioCondition.Steady120 && seed == 1) timelineSource = rec;
            all.Add(Analysis.Summarise(rec));
        }
        Say($"matrix: {all.Count} runs in {sw.Elapsed.TotalSeconds:0} s");

        File.WriteAllText(Path.Combine(outDir, "runs.json"), JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
        File.WriteAllText(Path.Combine(outDir, "matrix.md"), MatrixMarkdown(scenarios, all));
        File.WriteAllText(Path.Combine(outDir, "audio.md"), AudioMarkdown(scenarios, all));
        foreach (var sc in new[] { scenarios[0], scenarios[1] })
        {
            var rec = Recorder.Run(sc, AudioCondition.Steady120, 1);
            File.WriteAllText(Path.Combine(outDir, $"timeline-{sc.Id}.csv"), TimelineCsv(rec));
            File.WriteAllText(Path.Combine(outDir, $"timeline-{sc.Id}.txt"), TimelineText(rec));
        }
        _ = timelineSource;
        File.WriteAllText(Path.Combine(outDir, "log.txt"), log.ToString());
        Say($"written to {outDir}");
    }

    // ── Control selection ───────────────────────────────────────────────────────────

    /// <summary>
    /// Picks the control by a stated rule, not by maximum score: among candidates that keep the lounge identity and continuity
    /// (no snaps, calm one-second change, modest ripple, saturation/chroma inside the band, no forbidden fixture, no Effects), take the
    /// one with the most 20 s coverage (mean of the two screened audio conditions); candidates within 2 points of the best are separated by
    /// the lower one-second change (calmer).
    /// </summary>
    internal static ControlConfig ChooseControl(List<(ControlConfig Config, RunSummary None, RunSummary Steady)> rows, out string markdown)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| id | configuration | 20 s coverage % (none / steady) | watcher % | 1 s score p95 | ripple 10 s | chroma | role sep mean±std ° (range) | snaps | gate |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        var scored = new List<(ControlConfig C, double Cov, double Calm, bool Pass)>();
        foreach (var (c, a, b) in rows)
        {
            double cov = (a.M["window.pctAbove1"] + b.M["window.pctAbove1"]) / 2;
            double watch = (a.M["window.watcher.pctAbove1"] + b.M["window.watcher.pctAbove1"]) / 2;
            double calm = Math.Max(a.M["continuity.oneSecScore.p95"], b.M["continuity.oneSecScore.p95"]);
            double ripple = Math.Max(a.M["motion.ripple10s.mean"], b.M["motion.ripple10s.mean"]);
            double chroma = (a.M["color.chroma.mean"] + b.M["color.chroma.mean"]) / 2;
            double snaps = a.M["continuity.snapTicks"] + b.M["continuity.snapTicks"];
            bool pass = snaps == 0 && calm <= 0.5 && ripple <= 0.35
                        && a.M["compliance.forbiddenActiveTicks"] + b.M["compliance.forbiddenActiveTicks"] == 0
                        && a.M["compliance.effectTicks"] + b.M["compliance.effectTicks"] == 0
                        && a.M["compliance.maxDimmer"] <= ControlConfig.Cap + 1e-4 && b.M["compliance.maxDimmer"] <= ControlConfig.Cap + 1e-4
                        && chroma is >= 0.04 and <= 0.18;
            scored.Add((c, cov, calm, pass));
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {c.Id} | {c} | {a.M["window.pctAbove1"]:0} / {b.M["window.pctAbove1"]:0} | {watch:0} | {calm:0.00} | {ripple:0.00} | {chroma:0.000} | {b.M["color.roleSeparationDeg.mean"]:0}±{b.M["color.roleSeparationDeg.std"]:0} ({b.M["color.roleSeparationDeg.min"]:0}–{b.M["color.roleSeparationDeg.max"]:0}) | {snaps:0} | {(pass ? "pass" : "fail")} |"));
        }

        var passing = scored.Where(x => x.Pass).ToList();
        var pool = passing.Count > 0 ? passing : scored;
        double best = pool.Max(x => x.Cov);
        var pick = pool.Where(x => x.Cov >= best - 2.0).OrderBy(x => x.Calm).First();
        sb.AppendLine();
        sb.AppendLine($"Selection rule: gate = no snaps, 1 s score p95 ≤ 0.5, 10 s ripple ≤ 0.35, chroma 0.04–0.18, no forbidden fixture, no Effects, dimmer ≤ {ControlConfig.Cap}; then maximum 20 s coverage; candidates within 2 points of the best are separated by the lower 1 s score. **Chosen: `{pick.C.Id}`** ({pick.Cov:0}% coverage).");
        markdown = sb.ToString();
        return pick.C;
    }

    // ── Report tables ───────────────────────────────────────────────────────────────

    private static double Mean(IEnumerable<RunSummary> runs, string key) => runs.Average(r => r.M.GetValueOrDefault(key));

    private static string MatrixMarkdown(List<Scenario> scenarios, List<RunSummary> all)
    {
        var sb = new StringBuilder();
        foreach (var audio in new[] { AudioCondition.Steady120, AudioCondition.None })
        {
            sb.AppendLine($"### Audio: {audio} (mean of {Seeds.Length} seeds)").AppendLine();
            var cols = new (string Title, string Key, string Format)[]
            {
                ("hue °/min", "color.huePerMin", "0"), ("chroma std", "color.chroma.std", "0.000"), ("role sep °", "color.roleSeparationDeg.mean", "0"),
                ("L* /s", "bright.lstarPerSec", "0.00"), ("peak-valley", "bright.peakValleyRel", "0.00"), ("max/min Y", "bright.totalY.maxOverMin", "0.0"), ("L* range p5–p95", "bright.lstarRange", "0.0"), ("room est. max", "bright.estimate.max", "0.000"),
                ("active units", "spatial.activeUnitsMean", "0.0"), ("emphasis /min", "spatial.emphasisChangesPerMin", "0.0"),
                ("ripple 10 s", "motion.ripple10s.mean", "0.00"), ("period s", "motion.dominantPeriodSec", "0"), ("1 s p95", "continuity.oneSecScore.p95", "0.00"), ("chroma", "color.chroma.mean", "0.000"), ("role sep std", "color.roleSeparationDeg.std", "0"),
                ("colour cadence s", "transition.color.cadenceSec", "0"), ("stage cadence s", "transition.stage.cadenceSec", "0"),
                ("moving %", "transition.movingFraction", "pct"), ("longest still s", "transition.longestStillSec", "0"),
                ("20 s ≥1 %", "window.pctAbove1", "0"), ("≥0.5 %", "window.pctAbove0.5", "0"), ("≥2 %", "window.pctAbove2", "0"), ("by colour %", "window.colour.pctAbove1", "0"), ("by light %", "window.lightness.pctAbove1", "0"), ("by space %", "window.spatial.pctAbove1", "0"), ("by ripple %", "window.motion.pctAbove1", "0"), ("watcher ≥1 %", "window.watcher.pctAbove1", "0"),
                ("longest low s", "window.longestLowSec", "0"), ("score p50", "window.score.p50", "0.00"), ("score p10", "window.score.p10", "0.00"),
                ("distinct @15", "variety.distinct@15min", "0"), ("revisit %", "variety.revisitFraction", "pct"),
                ("snaps", "continuity.snapTicks", "0"), ("max tick ΔL*", "continuity.maxTickDL", "0.00"),
                ("forbidden", "compliance.forbiddenActiveTicks", "0"), ("effects", "compliance.effectTicks", "0"), ("max dimmer", "compliance.maxDimmer", "0.00"),
            };
            sb.AppendLine("| scenario | " + string.Join(" | ", cols.Select(c => c.Title)) + " |");
            sb.AppendLine("|---|" + string.Concat(cols.Select(_ => "---|")));
            foreach (var sc in scenarios)
            {
                var runs = all.Where(r => r.Scenario == sc.Id && r.Audio == audio.ToString()).ToList();
                sb.Append($"| {sc.Id} {sc.Name} |");
                foreach (var (_, key, fmt) in cols)
                {
                    double v = Mean(runs, key);
                    sb.Append(' ').Append(fmt == "pct" ? (v * 100).ToString("0", CultureInfo.InvariantCulture) : v.ToString(fmt, CultureInfo.InvariantCulture)).Append(" |");
                }
                sb.AppendLine();
            }
            sb.AppendLine();
        }
        sb.AppendLine("### Seed spread of the headline measure (20 s coverage %, per audio condition)").AppendLine();
        sb.AppendLine("| scenario | " + string.Join(" | ", AllAudio) + " |").AppendLine("|---|" + string.Concat(AllAudio.Select(_ => "---|")));
        foreach (var sc in scenarios)
        {
            sb.Append($"| {sc.Id} |");
            foreach (var a in AllAudio)
            {
                var v = all.Where(r => r.Scenario == sc.Id && r.Audio == a.ToString()).Select(r => r.M["window.pctAbove1"]).ToList();
                sb.Append(string.Create(CultureInfo.InvariantCulture, $" {v.Average():0} ({v.Min():0}–{v.Max():0}) |"));
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static string AudioMarkdown(List<Scenario> scenarios, List<RunSummary> all)
    {
        var sb = new StringBuilder("| scenario | metric | " + string.Join(" | ", AllAudio) + " |\n|---|---|" + string.Concat(AllAudio.Select(_ => "---|")) + "\n");
        foreach (var sc in scenarios)
        foreach (var (title, key) in new[] { ("20 s ≥1 %", "window.pctAbove1"), ("hue °/min", "color.huePerMin"), ("ripple 10 s", "motion.ripple10s.mean"), ("L* /s", "bright.lstarPerSec"), ("longest low s", "window.longestLowSec") })
        {
            sb.Append($"| {sc.Id} | {title} |");
            foreach (var a in AllAudio) sb.Append(' ').Append(Mean(all.Where(r => r.Scenario == sc.Id && r.Audio == a.ToString()), key).ToString("0.00", CultureInfo.InvariantCulture)).Append(" |");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static string TimelineCsv(RunRecord r)
    {
        var total = Analysis.Totals(r);
        int start = (int)Math.Ceiling(r.WarmupSeconds / r.SampleInterval), w = (int)Math.Round(Thresholds.WindowSeconds / r.SampleInterval);
        var sb = new StringBuilder("t_s,totalY,colourProgress,stageProgress,glance20s\n");
        for (int s = start; s + w < r.Samples; s += (int)Math.Round(1.0 / r.SampleInterval))
        {
            var (c, l, sp) = Analysis.Components(r, s, s + w);
            float score = MathF.Max(Analysis.Normalised(c, l, sp), Analysis.Ripple(total, s, s + w) / Thresholds.MotionRipple);
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{s * r.SampleInterval:0},{total[s]:0.0000},{r.ColorProgress[s]:0.00},{r.StageProgress[s]:0.00},{score:0.00}"));
        }
        return sb.ToString();
    }

    /// <summary>A coarse human-readable timeline: one row per 20 s, hue / chroma / brightness / blend flags / glance score with a bar.</summary>
    private static string TimelineText(RunRecord r)
    {
        var total = Analysis.Totals(r);
        int start = (int)Math.Ceiling(r.WarmupSeconds / r.SampleInterval), step = (int)Math.Round(20.0 / r.SampleInterval);
        var sb = new StringBuilder($"{r.Scenario} / {r.Audio} / seed {r.Seed} — one row per 20 s after a {r.WarmupSeconds:0} s warm-up\n");
        sb.AppendLine("  t(s)  palette hue P/S   totalY  colour-blend stage-blend  glance(t→t+20s)");
        for (int s = start; s + step < r.Samples; s += step)
        {
            var (c, l, sp) = Analysis.Components(r, s, s + step);
            float score = MathF.Max(Analysis.Normalised(c, l, sp), Analysis.Ripple(total, s, s + step) / Thresholds.MotionRipple);
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{s * r.SampleInterval,6:0}  {r.PrimaryHue[s],5:0}° /{r.SecondaryHue[s],4:0}°   {total[s],6:0.000}   {(r.ColorProgress[s] > 0 ? "▓▓" : "··"),-11} {(r.StageProgress[s] > 0 ? "▓▓" : "··"),-11}  {score,4:0.00} {new string('█', (int)Math.Min(20, Math.Round(score * 8)))}"));
        }
        return sb.ToString();
    }

    internal static string OutputDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".git"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? Path.GetTempPath(), "artifacts", "p0");
    }
}
