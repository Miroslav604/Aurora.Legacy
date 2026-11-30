using System.Globalization;
using System.Text;
using System.Text.Json;
using Aurora.Show.Tests.Measurement;

namespace Aurora.Show.Tests;

/// <summary>
/// S2 luminance study. The first group are always-on tests of the instruments and of the static colour facts the study rests on. The
/// last, <see cref="RunStudy"/>, is the opt-in experiment (<c>AURORA_LUM=1</c>, about 5 minutes) that writes <c>artifacts/luminance/</c>
/// (git-ignored). Nothing here changes production behaviour; every correction strategy is test-project code.
/// </summary>
public sealed class LuminanceStudyTests
{
    private static string F(double v, string fmt = "0.00") => v.ToString(fmt, CultureInfo.InvariantCulture);
    private static RgbColor Hsv(float h, float s, float v) => ColorEngine.HsvToRgb(h, s, v);

    // ── Instruments ──────────────────────────────────────────────────────

    [Fact]
    public void Models_disagree_aboutWhatBrightnessIs_whichIsWhyTheyAreReportedSeparately()
    {
        var red = Hsv(0, 1, 0.85f); var green = Hsv(120, 1, 0.85f); var blue = Hsv(240, 1, 0.85f);

        // HSV value cannot tell the three apart at all.
        LumModels.HsvValue(red).Should().BeApproximately(LumModels.HsvValue(blue), 1e-5f);
        LumModels.HsvValue(green).Should().BeApproximately(LumModels.HsvValue(blue), 1e-5f);

        // The budget's model and the P0 model both rank green > red > blue, with different spreads.
        LumModels.Commanded(green).Should().BeGreaterThan(LumModels.Commanded(red));
        LumModels.Commanded(red).Should().BeGreaterThan(LumModels.Commanded(blue));
        LumModels.LinearLight(green).Should().BeGreaterThan(LumModels.LinearLight(red));
        // Where the two models really differ is in how they treat level: halving a colour's drive costs far more light under the sRGB-decoded model.
        var dim = Hsv(120, 1, 0.3f);
        float cmd = LumModels.Commanded(green) / LumModels.Commanded(dim);
        float lin = LumModels.LinearLight(green) / LumModels.LinearLight(dim);
        lin.Should().BeGreaterThan(cmd * 2f, "decoding sRGB first turns a ~2.8x drive ratio into a ~12x light ratio");
    }

    [Theory]
    [InlineData(0f)] [InlineData(40f)] [InlineData(120f)] [InlineData(200f)] [InlineData(240f)] [InlineData(300f)]
    public void ColourScale_preservesHueAndSaturation_andNeverExceedsFullValue(float hue)
    {
        foreach (float sat in new[] { 1f, 0.68f, 0.3f })
        foreach (float lref in new[] { 0.05f, 0.2f, 0.5f })
        {
            var c = Hsv(hue, sat, 0.85f);
            var o = ColourScale.Scale(c, lref, 1f);
            LumModels.HsvValue(o).Should().BeLessThanOrEqualTo(1.0001f);
            LumModels.SatOf(o).Should().BeApproximately(LumModels.SatOf(c), 1e-3f);
            if (sat > 0.15f) Perceptual.HueDistance(LumModels.HueOf(o), LumModels.HueOf(c)).Should().BeLessThan(0.5f);
        }
    }

    [Fact]
    public void ColourScale_cannotRaiseBlueToTheLevelOfGreen_soEqualisingMeansDimmingGreen()
    {
        var blue = Hsv(240, 1, 0.85f);
        var raised = ColourScale.Scale(blue, 0.5f, 1f);
        LumModels.HsvValue(raised).Should().BeApproximately(1f, 1e-4f, "blue runs out of headroom at V = 1");
        LumModels.Commanded(raised).Should().BeLessThan(0.1f, "…and is still far below the 0.5 target");
    }

    [Fact]
    public void DimmerLevel_instant_isDownOnly_andLeavesDimColoursAlone()
    {
        var rig = RigDefinition.CreateDefaultRig();
        var wl = rig.Fixtures.First(f => f.Name == "WL");
        FixtureIntent Frame(RgbColor c) => new() { IsActive = true, Dimmer = 0.5f, Color = c };
        RigIntent Intent(RgbColor c) => new() { Fixtures = rig.Fixtures.ToDictionary(f => f.Id, f => f.Id == wl.Id ? Frame(c) : new FixtureIntent { IsActive = false }) };

        var s = new DimmerLevel("t", "t", 0.25f, 1f, DimmerLevel.Smoothing.Instant);
        s.Apply(Intent(Hsv(120, 1, 0.85f)), rig, 0.025f)[wl.Id].Dimmer.Should().BeLessThan(0.5f).And.BeGreaterThan(0f);
        s.Apply(Intent(Hsv(240, 1, 0.85f)), rig, 0.025f)[wl.Id].Dimmer.Should().Be(0.5f);
    }

    [Fact]
    public void DimmerLevel_release_neverRaisesAboveStage_andRisesOnlyAtTheReleaseRate()
    {
        var rig = RigDefinition.CreateDefaultRig();
        var wl = rig.Fixtures.First(f => f.Name == "WL");
        RigIntent Intent(RgbColor c) => new() { Fixtures = rig.Fixtures.ToDictionary(f => f.Id, f => f.Id == wl.Id ? new FixtureIntent { IsActive = true, Dimmer = 0.5f, Color = c } : new FixtureIntent { IsActive = false }) };

        var s = new DimmerLevel("t", "t", 0.25f, 1f, DimmerLevel.Smoothing.Release, 2f);
        float cut = s.Apply(Intent(Hsv(120, 1, 0.85f)), rig, 0.025f)[wl.Id].Dimmer;
        float next = s.Apply(Intent(Hsv(240, 1, 0.85f)), rig, 0.025f)[wl.Id].Dimmer;
        cut.Should().BeLessThan(0.5f);
        next.Should().BeGreaterThan(cut).And.BeLessThan(cut + 0.01f, "one 25 ms tick of a 2 s release moves it by about 1 %");
    }

    [Fact]
    public void NoCorrection_returnsTheDirectorsFrameUntouched()
    {
        var rig = RigDefinition.CreateDefaultRig();
        var intent = new RigIntent { Fixtures = rig.Fixtures.ToDictionary(f => f.Id, _ => new FixtureIntent { IsActive = true, Dimmer = 0.3f, Color = RgbColor.White }) };
        new NoCorrection().Apply(intent, rig, 0.025f).Should().BeSameAs(intent.Fixtures);
    }

    // ── Static colour facts ──────────────────────────────────────────────

    [Fact]
    public void ProceduralPalettes_areBuiltAtOneHsvValue_soCommandedLuminanceVariesWithHueByConstruction()
    {
        var ys = Enumerable.Range(0, 72).Select(i => LumModels.Commanded(Hsv(i * 5f, 1f, 0.85f))).ToArray();
        float ratio = ys.Max() / ys.Min();
        ratio.Should().BeInRange(12f, 14f, "fully saturated yellow over blue at V = 0.85 is ≈ 13×; green over blue alone is ≈ 10×");

        var pale = Enumerable.Range(0, 72).Select(i => LumModels.Commanded(Hsv(i * 5f, 0.3f, 0.85f))).ToArray();
        (pale.Max() / pale.Min()).Should().BeLessThan(2f, "desaturating pulls every hue toward the same grey");
    }

    [Fact]
    public void StudyIsDeterministic_forAGivenSeed()
    {
        // A quarter-length look is enough to prove the same inputs give the same numbers; the full-length determinism is P0's.
        var a = LumRunner.Run(Scenarios.ImmersiveGlow, AudioCondition.None, 1, LumRunner.Strategies, () => 0.05f);
        var b = LumRunner.Run(Scenarios.ImmersiveGlow, AudioCondition.None, 1, LumRunner.Strategies, () => 0.05f);
        for (int i = 0; i < a.Count; i++)
        {
            a[i].M["T1.maxOverMin"].Should().Be(b[i].M["T1.maxOverMin"]);
            a[i].M["tick.maxDL"].Should().Be(b[i].M["tick.maxDL"]);
        }
    }

    [Fact]
    public void EveryCandidateStrategy_respectsStageCeilings_andTheX2DiagnosticDeliberatelyDoesNot()
    {
        var runs = LumRunner.Run(Scenarios.ImmersiveGlow, AudioCondition.None, 1, LumRunner.Strategies, () => 0.05f);
        foreach (var r in runs.Where(r => r.Strategy != "X2"))
            r.M["ceiling.dimmerRaisedTicks"].Should().Be(0, r.Strategy + " must never raise a dimmer above what Stage composed");
        runs.Single(r => r.Strategy == "X2").M["ceiling.dimmerRaisedTicks"].Should().BeGreaterThan(0, "X2 is a diagnostic that forces dimmers to 1");
        foreach (var r in runs)
            r.M["gamut.over1Ticks"].Should().Be(0, r.Strategy + " must stay inside 0..1");
    }

    [Fact]
    public void StaticPaletteBuilder_matchesWhatColorEngineActuallyGenerates()
    {
        foreach (var harmony in Enum.GetValues<ColorHarmony>())
        {
            var profile = new ColorProfile { Name = "h", Generation = PaletteGeneration.Procedural, Harmony = harmony, Saturation = 0.68f, Brightness = 0.85f };
            var engine = new ColorEngine(new Random(5));
            for (int i = 0; i < 5; i++)
            {
                var real = engine.Generate(profile);
                var mine = PaletteAt(engine.SeedHue, profile);
                real.Primary.Should().Be(mine.Primary); real.Secondary.Should().Be(mine.Secondary); real.Accent.Should().Be(mine.Accent);
            }
        }
    }

    // ── The experiment ───────────────────────────────────────────────────

    private static readonly AudioCondition[] Audio = [AudioCondition.None, AudioCondition.VariableEnergy];
    private static readonly int[] Seeds = [1, 2, 3];

    [Fact]
    public void RunStudy()
    {
        if (Environment.GetEnvironmentVariable("AURORA_LUM") != "1") return;

        var dir = Path.Combine(Path.GetDirectoryName(Measurement.P0Runner.OutputDirectory())!, "luminance");
        Directory.CreateDirectory(dir);
        var sw = System.Diagnostics.Stopwatch.StartNew();

        var centre = Scenarios.Candidates.First(c => c.Id == "centre");
        var scenarios = new List<Scenario>
        {
            centre.ToScenario("WL/WR only (fixed-profile control)", "Washes", "WL/WR only", id: "S1"),
            Rename(Scenarios.LivingGradient, "S2", "WL/WR + Pixel Bar (Living Gradient)"),
            Rename(Scenarios.ImmersiveGlow, "S3", "All six washes + bar (Immersive Glow)"),
            Rename(Scenarios.CurtainSerenity, "S4", "Pixel Bar curated gradient (Curtain Serenity)"),
            Rename(Scenarios.PathWave, "S5", "Spatial path wave WL→bar→WR"),
            Scenarios.Catalog("S6", "SpiderSymphony", "Spiders", "Spider lens patterns (Spider Symphony)"),
            Rename(Scenarios.MusicalUndercurrent, "S7", "Music-reactive modulation (Musical Undercurrent)"),
        };

        var all = new List<LumRun>();
        foreach (var sc in scenarios)
        foreach (var a in Audio)
        foreach (var seed in Seeds)
        {
            float cap = LumRunner.MedianEstimate(sc, a, seed);
            all.AddRange(LumRunner.Run(sc, a, seed, LumRunner.Strategies, () => cap));
        }

        File.WriteAllText(Path.Combine(dir, "runs.json"), JsonSerializer.Serialize(all.Select(r => new { r.Scenario, r.Audio, r.Seed, r.Strategy, r.M }), new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(dir, "baseline.md"), BaselineTable(scenarios, all));
        File.WriteAllText(Path.Combine(dir, "compare.md"), CompareTables(scenarios, all));
        File.WriteAllText(Path.Combine(dir, "timeline.txt"), Timeline(all));
        File.WriteAllText(Path.Combine(dir, "static.md"), StaticTables());
        File.WriteAllText(Path.Combine(dir, "strategies.md"), string.Join("\n", LumRunner.Strategies(0.05f).Select(s => $"- **{s.Id}** — {s.Description}")));
        Console.WriteLine($"luminance study: {all.Count} strategy-runs in {sw.Elapsed.TotalSeconds:0} s → {dir}");
    }

    private static Scenario Rename(Scenario s, string id, string name) => s with { Id = id, Name = name };

    private static double Mean(IEnumerable<LumRun> runs, string key) => runs.Average(r => r.M[key]);

    private static string BaselineTable(List<Scenario> scenarios, List<LumRun> all)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Strategy A (no correction), mean of 2 audio conditions × 3 seeds. Ratios are over 4 Hz samples after the 60 s warm-up.\n");
        sb.AppendLine("| scenario | T1 max/min | T1 p95/p5 | T2 max/min | T2 p95/p5 | T3 p95/p5 | T3g p95/p5 | T1 cv | T2 mean | T2 max | wash spread (median max/min) |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var sc in scenarios)
        {
            var r = all.Where(x => x.Scenario == sc.Id && x.Strategy == "A").ToList();
            sb.AppendLine($"| {sc.Id} {sc.Name} | {F(Mean(r, "T1.maxOverMin"), "0.0")} | {F(Mean(r, "T1.p95OverP5"), "0.0")} | {F(Mean(r, "T2.maxOverMin"), "0.0")} | {F(Mean(r, "T2.p95OverP5"), "0.0")} | {F(Mean(r, "T3.p95OverP5"), "0.0")} | {F(Mean(r, "T3g.p95OverP5"), "0.0")} | {F(Mean(r, "T1.cv"))} | {F(Mean(r, "T2.mean"), "0.000")} | {F(Mean(r, "T2.max"), "0.000")} | {F(Mean(r, "washSpread.median"), "0.0")} |");
        }
        sb.AppendLine().AppendLine("Strategy A, T2 p95/p5 by audio condition and across seeds (min–max of 3 seeds):").AppendLine();
        sb.AppendLine("| scenario | None | VariableEnergy | seed spread (None) | seed spread (VariableEnergy) |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var sc in scenarios)
        {
            var n = all.Where(x => x.Scenario == sc.Id && x.Strategy == "A" && x.Audio == "None").Select(x => x.M["T2.p95OverP5"]).ToList();
            var v = all.Where(x => x.Scenario == sc.Id && x.Strategy == "A" && x.Audio == "VariableEnergy").Select(x => x.M["T2.p95OverP5"]).ToList();
            sb.AppendLine($"| {sc.Id} | {F(n.Average(), "0.0")} | {F(v.Average(), "0.0")} | {F(n.Min(), "0.0")}–{F(n.Max(), "0.0")} | {F(v.Min(), "0.0")}–{F(v.Max(), "0.0")} |");
        }
        return sb.ToString();
    }

    private static string CompareTables(List<Scenario> scenarios, List<LumRun> all)
    {
        var strategies = LumRunner.Strategies(0.05f).Select(s => s.Id).ToList();
        var sb = new StringBuilder();
        void Table(string title, string key, string fmt, bool relativeToA = false)
        {
            sb.AppendLine($"### {title}\n");
            sb.AppendLine("| scenario | " + string.Join(" | ", strategies) + " |").AppendLine("|---|" + string.Concat(strategies.Select(_ => "---|")));
            foreach (var sc in scenarios)
            {
                sb.Append($"| {sc.Id} |");
                double a = Mean(all.Where(x => x.Scenario == sc.Id && x.Strategy == "A"), key);
                foreach (var s in strategies)
                {
                    double v = Mean(all.Where(x => x.Scenario == sc.Id && x.Strategy == s), key);
                    sb.Append(' ').Append(F(relativeToA ? v / Math.Max(a, 1e-9) * 100 : v, fmt)).Append(" |");
                }
                sb.AppendLine();
            }
            sb.AppendLine();
        }
        Table("Modelled room estimate (budget model, T2) p95/p5 — luminance spread", "T2.p95OverP5", "0.0");
        Table("Modelled room estimate (T2) max/min", "T2.maxOverMin", "0.0");
        Table("Attribution (T2 p95/p5 coefficient of variation): A = everything; X1 = hue luminance removed; X2 = levels removed", "T2.cv", "0.00");
        Table("P0 linear-light total (T1) p95/p5", "T1.p95OverP5", "0.0");
        Table("Emitter-weighted total (T3, assumed efficacies) p95/p5", "T3.p95OverP5", "0.0");
        Table("Emitter-weighted total, green-heavy sensitivity (T3g) p95/p5", "T3g.p95OverP5", "0.0");
        Table("Light retained: mean T2 as % of strategy A (the global-dimming cost)", "T2.mean", "0", relativeToA: true);
        Table("Per-fixture consistency among lit washes: median max/min", "washSpread.median", "0.0");
        Table("Continuity: largest one-tick per-unit lightness change (L*)", "tick.maxDL", "0.0");
        Table("Continuity: 99th percentile one-second change of total, relative to its mean (T1)", "oneSec.rel.p99", "0.00");
        Table("Multiplier flutter: mean |Δm| per fixture per second", "flutter.perSec", "0.000");
        Table("Colour fidelity: largest hue shift on a saturated colour (°)", "fidelity.maxHueShiftDeg", "0.0");
        Table("Colour fidelity: mean change of HSV saturation", "fidelity.meanSatDelta", "0.000");
        Table("Stage ceiling: ticks where a dimmer exceeded what Stage composed", "ceiling.dimmerRaisedTicks", "0");
        Table("Within-frame Pixel Bar zone spread (median max/min of lit zones) — what a single dimmer cannot touch", "barZoneSpread.median", "0.0");
        Table("Within-frame Spider lens spread (median max/min of lit lenses)", "lensSpread.median", "0.0");
        Table("Room estimate maximum (T2)", "T2.max", "0.000");
        return sb.ToString();
    }

    /// <summary>One row per 20 s for the all-washes scenario, seed 1, no audio: modelled room estimate under A and three corrections.</summary>
    private static string Timeline(List<LumRun> all)
    {
        string[] show = ["A", "B2", "C2", "D2"];
        var runs = show.ToDictionary(s => s, s => all.First(r => r.Scenario == "S3" && r.Audio == "None" && r.Seed == 1 && r.Strategy == s));
        var sb = new StringBuilder("S3 All six washes + bar, no audio, seed 1 — modelled room estimate (T2), one row per 20 s after the 60 s warm-up\n");
        sb.AppendLine("  t(s)     A      B2     C2     D2     A (bar)");
        int step = (int)(20 / LumRunner.SampleInterval);
        for (int i = 0; i < runs["A"].SeriesT2.Length; i += step)
        {
            float a = runs["A"].SeriesT2[i];
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{LumRunner.Warmup + i * LumRunner.SampleInterval,6:0}  {a,6:0.000} {runs["B2"].SeriesT2[i],6:0.000} {runs["C2"].SeriesT2[i],6:0.000} {runs["D2"].SeriesT2[i],6:0.000}  {new string('█', (int)Math.Min(40, a * 300))}"));
        }
        return sb.ToString();
    }

    // ── Static facts: hue progression, saturation, harmony, catalog ──────

    private static string StaticTables()
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Hue sweep at V = 0.85 (the constant every procedural palette uses): max/min over 72 hues, per saturation\n");
        sb.AppendLine("| saturation | HSV value | P0 linear-light | budget (commanded) | emitter (assumed) | emitter (green-heavy) | brightest hue | dimmest hue |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (float sat in new[] { 1f, 0.85f, 0.68f, 0.5f, 0.3f, 0.15f })
        {
            var hs = Enumerable.Range(0, 72).Select(i => (H: i * 5f, C: Hsv(i * 5f, sat, 0.85f))).ToList();
            double R(Func<RgbColor, float> f) { var v = hs.Select(x => f(x.C)).ToList(); return v.Max() / Math.Max(v.Min(), 1e-6); }
            var cmd = hs.Select(x => (x.H, Y: LumModels.Commanded(x.C))).ToList();
            sb.AppendLine($"| {F(sat)} | {F(R(LumModels.HsvValue), "0.0")} | {F(R(LumModels.LinearLight), "0.0")} | {F(R(LumModels.Commanded), "0.0")} | {F(R(c => LumModels.Emitter(c, false, LumModels.Efficacy.Assumed)), "0.0")} | {F(R(c => LumModels.Emitter(c, false, LumModels.Efficacy.GreenHeavy)), "0.0")} | {cmd.MaxBy(x => x.Y).H:0}° | {cmd.MinBy(x => x.Y).H:0}° |");
        }

        sb.AppendLine("\n### Procedural harmonies (S = 0.68, V = 0.85): spread within one palette and across the wheel, commanded luma\n");
        sb.AppendLine("| harmony | within a palette, mean max/min of its 3 roles | within a palette, worst | palette-mean luma, max/min across 72 seed hues |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var harmony in Enum.GetValues<ColorHarmony>())
        {
            var profile = new ColorProfile { Name = "h", Generation = PaletteGeneration.Procedural, Harmony = harmony, Saturation = 0.68f, Brightness = 0.85f };
            var pals = Enumerable.Range(0, 72).Select(i => PaletteAt(i * 5f, profile)).ToList();
            var within = pals.Select(p => { var y = Roles(p); return y.Max() / Math.Max(y.Min(), 1e-6f); }).ToList();
            var means = pals.Select(p => Roles(p).Average()).ToList();
            sb.AppendLine($"| {harmony} | {F(within.Average(), "0.0")} | {F(within.Max(), "0.0")} | {F(means.Max() / means.Min(), "0.0")} |");
        }

        sb.AppendLine("\n### Catalog colour profiles (every ColorProfile in the 32-Vibe catalog): commanded luma\n");
        sb.AppendLine("| profile | kind | S / V | palette-mean luma max/min (over seeds or palettes) | within-palette mean max/min |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var p in ColorProfiles.All)
        {
            List<ColorPalette> pals = p.Generation == PaletteGeneration.Curated
                ? [.. CuratedPalettes.Resolve(p.Palettes).Select(c => c.ToColorPalette())]
                : [.. Enumerable.Range(0, 72).Select(i => PaletteAt(i * 5f, p))];
            if (pals.Count == 0) continue;
            var means = pals.Select(q => Roles(q).Average()).Where(v => v > 1e-4f).ToList();
            var within = pals.Select(q => { var y = Roles(q); return y.Min() < 1e-4f ? 1f : y.Max() / y.Min(); }).ToList();
            sb.AppendLine($"| {p.Name} | {(p.Generation == PaletteGeneration.Curated ? $"curated ({pals.Count})" : "procedural")} | {(p.Generation == PaletteGeneration.Curated ? "authored" : $"{F(p.Saturation)} / {F(p.Brightness)}")} | {(means.Count == 0 ? "-" : F(means.Max() / means.Min(), "0.0"))} | {F(within.Average(), "0.0")} |");
        }
        return sb.ToString();
    }

    private static float[] Roles(ColorPalette p) => [LumModels.Commanded(p.Primary), LumModels.Commanded(p.Secondary), LumModels.Commanded(p.Accent)];

    /// <summary>The engine's own palette for a given seed hue (via a fresh engine whose first Generate takes the seed from its random source).</summary>
    private static ColorPalette PaletteAt(float seedHue, ColorProfile profile)
    {
        // ColorEngine.Simulate advances from seedHue; to land exactly on seedHue, start 360° - step behind is unreliable, so build through HsvToRgb exactly as BuildPalette does.
        var (hp, hs, ha) = profile.Harmony switch
        {
            ColorHarmony.Analogous          => (seedHue, seedHue + 30f, seedHue - 30f),
            ColorHarmony.Complementary      => (seedHue, seedHue + 180f, seedHue + 90f),
            ColorHarmony.Triadic            => (seedHue, seedHue + 120f, seedHue + 240f),
            ColorHarmony.SplitComplementary => (seedHue, seedHue + 150f, seedHue + 210f),
            _                               => (seedHue, seedHue, seedHue),
        };
        float s = profile.Saturation, v = profile.Brightness;
        float ss = profile.Harmony == ColorHarmony.Monochrome ? s * 0.6f : s, sa = profile.Harmony == ColorHarmony.Monochrome ? s * 0.3f : s;
        return new ColorPalette { Primary = Hsv(hp, s, v), Secondary = Hsv(hs, ss, v), Accent = Hsv(ha, sa, v) };
    }
}
